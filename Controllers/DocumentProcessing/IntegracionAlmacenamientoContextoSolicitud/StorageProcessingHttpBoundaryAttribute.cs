using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using DocuArchi.Api.Infrastructure.Observability;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace DocuArchi.Api.Controllers.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Aplica contrato de validación, diagnóstico seguro y correlación solo a las once rutas storage.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class StorageProcessingHttpBoundaryAttribute : ActionFilterAttribute
{
    /// <summary>Ejecuta antes del filtro automático de ModelState de ApiController para conservar el envelope local.</summary>
    public StorageProcessingHttpBoundaryAttribute() => Order = -3000;

    /// <summary>Valida la entrada y proyecta el fallo principal sin registrar ni serializar excepciones crudas.</summary>
    /// <param name="context">Petición autenticada y estado de binding MVC.</param>
    /// <param name="next">Ejecución del único action solicitado.</param>
    /// <returns>Tarea con respuesta HTTP y log correlacionados; la cancelación del cliente conserva su semántica.</returns>
    /// <remarks>OnActionExecutionAsync conserva el nombre exigido por ActionFilterAttribute; excepción LEG-07.</remarks>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var clock = Stopwatch.StartNew();
        var http = context.HttpContext;
        var requestId = ResolverCorrelacion(http);
        var action = (ControllerActionDescriptor)context.ActionDescriptor;
        var operation = action.ActionName;
        var stage = HttpMethods.IsGet(http.Request.Method) ? "lookup" : "command";
        var errorCode = ""; var status = "success";
        try
        {
            if (!context.ModelState.IsValid || !TieneConsultaPermitida(context, action))
            {
                errorCode = context.ModelState.Values.SelectMany(value => value.Errors)
                    .Any(error => error.ErrorMessage == "STORAGE_PROCESSING_BASE_POLICY_INVALID")
                    ? "STORAGE_PROCESSING_BASE_POLICY_INVALID" : operation switch
                    {
                        "ConsultarPolitica" or "ActualizarPolitica" => "STORAGE_PROCESSING_POLICY_INVALID",
                        "ActualizarPausa" => "STORAGE_PROCESSING_PAUSE_INVALID",
                        "IniciarBackfill" => "STORAGE_PROCESSING_BACKFILL_INVALID",
                        "SolicitarReintentoIntencion" or "ReanudarOperacion" or "ConsultarOperacion" => "STORAGE_PROCESSING_OPERATION_INVALID",
                        _ => "STORAGE_PROCESSING_QUERY_INVALID"
                    };
                status = "error";
                context.Result = CrearRechazo(errorCode, requestId, stage, operation);
                return;
            }
            var executed = await next();
            if (executed.Exception is { } error && !executed.ExceptionHandled)
            {
                if (error is OperationCanceledException && http.RequestAborted.IsCancellationRequested)
                { status = "cancelled"; return; }
                errorCode = StorageProcessingApiErrors.ResolverCodigoPublico(error); status = "error";
                executed.Result = CrearRechazo(errorCode, requestId, stage, operation, error);
                executed.ExceptionHandled = true;
            }
        }
        finally
        {
            try
            {
                var current = http.RequestServices.GetRequiredService<ICurrentUserService>();
                var actor = current.UsuarioIdInt;
                http.RequestServices.GetRequiredService<ILogger<StorageProcessingHttpBoundaryAttribute>>().LogInformation(
                    "storage_processing requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId}",
                    requestId, stage, operation, errorCode, status, clock.ElapsedMilliseconds, actor > 0 ? (int?)actor : null);
            }
            catch { /* Una falla secundaria de observabilidad no sustituye el resultado HTTP principal. */ }
        }
    }

    /// <summary>Reutiliza correlación y garantiza el límite de 120 caracteres del registro durable.</summary>
    /// <param name="http">Contexto de la petición.</param>
    /// <returns>Correlación segura compartida por respuesta, comando y log.</returns>
    private static string ResolverCorrelacion(HttpContext http)
    {
        var candidate = http.RequestServices.GetService<IRequestCorrelationContext>()?.RequestId ?? http.TraceIdentifier;
        var value = Regex.IsMatch(candidate ?? "", @"\A[A-Za-z0-9._:-]{1,120}\z") ? candidate! : Guid.NewGuid().ToString("N");
        http.TraceIdentifier = value;
        http.Response.Headers["X-Correlation-ID"] = value;
        return value;
    }

    /// <summary>Rechaza claves query ajenas al DTO público en lugar de aceptar selectores privados ignorados.</summary>
    /// <param name="context">Contexto MVC ya enlazado.</param>
    /// <param name="action">Metadatos del action y sus parámetros públicos.</param>
    /// <returns>True si todas las claves pertenecen al DTO FromQuery de la ruta.</returns>
    private static bool TieneConsultaPermitida(ActionExecutingContext context, ControllerActionDescriptor action)
    {
        var allowed = action.MethodInfo.GetParameters().Where(parameter => parameter.GetCustomAttribute<FromQueryAttribute>() is not null)
            .SelectMany(parameter => parameter.ParameterType.GetProperties().Select(property => property.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return context.HttpContext.Request.Query.Keys.All(allowed.Contains);
    }

    /// <summary>Selecciona status y envelope desde el catálogo controlado sin publicar el texto de la excepción.</summary>
    /// <param name="code">Código público del catálogo storage.</param>
    /// <param name="requestId">Correlación segura de la petición.</param>
    /// <param name="stage">Etapa HTTP conocida de consulta o comando.</param>
    /// <param name="operation">Nombre conocido del action.</param>
    /// <param name="error">Causa interna opcional que se proyecta mediante la factory existente.</param>
    /// <returns>Respuesta de rechazo serializable también en Production.</returns>
    private static ObjectResult CrearRechazo(string code, string requestId, string stage, string operation, Exception? error = null) =>
        new(StorageProcessingApiErrors.CrearError<object?>(code, requestId, stage, operation, error))
        { StatusCode = StorageProcessingApiErrors.ResolverDescriptor(code).HttpStatus };
}

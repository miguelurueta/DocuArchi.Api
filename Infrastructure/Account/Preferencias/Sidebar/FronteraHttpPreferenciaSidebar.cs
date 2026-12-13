using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using MiApp.DTOs.DTOs.Account.Preferencias.Sidebar;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Account.Preferencias.Sidebar;

namespace DocuArchi.Api.Infrastructure.Account.Preferencias.Sidebar;

/// <summary>Frontera exclusiva del sidebar; conserva JSON global y normaliza respuestas incluso por binding fallido.</summary>
public sealed class FronteraHttpPreferenciaSidebar : IAsyncResourceFilter, IAsyncActionFilter, IAsyncExceptionFilter
{
    internal static readonly JsonSerializerOptions OpcionesJson = new() { PropertyNamingPolicy = null };
    private readonly PreferenciaSidebarErrorResponseFactory _errores;

    /// <summary>Recibe el catálogo y proyección sanitizada compartidos con el caso de uso.</summary>
    /// <param name="errores">Fábrica de errores seguros y correlacionados.</param>
    public FronteraHttpPreferenciaSidebar(PreferenciaSidebarErrorResponseFactory errores) => _errores = errores;

    /// <summary>Impide selectores por query y cuerpos GET antes de cualquier consulta funcional.</summary>
    /// <param name="context">Contexto exclusivo de las acciones de sidebar.</param>
    /// <param name="next">Continuación MVC cuando el transporte es válido.</param>
    /// <returns>Tarea con error propio o continuación protegida por no-store.</returns>
    /// <remarks>Nombre impuesto por IAsyncResourceFilter.OnResourceExecutionAsync; excepción LEG-07.</remarks>
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        PrepararRespuestaHttpSidebar(context.HttpContext);
        var peticion = context.HttpContext.Request;
        if (peticion.Query.Count != 0 || (HttpMethods.IsGet(peticion.Method)
            && (context.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true || peticion.ContentLength > 0)))
        {
            context.Result = CrearErrorFronteraSidebar(context.HttpContext, "SIDEBAR_PREFERENCE_INVALID", OperacionSidebar.ValidarSolicitud);
            return;
        }
        await next();
    }

    /// <summary>Convierte el rechazo de JSON del framework en el sobre del componente antes del filtro automático.</summary>
    /// <param name="context">Modelo ya enlazado y errores de binding disponibles.</param>
    /// <param name="next">Acción cuando el modelo está completo y es válido.</param>
    /// <returns>Respuesta contractual 400 o continuación de la acción.</returns>
    /// <remarks>Nombre impuesto por IAsyncActionFilter.OnActionExecutionAsync; excepción LEG-07.</remarks>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.ModelState.IsValid || (HttpMethods.IsPut(context.HttpContext.Request.Method)
            && !context.ActionArguments.Values.Any(v => v is GuardarPreferenciaSidebarSolicitud)))
        {
            var causa = context.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.Exception).FirstOrDefault(e => e is not null);
            context.Result = CrearErrorFronteraSidebar(context.HttpContext, "SIDEBAR_PREFERENCE_INVALID", OperacionSidebar.ValidarSolicitud, causa);
            return;
        }
        await next();
    }

    /// <summary>Proyecta excepciones de frontera sin publicar páginas de Development ni contenido del parser.</summary>
    /// <param name="context">Excepción original de la ejecución MVC.</param>
    /// <returns>Tarea completada tras asignar el error seguro si la respuesta aún no comenzó.</returns>
    /// <remarks>Nombre impuesto por IAsyncExceptionFilter.OnExceptionAsync; excepción LEG-07.</remarks>
    public Task OnExceptionAsync(ExceptionContext context)
    {
        if (!context.HttpContext.Response.HasStarted)
        {
            context.Result = CrearErrorFronteraSidebar(context.HttpContext, null, OperacionSidebar.ConsultarPreferencia, context.Exception);
            context.ExceptionHandled = true;
        }
        return Task.CompletedTask;
    }

    /// <summary>Aplica no-store y correlación a todas las respuestas de la capacidad, incluida autorización.</summary>
    /// <param name="contexto">Contexto de la petición.</param>
    internal static void PrepararRespuestaHttpSidebar(HttpContext contexto)
    {
        contexto.Response.Headers.CacheControl = "no-store";
        contexto.Response.Headers["X-Request-Id"] = ObtenerCorrelacionHttpSidebar(contexto);
        contexto.Response.OnStarting(() => { contexto.Response.Headers.CacheControl = "no-store"; return Task.CompletedTask; });
    }

    /// <summary>Mantiene la correlación generada por servidor durante autorización, caso de uso y respuesta.</summary>
    /// <param name="contexto">Contexto HTTP actual; no se consume un header libre del cliente.</param>
    /// <returns>Identificador seguro compartido con logs y sobre JSON.</returns>
    internal static string ObtenerCorrelacionHttpSidebar(HttpContext contexto)
    {
        contexto.TraceIdentifier = PreferenciaSidebarErrorResponseFactory.ObtenerCorrelacionSidebarSegura(contexto.TraceIdentifier);
        return contexto.TraceIdentifier;
    }

    /// <summary>Preserva la serialización local del contrato y el estado efectivo del catálogo.</summary>
    /// <param name="respuesta">Resultado seguro del caso de uso o de frontera.</param>
    /// <returns>JSON sin negociación accidental hacia otro formato ni cambios globales.</returns>
    internal static JsonResult CrearResultadoJsonSidebar(AppResponses<PreferenciaSidebarRespuesta?> respuesta) =>
        new(respuesta, OpcionesJson) { StatusCode = PreferenciaSidebarErrorResponseFactory.ObtenerEstadoHttpSidebar(respuesta), ContentType = "application/json" };

    /// <summary>Construye el error con causa privada, correlación y logging sanitizado.</summary>
    /// <param name="contexto">Petición actual.</param>
    /// <param name="codigo">Código funcional conocido o null para clasificar una causa.</param>
    /// <param name="operacion">Operación controlada de la frontera.</param>
    /// <param name="causa">Causa de binding o ejecución que permanece en memoria.</param>
    /// <returns>Resultado JSON con el estado del catálogo.</returns>
    private JsonResult CrearErrorFronteraSidebar(HttpContext contexto, string? codigo, OperacionSidebar operacion, Exception? causa = null) =>
        CrearResultadoJsonSidebar(_errores.CrearRespuestaErrorSidebar(codigo, ObtenerCorrelacionHttpSidebar(contexto), operacion, 0, causa));
}

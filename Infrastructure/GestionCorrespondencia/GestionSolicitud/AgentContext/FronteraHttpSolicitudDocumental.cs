using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;

namespace DocuArchi.Api.Infrastructure.GestionCorrespondencia.GestionSolicitud.AgentContext;

/// <summary>Normaliza binding y excepciones solo para el POST de solicitud, preservando el JSON global.</summary>
/// <param name="errores">Fábrica segura reutilizada por el caso de uso.</param>
public sealed class FronteraHttpSolicitudDocumental(SolicitudDocumentalContextErrorResponseFactory errores)
    : IAsyncResourceFilter, IAsyncActionFilter, IAsyncExceptionFilter
{
    internal static readonly JsonSerializerOptions OpcionesJson = new() { PropertyNamingPolicy = null };

    /// <summary>Prepara no-store y correlación antes del binding de esta capacidad.</summary>
    /// <param name="context">Contexto MVC de recursos.</param>
    /// <param name="next">Continuación de MVC.</param>
    /// <returns>Continuación o rechazo por parámetros fuera del contrato JSON.</returns>
    /// <remarks>Nombre impuesto por IAsyncResourceFilter; excepción LEG-07.</remarks>
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        PrepararRespuestaSolicitud(context.HttpContext);
        if (context.HttpContext.Request.Query.Count > 0)
        {
            context.Result = CrearResultadoSolicitud(errores.CrearErrorSolicitud("SOL_CTX_INVALID_REQUEST",
                ObtenerCorrelacionSolicitud(context.HttpContext), "validate"));
            return;
        }
        await next();
    }

    /// <summary>Traduce errores del parser y cuerpo ausente al sobre propio antes del rechazo automático.</summary>
    /// <param name="context">Modelo enlazado y errores del parser.</param>
    /// <param name="next">Acción cuando el request es válido.</param>
    /// <returns>Error 400 seguro o continuación del controller.</returns>
    /// <remarks>Nombre impuesto por IAsyncActionFilter; excepción LEG-07.</remarks>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.ModelState.IsValid || !context.ActionArguments.Values.Any(v => v is SolicitudDocumentalContextRequestDto))
        {
            var causa = context.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.Exception).FirstOrDefault(e => e is not null);
            context.Result = CrearResultadoSolicitud(errores.CrearErrorSolicitud("SOL_CTX_INVALID_REQUEST",
                ObtenerCorrelacionSolicitud(context.HttpContext), "validate", causa));
            return;
        }
        await next();
    }

    /// <summary>Conserva cancelación del cliente y proyecta excepciones MVC sin páginas de Development.</summary>
    /// <param name="context">Excepción original y estado HTTP actual.</param>
    /// <returns>Respuesta segura cuando la petición continúa disponible.</returns>
    /// <remarks>Nombre impuesto por IAsyncExceptionFilter; excepción LEG-07.</remarks>
    public Task OnExceptionAsync(ExceptionContext context)
    {
        if (context.Exception is OperationCanceledException && context.HttpContext.RequestAborted.IsCancellationRequested) return Task.CompletedTask;
        if (!context.HttpContext.Response.HasStarted)
        {
            context.Result = CrearResultadoSolicitud(errores.CrearErrorSolicitud("SOL_CTX_READ_FAILED",
                ObtenerCorrelacionSolicitud(context.HttpContext), "boundary", context.Exception));
            context.ExceptionHandled = true;
        }
        return Task.CompletedTask;
    }

    /// <summary>Conserva una correlación segura del host; nunca consume identificadores libres del body.</summary>
    /// <param name="contexto">Petición HTTP del servidor.</param>
    /// <returns>Correlación segura común al sobre, headers y logging.</returns>
    internal static string ObtenerCorrelacionSolicitud(HttpContext contexto)
    {
        var valor = contexto.TraceIdentifier;
        if (string.IsNullOrWhiteSpace(valor) || valor.Length > 120 || valor.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or ':' or '.')))
            contexto.TraceIdentifier = Guid.NewGuid().ToString("N");
        return contexto.TraceIdentifier;
    }

    /// <summary>Evita cachear datos de contexto y publica la correlación del host.</summary>
    /// <param name="contexto">Respuesta HTTP de esta capacidad.</param>
    internal static void PrepararRespuestaSolicitud(HttpContext contexto)
    {
        contexto.Response.Headers.CacheControl = "no-store";
        contexto.Response.Headers["X-Request-Id"] = ObtenerCorrelacionSolicitud(contexto);
    }

    /// <summary>Fija el estado de catálogo y la serialización local sin afectar contratos existentes.</summary>
    /// <param name="respuesta">Sobre del servicio o frontera.</param>
    /// <returns>JSON contractual con HTTP efectivo.</returns>
    internal static JsonResult CrearResultadoSolicitud(AppResponses<SolicitudDocumentalContextResponseDto> respuesta) =>
        new(respuesta, OpcionesJson) { StatusCode = SolicitudDocumentalContextErrorResponseFactory.ObtenerEstadoHttpSolicitud(respuesta), ContentType = "application/json" };
}

using DocuArchi.Api.Controllers.GestionCorrespondencia.GestionSolicitud.AgentContext;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc.Controllers;
using MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;

namespace DocuArchi.Api.Infrastructure.GestionCorrespondencia.GestionSolicitud.AgentContext;

/// <summary>Decora el handler efectivo y limita el sobre de autenticación a esta nueva API.</summary>
/// <param name="anterior">Handler previo, conservado para todas las demás rutas.</param>
public sealed class ResultadoAutorizacionSolicitudDocumental(IAuthorizationMiddlewareResultHandler anterior) : IAuthorizationMiddlewareResultHandler
{
    /// <summary>Normaliza challenge y forbid del contexto de solicitud; delega sin cambios las demás operaciones.</summary>
    /// <param name="next">Continuación HTTP autorizada.</param>
    /// <param name="context">Contexto autenticado y endpoint seleccionado.</param>
    /// <param name="policy">Política vigente.</param>
    /// <param name="authorizeResult">Resultado efectivo de autorización.</param>
    /// <returns>Sobre 401/403 propio o resultado del handler anterior.</returns>
    /// <remarks>Nombre impuesto por IAuthorizationMiddlewareResultHandler; excepción LEG-07.</remarks>
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        var accion = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (accion?.ControllerTypeInfo.AsType() != typeof(SolicitudDocumentalContextController) || authorizeResult.Succeeded)
        {
            await anterior.HandleAsync(next, context, policy, authorizeResult);
            return;
        }
        FronteraHttpSolicitudDocumental.PrepararRespuestaSolicitud(context);
        var causa = context.Features.Get<IAuthenticateResultFeature>()?.AuthenticateResult?.Failure;
        var respuesta = context.RequestServices.GetRequiredService<SolicitudDocumentalContextErrorResponseFactory>().CrearErrorSolicitud(
            authorizeResult.Challenged ? "SOL_CTX_UNAUTHORIZED" : "SOL_CTX_FORBIDDEN",
            FronteraHttpSolicitudDocumental.ObtenerCorrelacionSolicitud(context), "boundary", causa);
        context.Response.StatusCode = SolicitudDocumentalContextErrorResponseFactory.ObtenerEstadoHttpSolicitud(respuesta);
        if (authorizeResult.Challenged) context.Response.Headers.WWWAuthenticate = "Bearer";
        await context.Response.WriteAsJsonAsync(respuesta, FronteraHttpSolicitudDocumental.OpcionesJson, context.RequestAborted);
    }
}

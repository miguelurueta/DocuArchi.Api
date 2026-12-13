using DocuArchi.Api.Controllers.Account.Preferencias.Sidebar;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc.Controllers;
using MiApp.Services.Service.Account.Preferencias.Sidebar;

namespace DocuArchi.Api.Infrastructure.Account.Preferencias.Sidebar;

/// <summary>Decora el handler previamente registrado y normaliza únicamente challenge/forbid del sidebar.</summary>
public sealed class ResultadoAutorizacionPreferenciaSidebar : IAuthorizationMiddlewareResultHandler
{
    private readonly IAuthorizationMiddlewareResultHandler _anterior;

    /// <summary>Recibe el handler efectivo anterior, preservando tipologías y otras rutas.</summary>
    /// <param name="anterior">Handler existente que recibe todas las operaciones ajenas al sidebar.</param>
    public ResultadoAutorizacionPreferenciaSidebar(IAuthorizationMiddlewareResultHandler anterior) => _anterior = anterior;

    /// <summary>Devuelve el sobre de autenticación propio o delega intacta la autorización previamente instalada.</summary>
    /// <param name="next">Continuación cuando la autorización lo permite.</param>
    /// <param name="context">Contexto autenticado y metadatos de la acción.</param>
    /// <param name="policy">Política resuelta por el middleware existente.</param>
    /// <param name="authorizeResult">Resultado efectivo, sin inferir autenticación desde el cuerpo.</param>
    /// <returns>Respuesta propia 401/403 del sidebar o continuación del handler anterior.</returns>
    /// <remarks>Nombre impuesto por IAuthorizationMiddlewareResultHandler.HandleAsync; excepción LEG-07.</remarks>
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        var accion = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (accion?.ControllerTypeInfo.AsType() != typeof(PreferenciaSidebarController) || authorizeResult.Succeeded)
        {
            await _anterior.HandleAsync(next, context, policy, authorizeResult);
            return;
        }
        FronteraHttpPreferenciaSidebar.PrepararRespuestaHttpSidebar(context);
        var causa = context.Features.Get<IAuthenticateResultFeature>()?.AuthenticateResult?.Failure;
        var respuesta = context.RequestServices.GetRequiredService<PreferenciaSidebarErrorResponseFactory>().CrearRespuestaErrorSidebar(
            authorizeResult.Challenged ? "SIDEBAR_PREFERENCE_UNAUTHORIZED" : "SIDEBAR_PREFERENCE_FORBIDDEN",
            FronteraHttpPreferenciaSidebar.ObtenerCorrelacionHttpSidebar(context), OperacionSidebar.Autenticar, 0, causa);
        context.Response.StatusCode = PreferenciaSidebarErrorResponseFactory.ObtenerEstadoHttpSidebar(respuesta);
        if (authorizeResult.Challenged) context.Response.Headers.WWWAuthenticate = "Bearer";
        await context.Response.WriteAsJsonAsync(respuesta, FronteraHttpPreferenciaSidebar.OpcionesJson, context.RequestAborted);
    }
}

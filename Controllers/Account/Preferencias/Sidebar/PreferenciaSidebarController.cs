using DocuArchi.Api.Infrastructure.Account.Preferencias.Sidebar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiApp.DTOs.DTOs.Account.Preferencias.Sidebar;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Account.Preferencias.Sidebar;

namespace DocuArchi.Api.Controllers.Account.Preferencias.Sidebar;

/// <summary>Preferencias personales del propietario autenticado, sin selectores de cuenta.</summary>
[ApiController]
[Authorize]
[Route("api/account/me/preferencias/sidebar")]
[ServiceFilter(typeof(FronteraHttpPreferenciaSidebar), Order = -10000)]
public sealed class PreferenciaSidebarController : ControllerBase
{
    private readonly IPreferenciaSidebarService _servicio;

    /// <summary>Recibe únicamente el caso de uso; la frontera HTTP normaliza binding y errores.</summary>
    /// <param name="servicio">Consulta y guardado de preferencias propias.</param>
    public PreferenciaSidebarController(IPreferenciaSidebarService servicio) => _servicio = servicio;

    /// <summary>Consulta el par persistido o los defaults por ausencia real sin crear filas.</summary>
    /// <param name="cancelacion">Cancelación de la petición.</param>
    /// <returns>Sobre JSON con par, revisión y fecha UTC o error contractual.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 200)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 400)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 401)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 403)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 500)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 503)]
    public async Task<IActionResult> ConsultarPreferenciaSidebarAsync(CancellationToken cancelacion)
    {
        var respuesta = await _servicio.ConsultarPreferenciaSidebarAsync(User,
            FronteraHttpPreferenciaSidebar.ObtenerCorrelacionHttpSidebar(HttpContext), cancelacion);
        return FronteraHttpPreferenciaSidebar.CrearResultadoJsonSidebar(respuesta);
    }

    /// <summary>Guarda el par completo con la revisión observada y devuelve solo estado confirmado.</summary>
    /// <param name="solicitud">Tres campos obligatorios del contrato estricto.</param>
    /// <param name="cancelacion">Cancelación de la petición.</param>
    /// <returns>Sobre JSON con estado confirmado o rechazo sin reintento automático.</returns>
    [HttpPut]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 200)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 400)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 401)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 403)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 409)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 500)]
    [ProducesResponseType(typeof(AppResponses<PreferenciaSidebarRespuesta>), 503)]
    public async Task<IActionResult> GuardarPreferenciaSidebarAsync([FromBody] GuardarPreferenciaSidebarSolicitud solicitud, CancellationToken cancelacion)
    {
        var respuesta = await _servicio.GuardarPreferenciaSidebarAsync(User, solicitud,
            FronteraHttpPreferenciaSidebar.ObtenerCorrelacionHttpSidebar(HttpContext), cancelacion);
        return FronteraHttpPreferenciaSidebar.CrearResultadoJsonSidebar(respuesta);
    }
}

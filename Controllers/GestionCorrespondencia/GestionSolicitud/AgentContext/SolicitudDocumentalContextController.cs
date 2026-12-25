using DocuArchi.Api.Infrastructure.GestionCorrespondencia.GestionSolicitud.AgentContext;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;

namespace DocuArchi.Api.Controllers.GestionCorrespondencia.GestionSolicitud.AgentContext;

/// <summary>Expone el contexto factual de solicitud sin ejecutar extracción ni acciones transaccionales.</summary>
/// <param name="servicio">Caso de uso con resolución, autorización y límites.</param>
[ApiController]
[Authorize]
[Route("api/GestionCorrespondencia/solicitudes/contexto-documental")]
[ServiceFilter(typeof(FronteraHttpSolicitudDocumental), Order = -10000)]
public sealed class SolicitudDocumentalContextController(IConsultaContextoPreparadoSolicitudService servicio) : ControllerBase
{
    /// <summary>Consulta resultados comunes preparados con autorización vigente y límites, sin ejecutar extracción.</summary>
    /// <param name="solicitud">Referencias RA, Workflow o Gestión de respuesta con idRespuestaRadicado opcional.</param>
    /// <param name="cancelacion">Cancelación de la petición.</param>
    /// <returns>Sobre AgentContext de lectura o error contractual correlacionado.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(AppResponses<SolicitudDocumentalContextResponseDto>), 200)]
    [ProducesResponseType(typeof(AppResponses<SolicitudDocumentalContextResponseDto>), 400)]
    [ProducesResponseType(typeof(AppResponses<SolicitudDocumentalContextResponseDto>), 401)]
    [ProducesResponseType(typeof(AppResponses<SolicitudDocumentalContextResponseDto>), 403)]
    [ProducesResponseType(typeof(AppResponses<SolicitudDocumentalContextResponseDto>), 404)]
    [ProducesResponseType(typeof(AppResponses<SolicitudDocumentalContextResponseDto>), 409)]
    [ProducesResponseType(typeof(AppResponses<SolicitudDocumentalContextResponseDto>), 500)]
    public async Task<IActionResult> ConsultarContextoDocumentalSolicitudAsync([FromBody] SolicitudDocumentalContextRequestDto solicitud,
        CancellationToken cancelacion)
    {
        var respuesta = await servicio.ConsultarContextoPreparadoSolicitudAsync(solicitud, User,
            FronteraHttpSolicitudDocumental.ObtenerCorrelacionSolicitud(HttpContext), cancelacion);
        return FronteraHttpSolicitudDocumental.CrearResultadoSolicitud(respuesta);
    }
}

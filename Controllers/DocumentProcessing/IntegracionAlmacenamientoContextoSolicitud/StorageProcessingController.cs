using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiApp.DTOs.DTOs.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace DocuArchi.Api.Controllers.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Expone administración durable y consulta autorizada del núcleo documental común.</summary>
/// <param name="administration">Casos de uso administrativos con actor y ámbito de servidor.</param>
/// <param name="queries">Consulta pura de texto autorizado y vigente.</param>
[ApiController]
[Authorize]
[Route("api/document-processing/storage")]
[StorageProcessingHttpBoundary]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(AppResponses<object?>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(AppResponses<object?>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(AppResponses<object?>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(AppResponses<object?>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(AppResponses<object?>), StatusCodes.Status500InternalServerError)]
public sealed class StorageProcessingController(IStorageProcessingAdministrationService administration,
    IStorageProcessingTextQueryService queries) : ControllerBase
{
    /// <summary>Consulta la política base o efectiva de un gabinete.</summary>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Respuesta 200 con envelope y correlación; los fallos usan el catálogo storage.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_CONSULTAR</c>.</remarks>
    [HttpGet("policy")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingPolicyDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AppResponses<StorageProcessingPolicyDto>>> ConsultarPoliticaAsync([FromQuery] StorageProcessingPolicyQueryDto request, CancellationToken token)
    {
        var result = await administration.ConsultarPoliticaAsync(request, token);
        return Ok(ProyectarRespuesta(result, "OK"));
    }

    /// <summary>Actualiza política y auditoría con revisión optimista.</summary>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Respuesta 200 con envelope y correlación; los fallos usan el catálogo storage.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_CONFIGURAR</c>.</remarks>
    [HttpPut("policy")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingPolicyDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AppResponses<StorageProcessingPolicyDto>>> ActualizarPoliticaAsync([FromBody] UpdateStorageProcessingPolicyRequestDto request, CancellationToken token)
    {
        var result = await administration.ActualizarPoliticaAsync(request, HttpContext.TraceIdentifier, token);
        return Ok(ProyectarRespuesta(result, "OK"));
    }

    /// <summary>Actualiza la pausa operativa conservando habilitación y perfil.</summary>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Respuesta 200 con envelope y correlación; los fallos usan el catálogo storage.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_OPERAR</c>.</remarks>
    [HttpPut("pause")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingPauseDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AppResponses<StorageProcessingPauseDto>>> ActualizarPausaAsync([FromBody] UpdateStorageProcessingPauseRequestDto request, CancellationToken token)
    {
        var result = await administration.ActualizarPausaAsync(request, HttpContext.TraceIdentifier, token);
        return Ok(ProyectarRespuesta(result, "OK"));
    }

    /// <summary>Lista intenciones dentro del gabinete administrativo acreditado.</summary>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Respuesta 200 con envelope y correlación; los fallos usan el catálogo storage.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_CONSULTAR</c>.</remarks>
    [HttpGet("intents")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingIntentPageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AppResponses<StorageProcessingIntentPageDto>>> ConsultarIntencionesAsync([FromQuery] StorageProcessingIntentQueryDto request, CancellationToken token)
    {
        var result = await administration.ConsultarIntencionesAsync(request, token);
        return Ok(ProyectarRespuesta(result, "OK"));
    }

    /// <summary>Consulta una intención sin snapshots ni ubicaciones privadas.</summary>
    /// <param name="intentId">Identificador positivo de intención en el ámbito autenticado.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Respuesta 200 con envelope y correlación; los fallos usan el catálogo storage.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_CONSULTAR</c>.</remarks>
    [HttpGet("intents/{intentId:long}")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingIntentSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AppResponses<StorageProcessingIntentSummaryDto>>> ConsultarIntencionAsync([FromRoute] long intentId, CancellationToken token)
    {
        var result = await administration.ConsultarIntencionAsync(intentId, token);
        return Ok(ProyectarRespuesta(result, "OK"));
    }

    /// <summary>Acepta reintento durable sin ejecutar OCR dentro de HTTP.</summary>
    /// <param name="intentId">Identificador positivo de intención en el ámbito autenticado.</param>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Aceptación 202 y Location de la operación durable.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_OPERAR</c>.</remarks>
    [HttpPost("intents/{intentId:long}/retry")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingOperationAcceptedDto>), StatusCodes.Status202Accepted)]
    public async Task<ActionResult<AppResponses<StorageProcessingOperationAcceptedDto>>> SolicitarReintentoIntencionAsync([FromRoute] long intentId, [FromBody] RetryStorageProcessingIntentRequestDto request, CancellationToken token)
    {
        var result = await administration.SolicitarReintentoIntencionAsync(intentId, request, HttpContext.TraceIdentifier, token);
        return Accepted(result.StatusUrl, ProyectarRespuesta(result, "Accepted"));
    }

    /// <summary>Acepta un backfill del gabinete con checkpoint persistido.</summary>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Aceptación 202 y Location de la operación durable.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_OPERAR</c>.</remarks>
    [HttpPost("backfills")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingOperationAcceptedDto>), StatusCodes.Status202Accepted)]
    public async Task<ActionResult<AppResponses<StorageProcessingOperationAcceptedDto>>> IniciarBackfillAsync([FromBody] StartStorageProcessingBackfillRequestDto request, CancellationToken token)
    {
        var result = await administration.IniciarBackfillAsync(request, HttpContext.TraceIdentifier, token);
        return Accepted(result.StatusUrl, ProyectarRespuesta(result, "Accepted"));
    }

    /// <summary>Consulta el estado y contadores del recurso durable original.</summary>
    /// <param name="operationId">Identificador público opaco de la operación original.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Respuesta 200 con envelope y correlación; los fallos usan el catálogo storage.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_CONSULTAR</c>.</remarks>
    [HttpGet("operations/{operationId}")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingOperationStatusDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AppResponses<StorageProcessingOperationStatusDto>>> ConsultarOperacionAsync([FromRoute] string operationId, CancellationToken token)
    {
        var result = await administration.ConsultarOperacionAsync(operationId, token);
        return Ok(ProyectarRespuesta(result, "OK"));
    }

    /// <summary>Acepta reanudación conservando identidad pública y checkpoint.</summary>
    /// <param name="operationId">Identificador público opaco de la operación original.</param>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Aceptación 202 y Location de la operación durable.</returns>
    /// <remarks>Requiere el claim <c>perm</c> con <c>ADM_PROCESAMIENTO_ALMACENAMIENTO_OPERAR</c>.</remarks>
    [HttpPost("operations/{operationId}/resume")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingOperationAcceptedDto>), StatusCodes.Status202Accepted)]
    public async Task<ActionResult<AppResponses<StorageProcessingOperationAcceptedDto>>> ReanudarOperacionAsync([FromRoute] string operationId, [FromBody] ResumeStorageProcessingOperationRequestDto request, CancellationToken token)
    {
        var result = await administration.ReanudarOperacionAsync(operationId, request, HttpContext.TraceIdentifier, token);
        return Accepted(result.StatusUrl, ProyectarRespuesta(result, "Accepted"));
    }

    /// <summary>Consulta texto vigente con permisos documentales actuales.</summary>
    /// <param name="documentId">Documento del gabinete acreditado por permisos vigentes.</param>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Respuesta 200 con envelope y correlación; los fallos usan el catálogo storage.</returns>
    [HttpGet("documents/{documentId:long}/text")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingDocumentTextDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AppResponses<StorageProcessingDocumentTextDto>>> ConsultarTextoDocumentoAsync([FromRoute] long documentId, [FromQuery] StorageProcessingTextQueryDto request, CancellationToken token)
    {
        var result = await queries.ConsultarTextoDocumentoAsync(documentId, request, token);
        return Ok(ProyectarRespuesta(result, "OK"));
    }

    /// <summary>Busca literalmente después de autorización y vigencia antes de contar y paginar.</summary>
    /// <param name="request">Contrato público de entrada sin selectores privados de base o almacenamiento.</param>
    /// <param name="token">Cancelación de la petición.</param>
    /// <returns>Respuesta 200 con envelope y correlación; los fallos usan el catálogo storage.</returns>
    [HttpGet("search")]
    [ProducesResponseType(typeof(AppResponses<StorageProcessingSearchPageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<AppResponses<StorageProcessingSearchPageDto>>> BuscarTextoGabineteAsync([FromQuery] StorageProcessingSearchQueryDto request, CancellationToken token)
    {
        var result = await queries.BuscarTextoGabineteAsync(request, token);
        return Ok(ProyectarRespuesta(result, "OK"));
    }

    /// <summary>Construye el envelope común de éxito sin alterar el contrato global del serializador.</summary>
    /// <typeparam name="T">Tipo público de dato.</typeparam>
    /// <param name="data">Resultado seguro del caso de uso.</param>
    /// <param name="message">Mensaje contractual OK o Accepted.</param>
    /// <returns>Envelope con el mismo requestId del comando y del log.</returns>
    private AppResponses<T> ProyectarRespuesta<T>(T data, string message)
    {
        var diagnostic = data switch { StorageProcessingDocumentTextDto text => text.Diagnostics.FirstOrDefault(),
            StorageProcessingSearchPageDto search => search.Diagnostics.FirstOrDefault(), _ => null };
        return new()
    {
        success = true, message = message, data = data, errors = Array.Empty<object>(),
        meta = new AppMeta { RequestId = HttpContext.TraceIdentifier, Status = "success", Metadata = diagnostic is null ? null : new()
            { ["Stage"] = "lookup", ["Operation"] = ControllerContext.ActionDescriptor.ActionName,
                ["TechnicalCode"] = diagnostic.TechnicalCode, ["TechnicalDetail"] = diagnostic.TechnicalDetail } }
        };
    }
}

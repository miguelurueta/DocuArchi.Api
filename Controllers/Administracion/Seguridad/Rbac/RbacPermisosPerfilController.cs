using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DocuArchi.Api.Controllers.Administracion.Seguridad.Rbac;

/// <summary>Frontera exclusiva R10/R11; no acepta actor, ámbito ni autoridad desde el cliente.</summary>
/// <param name="servicio">Casos de uso de concesiones con autorización viva y auditoría atómica.</param>
[ApiController]
[Route("api/administracion/seguridad/rbac/perfiles/{perfilCodigo}/permisos/{permisoCodigo}")]
public sealed class RbacPermisosPerfilController(IRbacPermisosPerfilService servicio) : ControllerBase
{
    private static readonly string[] CabecerasNoAdmitidas =
    [
        "actorId", "usuarioId", "operadorId", "login", "base", "alias", "empresa", "sql", "privilegio",
        "X-Actor-Id", "X-Usuario-Id", "X-Operador-Id", "X-Db-Alias", "X-Alias", "X-Empresa", "X-Base"
    ];

    /// <summary>Asigna o reactiva una relación existente en el catálogo, con expectativa y UUID obligatorios.</summary>
    /// <param name="perfilCodigo">Código canónico del perfil destino.</param>
    /// <param name="permisoCodigo">Código canónico del permiso administrativo delegable.</param>
    /// <param name="solicitud">Motivo y estado esperado; cuerpo cerrado.</param>
    /// <param name="clave">UUID D del header Idempotency-Key.</param>
    /// <param name="cancellationToken">Cancelación anterior a la confirmación.</param>
    /// <returns>200 con transición/no-op/replay o 400/401/403/404/409/500/503 con diagnóstico seguro.</returns>
    [HttpPost("asignar")]
    [Authorize(Policy = "ADM_RBAC_ASIGNAR")]
    [ProducesResponseType(typeof(AppResponses<RbacResultadoPermisoPerfilDto>), 200)]
    [ProducesResponseType(typeof(AppResponses<object>), 400)]
    [ProducesResponseType(typeof(AppResponses<object>), 401)]
    [ProducesResponseType(typeof(AppResponses<object>), 403)]
    [ProducesResponseType(typeof(AppResponses<object>), 404)]
    [ProducesResponseType(typeof(AppResponses<object>), 409)]
    [ProducesResponseType(typeof(AppResponses<object>), 500)]
    [ProducesResponseType(typeof(AppResponses<object>), 503)]
    public Task<IActionResult> AsignarPermisoAPerfilRbacAsync(string perfilCodigo, string permisoCodigo,
        [FromBody] RbacCambioPermisoPerfilDto solicitud, [FromHeader(Name = "Idempotency-Key")] string? clave,
        CancellationToken cancellationToken)
        => ResponderCambioPermisoPerfilRbacAsync(() => servicio.AsignarPermisoAPerfilRbacAsync(
            User, perfilCodigo, permisoCodigo, solicitud, clave, HttpContext.TraceIdentifier, cancellationToken));

    /// <summary>Revoca solo la concesión indicada conservando su autoría e historia y las demás vías del usuario.</summary>
    /// <param name="perfilCodigo">Código canónico del perfil destino.</param>
    /// <param name="permisoCodigo">Código canónico del permiso administrativo delegable.</param>
    /// <param name="solicitud">Motivo y estado esperado; cuerpo cerrado.</param>
    /// <param name="clave">UUID D del header Idempotency-Key.</param>
    /// <param name="cancellationToken">Cancelación anterior a la confirmación.</param>
    /// <returns>200 con transición/no-op/replay o error HTTP seguro sin borrar relaciones.</returns>
    [HttpPost("revocar")]
    [Authorize(Policy = "ADM_RBAC_REVOCAR")]
    [ProducesResponseType(typeof(AppResponses<RbacResultadoPermisoPerfilDto>), 200)]
    [ProducesResponseType(typeof(AppResponses<object>), 400)]
    [ProducesResponseType(typeof(AppResponses<object>), 401)]
    [ProducesResponseType(typeof(AppResponses<object>), 403)]
    [ProducesResponseType(typeof(AppResponses<object>), 404)]
    [ProducesResponseType(typeof(AppResponses<object>), 409)]
    [ProducesResponseType(typeof(AppResponses<object>), 500)]
    [ProducesResponseType(typeof(AppResponses<object>), 503)]
    public Task<IActionResult> RevocarPermisoDePerfilRbacAsync(string perfilCodigo, string permisoCodigo,
        [FromBody] RbacCambioPermisoPerfilDto solicitud, [FromHeader(Name = "Idempotency-Key")] string? clave,
        CancellationToken cancellationToken)
        => ResponderCambioPermisoPerfilRbacAsync(() => servicio.RevocarPermisoDePerfilRbacAsync(
            User, perfilCodigo, permisoCodigo, solicitud, clave, HttpContext.TraceIdentifier, cancellationToken));

    /// <summary>Rechaza entradas de actor/ámbito por query o cabeceras y conserva el resultado HTTP del caso de uso.</summary>
    /// <param name="ejecutar">Ejecución diferida hasta validar las entradas de frontera.</param>
    /// <returns>Estado y envelope propios de RBAC; los errores de frontera usan el filtro administrativo existente.</returns>
    private async Task<IActionResult> ResponderCambioPermisoPerfilRbacAsync(Func<Task<RbacRespuestaHttp>> ejecutar)
    {
        if (Request.Query.Count != 0 || CabecerasNoAdmitidas.Any(Request.Headers.ContainsKey))
            throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA", "frontera", "validar_parametros");
        var resultado = await ejecutar().ConfigureAwait(false);
        return StatusCode(resultado.EstadoHttp, resultado.Respuesta);
    }
}

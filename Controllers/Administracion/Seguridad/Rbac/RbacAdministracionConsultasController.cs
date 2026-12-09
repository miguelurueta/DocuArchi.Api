using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;

namespace DocuArchi.Api.Controllers.Administracion.Seguridad.Rbac;

/// <summary>Consultas administrativas; la autoridad actual y el ámbito se acreditan en el caso de uso.</summary>
/// <param name="servicio">Casos de consulta RBAC sin SQL en el controlador.</param>
[ApiController]
[Route("api/administracion/seguridad/rbac")]
[Authorize]
public sealed class RbacAdministracionConsultasController(IRbacAdministracionConsultasService servicio) : ControllerBase
{
    /// <summary>Consulta el catálogo paginado de perfiles RBAC con sus metadatos y estado propio.</summary>
    /// <param name="filtro">Filtros y paginación cerrados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Envelope compatible y estado HTTP correspondiente.</returns>
    [HttpGet("perfiles")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacPerfilDto[]>),200)]
    public Task<IActionResult> ConsultarCatalogoPerfilesRbacAsync([FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.Perfiles, filtro, null, 0, cancellationToken);

    /// <summary>Consulta el detalle del perfil RBAC identificado por su código, después de autorizar al actor.</summary>
    /// <param name="perfilCodigo">Recurso destinatario de la consulta; nunca reemplaza al actor.</param>
    /// <param name="filtro">Filtros y paginación cerrados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Envelope compatible y estado HTTP correspondiente.</returns>
    [HttpGet("perfiles/{perfilCodigo}")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacPerfilDto>),200)]
    public Task<IActionResult> ConsultarDetallePerfilRbacAsync(string perfilCodigo, [FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.Perfil, filtro, perfilCodigo, 0, cancellationToken);

    /// <summary>Consulta el catálogo paginado de permisos administrativos con filtros de módulo y estado.</summary>
    /// <param name="filtro">Filtros y paginación cerrados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Envelope compatible y estado HTTP correspondiente.</returns>
    [HttpGet("permisos")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacPermisoDto[]>),200)]
    public Task<IActionResult> ConsultarCatalogoPermisosRbacAsync([FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.Permisos, filtro, null, 0, cancellationToken);

    /// <summary>Consulta los permisos del perfil RBAC y distingue el estado del permiso del estado de su asignación.</summary>
    /// <param name="perfilCodigo">Recurso destinatario de la consulta; nunca reemplaza al actor.</param>
    /// <param name="filtro">Filtros y paginación cerrados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Envelope compatible y estado HTTP correspondiente.</returns>
    [HttpGet("perfiles/{perfilCodigo}/permisos")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacPerfilPermisoDto[]>),200)]
    public Task<IActionResult> ConsultarPermisosAsignadosAlPerfilRbacAsync(string perfilCodigo, [FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.PerfilPermisos, filtro, perfilCodigo, 0, cancellationToken);

    /// <summary>Consulta los usuarios vinculados al perfil RBAC con sus estados y datos históricos de asignación.</summary>
    /// <param name="perfilCodigo">Recurso destinatario de la consulta; nunca reemplaza al actor.</param>
    /// <param name="filtro">Filtros y paginación cerrados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Envelope compatible y estado HTTP correspondiente.</returns>
    [HttpGet("perfiles/{perfilCodigo}/usuarios")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacMiembroDto[]>),200)]
    public Task<IActionResult> ConsultarUsuariosVinculadosAlPerfilRbacAsync(string perfilCodigo, [FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.PerfilUsuarios, filtro, perfilCodigo, 0, cancellationToken);

    /// <summary>Consulta los perfiles asignados al usuario de Gestión y distingue cada estado de relación.</summary>
    /// <param name="usuarioId">Recurso destinatario de la consulta; nunca reemplaza al actor.</param>
    /// <param name="filtro">Filtros y paginación cerrados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Envelope compatible y estado HTTP correspondiente.</returns>
    [HttpGet("usuarios/{usuarioId}/perfiles")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacUsuarioPerfilDto[]>),200)]
    public Task<IActionResult> ConsultarPerfilesAsignadosAlUsuarioRbacAsync(uint usuarioId, [FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.UsuarioPerfiles, filtro, null, usuarioId, cancellationToken);

    /// <summary>Consulta los permisos administrativos efectivos del usuario y los perfiles activos que los conceden.</summary>
    /// <param name="usuarioId">Recurso destinatario de la consulta; nunca reemplaza al actor.</param>
    /// <param name="filtro">Filtros y paginación cerrados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Envelope compatible y estado HTTP correspondiente.</returns>
    [HttpGet("usuarios/{usuarioId}/permisos-efectivos")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacPermisoEfectivoDto[]>),200)]
    public Task<IActionResult> ConsultarPermisosAdministrativosEfectivosUsuarioAsync(uint usuarioId, [FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.UsuarioEfectivos, filtro, null, usuarioId, cancellationToken);

    /// <summary>Consulta eventos de auditoría RBAC nuevos e históricos con procedencia, filtros y paginación.</summary>
    /// <param name="filtro">Filtros y paginación cerrados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Envelope compatible y estado HTTP correspondiente.</returns>
    [HttpGet("auditoria")]
    [Authorize(Policy = RbacCapacidades.AuditoriaConsultar)]
    [ProducesResponseType(typeof(AppResponses<RbacEventoDto[]>),200)]
    public Task<IActionResult> ConsultarEventosAuditoriaRbacAsync([FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.Auditoria, filtro, null, 0, cancellationToken);

    /// <summary>Consulta todos los permisos contextualizados por perfil, incluidos los nunca vinculados.</summary>
    /// <param name="perfilCodigo">Código canónico del perfil consultado.</param>
    /// <param name="filtro">Paginación, búsqueda, módulo, estado del permiso y estado de asignación.</param>
    /// <param name="cancellationToken">Cancelación de la lectura HTTP.</param>
    /// <returns>Página contextual con total del filtro; 404 solo después de autorizar.</returns>
    [HttpGet("perfiles/{perfilCodigo}/catalogo-permisos")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacPermisoContextualDto[]>), 200)]
    public Task<IActionResult> ConsultarCatalogoPermisosContextualizadoAlPerfilRbacAsync(string perfilCodigo,
        [FromQuery] RbacConsultaFiltroDto filtro, CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.PerfilCatalogoPermisos, filtro, perfilCodigo, 0, cancellationToken);

    /// <summary>Busca personas del ámbito acreditado con identidad mínima para selección administrativa.</summary>
    /// <param name="filtro">Paginación, búsqueda literal por ID/login y estado de persona.</param>
    /// <param name="cancellationToken">Cancelación de la consulta HTTP.</param>
    /// <returns>Página ID/Login/UsuarioActivo sin datos personales adicionales.</returns>
    [HttpGet("usuarios")]
    [Authorize(Policy = RbacCapacidades.Consultar)]
    [ProducesResponseType(typeof(AppResponses<RbacUsuarioSeleccionDto[]>), 200)]
    public Task<IActionResult> BuscarUsuariosParaSeleccionAdministrativaRbacAsync([FromQuery] RbacConsultaFiltroDto filtro,
        CancellationToken cancellationToken)
        => ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo.Usuarios, filtro, null, 0, cancellationToken);

    /// <summary>Delega la consulta sin reinterpretar códigos ni revelar diagnósticos internos.</summary>
    /// <param name="tipo">Consulta fija de la acción.</param>
    /// <param name="filtro">Filtros públicos.</param>
    /// <param name="perfilCodigo">Perfil destinatario cuando corresponde.</param>
    /// <param name="usuarioId">Persona destinataria cuando corresponde.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Respuesta del caso de uso con su estado HTTP.</returns>
    private async Task<IActionResult> ResponderConsultaAdministrativaRbacAsync(RbacConsultaTipo tipo, RbacConsultaFiltroDto filtro,
        string? perfilCodigo, uint usuarioId, CancellationToken cancellationToken)
    {
        var respuesta = await servicio.ConsultarProyeccionAdministrativaRbacAsync(User, tipo, filtro, perfilCodigo, usuarioId,
            HttpContext.TraceIdentifier, cancellationToken).ConfigureAwait(false);
        return StatusCode(respuesta.EstadoHttp, respuesta.Respuesta);
    }
}

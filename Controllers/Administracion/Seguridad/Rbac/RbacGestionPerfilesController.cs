using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;

namespace DocuArchi.Api.Controllers.Administracion.Seguridad.Rbac;

/// <summary>Frontera HTTP de seis comandos; la identidad, guardas y persistencia permanecen en sus capas.</summary>
/// <param name="servicio">Casos de gestión RBAC específicos con idempotencia durable.</param>
[ApiController]
[Route("api/administracion/seguridad/rbac")]
[Authorize]
public sealed class RbacGestionPerfilesController(IRbacGestionPerfilesService servicio) : ControllerBase
{
    /// <summary>Asigna o reactiva el perfil a una persona con revisión del impacto efectivo.</summary>
    /// <param name="perfilCodigo">Código canónico del recurso, nunca el actor.</param>
    /// <param name="usuarioId">Persona destinataria de Gestión.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas.</param>
    /// <param name="clave">GUID D en Idempotency-Key; obligatorio para la intención.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Resultado confirmado o replay con HTTP original y correlación actual; errores con diagnóstico seguro.</returns>
    [HttpPost("usuarios/{usuarioId}/perfiles/{perfilCodigo}/asignar")]
    [Authorize(Policy="ADM_RBAC_USUARIO_ASIGNAR")]
    [ProducesResponseType(typeof(AppResponses<RbacResultadoGestionDto>),200)]
    [ProducesResponseType(typeof(AppResponses<object>),400)]
    [ProducesResponseType(typeof(AppResponses<object>),401)]
    [ProducesResponseType(typeof(AppResponses<object>),403)]
    [ProducesResponseType(typeof(AppResponses<object>),404)]
    [ProducesResponseType(typeof(AppResponses<object>),409)]
    [ProducesResponseType(typeof(AppResponses<object>),500)]
    [ProducesResponseType(typeof(AppResponses<object>),503)]
    public Task<IActionResult> AsignarPerfilAUsuarioGestionRbacAsync(string perfilCodigo,uint usuarioId,[FromBody] RbacCambioEstadoDto solicitud,
        [FromHeader(Name="Idempotency-Key")] string? clave,CancellationToken cancellationToken)
        => ResponderResultadoGestionRbacAsync(servicio.AsignarPerfilAUsuarioGestionRbacAsync(User,perfilCodigo,usuarioId,solicitud,clave,HttpContext.TraceIdentifier,cancellationToken));

    /// <summary>Revoca exclusivamente la membresía indicada y conserva las demás asignaciones.</summary>
    /// <param name="perfilCodigo">Código canónico del recurso, nunca el actor.</param>
    /// <param name="usuarioId">Persona destinataria de Gestión.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas.</param>
    /// <param name="clave">GUID D en Idempotency-Key; obligatorio para la intención.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Resultado confirmado o replay con HTTP original y correlación actual; errores con diagnóstico seguro.</returns>
    [HttpPost("usuarios/{usuarioId}/perfiles/{perfilCodigo}/revocar")]
    [Authorize(Policy="ADM_RBAC_USUARIO_REVOCAR")]
    [ProducesResponseType(typeof(AppResponses<RbacResultadoGestionDto>),200)]
    [ProducesResponseType(typeof(AppResponses<object>),400)]
    [ProducesResponseType(typeof(AppResponses<object>),401)]
    [ProducesResponseType(typeof(AppResponses<object>),403)]
    [ProducesResponseType(typeof(AppResponses<object>),404)]
    [ProducesResponseType(typeof(AppResponses<object>),409)]
    [ProducesResponseType(typeof(AppResponses<object>),500)]
    [ProducesResponseType(typeof(AppResponses<object>),503)]
    public Task<IActionResult> RevocarPerfilDeUsuarioGestionRbacAsync(string perfilCodigo,uint usuarioId,[FromBody] RbacCambioEstadoDto solicitud,
        [FromHeader(Name="Idempotency-Key")] string? clave,CancellationToken cancellationToken)
        => ResponderResultadoGestionRbacAsync(servicio.RevocarPerfilDeUsuarioGestionRbacAsync(User,perfilCodigo,usuarioId,solicitud,clave,HttpContext.TraceIdentifier,cancellationToken));

    /// <summary>Crea un perfil vacío e inactivo con código único.</summary>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas.</param>
    /// <param name="clave">GUID D en Idempotency-Key; obligatorio para la intención.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Resultado confirmado o replay con HTTP original y correlación actual; errores con diagnóstico seguro.</returns>
    [HttpPost("perfiles")]
    [Authorize(Policy="ADM_RBAC_PERFIL_CREAR")]
    [ProducesResponseType(typeof(AppResponses<RbacResultadoGestionDto>),201)]
    [ProducesResponseType(typeof(AppResponses<object>),400)]
    [ProducesResponseType(typeof(AppResponses<object>),401)]
    [ProducesResponseType(typeof(AppResponses<object>),403)]
    [ProducesResponseType(typeof(AppResponses<object>),409)]
    [ProducesResponseType(typeof(AppResponses<object>),500)]
    [ProducesResponseType(typeof(AppResponses<object>),503)]
    public Task<IActionResult> CrearPerfilAdministrativoRbacAsync([FromBody] RbacCrearPerfilDto solicitud,
        [FromHeader(Name="Idempotency-Key")] string? clave,CancellationToken cancellationToken)
        => ResponderResultadoGestionRbacAsync(servicio.CrearPerfilAdministrativoRbacAsync(User,solicitud,clave,HttpContext.TraceIdentifier,cancellationToken));

    /// <summary>Reemplaza nombre y descripción comprobando los valores esperados.</summary>
    /// <param name="perfilCodigo">Código canónico del recurso, nunca el actor.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas.</param>
    /// <param name="clave">GUID D en Idempotency-Key; obligatorio para la intención.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Resultado confirmado o replay con HTTP original y correlación actual; errores con diagnóstico seguro.</returns>
    [HttpPatch("perfiles/{perfilCodigo}")]
    [Authorize(Policy="ADM_RBAC_PERFIL_EDITAR")]
    [ProducesResponseType(typeof(AppResponses<RbacResultadoGestionDto>),200)]
    [ProducesResponseType(typeof(AppResponses<object>),400)]
    [ProducesResponseType(typeof(AppResponses<object>),401)]
    [ProducesResponseType(typeof(AppResponses<object>),403)]
    [ProducesResponseType(typeof(AppResponses<object>),404)]
    [ProducesResponseType(typeof(AppResponses<object>),409)]
    [ProducesResponseType(typeof(AppResponses<object>),500)]
    [ProducesResponseType(typeof(AppResponses<object>),503)]
    public Task<IActionResult> EditarMetadatosPerfilAdministrativoRbacAsync(string perfilCodigo,[FromBody] RbacEditarPerfilDto solicitud,
        [FromHeader(Name="Idempotency-Key")] string? clave,CancellationToken cancellationToken)
        => ResponderResultadoGestionRbacAsync(servicio.EditarMetadatosPerfilAdministrativoRbacAsync(User,perfilCodigo,solicitud,clave,HttpContext.TraceIdentifier,cancellationToken));

    /// <summary>Activa el perfil con revisión del contenido recuperado y de sus miembros.</summary>
    /// <param name="perfilCodigo">Código canónico del recurso, nunca el actor.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas.</param>
    /// <param name="clave">GUID D en Idempotency-Key; obligatorio para la intención.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Resultado confirmado o replay con HTTP original y correlación actual; errores con diagnóstico seguro.</returns>
    [HttpPost("perfiles/{perfilCodigo}/activar")]
    [Authorize(Policy="ADM_RBAC_PERFIL_ESTADO")]
    [ProducesResponseType(typeof(AppResponses<RbacResultadoGestionDto>),200)]
    [ProducesResponseType(typeof(AppResponses<object>),400)]
    [ProducesResponseType(typeof(AppResponses<object>),401)]
    [ProducesResponseType(typeof(AppResponses<object>),403)]
    [ProducesResponseType(typeof(AppResponses<object>),404)]
    [ProducesResponseType(typeof(AppResponses<object>),409)]
    [ProducesResponseType(typeof(AppResponses<object>),500)]
    [ProducesResponseType(typeof(AppResponses<object>),503)]
    public Task<IActionResult> ActivarPerfilAdministrativoRbacAsync(string perfilCodigo,[FromBody] RbacCambioEstadoDto solicitud,
        [FromHeader(Name="Idempotency-Key")] string? clave,CancellationToken cancellationToken)
        => ResponderResultadoGestionRbacAsync(servicio.ActivarPerfilAdministrativoRbacAsync(User,perfilCodigo,solicitud,clave,HttpContext.TraceIdentifier,cancellationToken));

    /// <summary>Desactiva globalmente el perfil preservando relaciones e historia.</summary>
    /// <param name="perfilCodigo">Código canónico del recurso, nunca el actor.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas.</param>
    /// <param name="clave">GUID D en Idempotency-Key; obligatorio para la intención.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Resultado confirmado o replay con HTTP original y correlación actual; errores con diagnóstico seguro.</returns>
    [HttpPost("perfiles/{perfilCodigo}/desactivar")]
    [Authorize(Policy="ADM_RBAC_PERFIL_ESTADO")]
    [ProducesResponseType(typeof(AppResponses<RbacResultadoGestionDto>),200)]
    [ProducesResponseType(typeof(AppResponses<object>),400)]
    [ProducesResponseType(typeof(AppResponses<object>),401)]
    [ProducesResponseType(typeof(AppResponses<object>),403)]
    [ProducesResponseType(typeof(AppResponses<object>),404)]
    [ProducesResponseType(typeof(AppResponses<object>),409)]
    [ProducesResponseType(typeof(AppResponses<object>),500)]
    [ProducesResponseType(typeof(AppResponses<object>),503)]
    public Task<IActionResult> DesactivarPerfilAdministrativoRbacAsync(string perfilCodigo,[FromBody] RbacCambioEstadoDto solicitud,
        [FromHeader(Name="Idempotency-Key")] string? clave,CancellationToken cancellationToken)
        => ResponderResultadoGestionRbacAsync(servicio.DesactivarPerfilAdministrativoRbacAsync(User,perfilCodigo,solicitud,clave,HttpContext.TraceIdentifier,cancellationToken));

    /// <summary>Conserva el HTTP y envelope del caso de uso sin leer nuevamente el recurso después del commit.</summary>
    /// <param name="ejecucion">Resultado asíncrono del caso de uso específico.</param>
    /// <returns>Respuesta HTTP con contrato compatible y estado original.</returns>
    private async Task<IActionResult> ResponderResultadoGestionRbacAsync(Task<RbacRespuestaHttp> ejecucion)
    {
        var resultado=await ejecucion.ConfigureAwait(false);
        return StatusCode(resultado.EstadoHttp,resultado.Respuesta);
    }
}

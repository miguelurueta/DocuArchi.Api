using DocuArchi.Api.Controllers.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using Microsoft.OpenApi;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace DocuArchi.Api.Infrastructure.Swagger;

/// <summary>Publica las capacidades de las nueve operaciones administrativas sin modificar autorización ni DTOs.</summary>
public sealed class StorageProcessingPermissionsOperationFilter : IOperationFilter
{
    /// <summary>Agrega a la descripción Swagger la capacidad exacta del caso de uso administrativo.</summary>
    /// <param name="operation">Operación Swagger cuya descripción se completa.</param>
    /// <param name="context">Contexto que identifica el controlador y su método real.</param>
    /// <remarks>Nombre impuesto por IOperationFilter.Apply; excepción LEG-07.</remarks>
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType != typeof(StorageProcessingController)) return;
        var permiso = ResolverPermisoAdministrativo(context.MethodInfo.Name);
        if (permiso is null) return;
        var descripcion = "Requiere el claim perm con " + permiso + " para esta operación administrativa.";
        operation.Description = string.IsNullOrWhiteSpace(operation.Description)
            ? descripcion : operation.Description + "\n" + descripcion;
    }

    /// <summary>Relaciona cada método administrativo existente con su capacidad independiente.</summary>
    /// <param name="nombreMetodo">Nombre exacto del método identificado por el generador Swagger.</param>
    /// <returns>Capacidad requerida o null cuando el método no es administrativo.</returns>
    private static string? ResolverPermisoAdministrativo(string nombreMetodo) => nombreMetodo switch
    {
            nameof(StorageProcessingController.ConsultarPoliticaAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Consultar,
            nameof(StorageProcessingController.ActualizarPoliticaAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Configurar,
            nameof(StorageProcessingController.ActualizarPausaAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Operar,
            nameof(StorageProcessingController.ConsultarIntencionesAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Consultar,
            nameof(StorageProcessingController.ConsultarIntencionAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Consultar,
            nameof(StorageProcessingController.SolicitarReintentoIntencionAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Operar,
            nameof(StorageProcessingController.IniciarBackfillAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Operar,
            nameof(StorageProcessingController.ConsultarOperacionAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Consultar,
            nameof(StorageProcessingController.ReanudarOperacionAsync) => PermisosAdministrativosProcesamientoAlmacenamiento.Operar,
        _ => null
    };
}

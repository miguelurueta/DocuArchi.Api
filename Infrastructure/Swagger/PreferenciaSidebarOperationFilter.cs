using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace DocuArchi.Api.Infrastructure.Swagger;

/// <summary>Agrupa las dos operaciones nuevas en Cuenta.Preferencias sin cambiar selección de documentos.</summary>
public sealed class PreferenciaSidebarOperationFilter : IOperationFilter
{
    /// <summary>Completa grupo y semántica de concurrencia únicamente para la ruta aprobada.</summary>
    /// <param name="operation">Operación generada por Swagger.</param>
    /// <param name="context">Ruta y método del generador.</param>
    /// <remarks>Nombre impuesto por IOperationFilter.Apply; excepción LEG-07.</remarks>
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.ApiDescription.RelativePath != "api/account/me/preferencias/sidebar") return;
        operation.Tags = new HashSet<OpenApiTagReference> { new("Cuenta.Preferencias") };
        operation.Summary = context.ApiDescription.HttpMethod == "GET" ? "Consulta las preferencias propias del sidebar" : "Guarda el par completo con revisión optimista";
        operation.Description = "Autenticación vigente y propietario acreditado por el servidor. Cache-Control: no-store. "
            + "GET sin fila devuelve blue/none/revision 0/updatedAt null sin insertar. PUT exige tres campos exactos y rechaza propiedades repetidas. "
            + "Una revisión obsoleta produce 409 incluso con valores idénticos. Mismo par con revisión vigente conserva revisión y fechas. "
            + "El límite de revisión devuelve 409 ante cambios reales. Ante resultado incierto consulte GET antes de repetir. "
            + "Los errores mantienen errors[].Code/UserMessage y meta.RequestId con diagnóstico sanitizado disponible en Production.";
    }
}

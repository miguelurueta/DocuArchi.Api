using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using MiApp.DTOs.DTOs.Account.Preferencias.Sidebar;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace DocuArchi.Api.Infrastructure.Swagger;

/// <summary>Contrato OpenAPI del componente sin alterar esquemas históricos.</summary>
public sealed class PreferenciaSidebarSchemaFilter : ISchemaFilter
{
    /// <summary>Documenta catálogos, revisión y fecha nullable con nombres JSON explícitos.</summary>
    /// <param name="schema">Esquema candidato generado por Swagger.</param>
    /// <param name="context">Tipo CLR y contexto del generador.</param>
    /// <remarks>Nombre impuesto por ISchemaFilter.Apply; excepción LEG-07.</remarks>
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema esquema) return;
        if (context.Type != typeof(GuardarPreferenciaSidebarSolicitud) && context.Type != typeof(PreferenciaSidebarRespuesta)) return;
        var solicitud = context.Type == typeof(GuardarPreferenciaSidebarSolicitud);
        esquema.Type = JsonSchemaType.Object;
        esquema.AdditionalPropertiesAllowed = false;
        esquema.Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["sidebarColor"] = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = 16,
                Enum = new[] { "blue", "violet", "lightBlue", "sky", "white", "gray" }.Select(v => (JsonNode)JsonValue.Create(v)!).ToList() },
            ["sidebarPattern"] = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = 16,
                Enum = new[] { "none", "school", "technology", "documents", "geometry", "nature" }.Select(v => (JsonNode)JsonValue.Create(v)!).ToList() },
            [solicitud ? "expectedRevision" : "revision"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Minimum = "0", Maximum = "2147483647" }
        };
        if (!solicitud) esquema.Properties["updatedAt"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null, Format = "date-time",
            Description = "Instante UTC realmente persistido; null exclusivamente cuando revision es cero." };
        esquema.Required = new HashSet<string>(esquema.Properties.Keys, StringComparer.Ordinal);
        esquema.Example = JsonNode.Parse(solicitud
            ? "{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\",\"expectedRevision\":0}"
            : "{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\",\"revision\":0,\"updatedAt\":null}");
    }
}

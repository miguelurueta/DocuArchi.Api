using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;

namespace DocuArchi.Api.Infrastructure.Administracion;

/// <summary>Normaliza solo errores de binding/challenge/forbid RBAC sin reemplazar handlers de otros módulos.</summary>
public sealed class RbacFronteraStartupFilter : IStartupFilter
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = null };

    /// <summary>Inserta frontera acotada a RBAC y delega intacto el pipeline de login, menú y otros módulos.</summary>
    /// <param name="next">Configuración existente del pipeline.</param>
    /// <returns>Configuración con normalización exclusiva del prefijo RBAC.</returns>
    /// <remarks>Nombre impuesto por IStartupFilter.Configure; excepción de compatibilidad LEG-07.</remarks>
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app => {
        app.Use(NormalizarRespuestaErrorHttpRbacAsync);
        next(app);
    };

    /// <summary>Conserva respuestas válidas y traduce 400/401/403 de middleware al mismo contrato seguro en Production.</summary>
    /// <param name="contexto">Contexto HTTP del servidor.</param>
    /// <param name="siguiente">Pipeline original de autenticación, autorización y MVC.</param>
    /// <returns>Tarea con respuesta propia RBAC o delegación sin cambios en otra ruta.</returns>
    private static async Task NormalizarRespuestaErrorHttpRbacAsync(HttpContext contexto, RequestDelegate siguiente)
    {
        if (!contexto.Request.Path.StartsWithSegments("/api/administracion/seguridad/rbac"))
        { await siguiente(contexto).ConfigureAwait(false); return; }
        var reloj = Stopwatch.StartNew();
        var original = contexto.Response.Body;
        await using var buffer = new MemoryStream();
        contexto.Response.Body = buffer;
        RbacRespuestaHttp? error = null;
        try
        {
            try { await siguiente(contexto).ConfigureAwait(false); }
            catch (Exception causa) when (causa is not OperationCanceledException)
            { error = contexto.RequestServices.GetRequiredService<IRbacErrorResponseFactory>().CrearRespuestaErrorAdministrativoRbac(causa, contexto.TraceIdentifier, reloj.ElapsedMilliseconds); }
            if (error is null && contexto.Response.StatusCode is 400 or 401 or 403)
            {
                // El caso de uso ya devuelve contrato RBAC; los errores previos de middleware/binding no lo hacen.
                buffer.Position = 0;
                bool contratoRbac = false;
                try {
                    using var documento = await JsonDocument.ParseAsync(buffer, cancellationToken: contexto.RequestAborted).ConfigureAwait(false);
                    contratoRbac = documento.RootElement.TryGetProperty("meta", out var meta)
                        && meta.TryGetProperty("RequestId", out _) && documento.RootElement.TryGetProperty("errors", out _);
                } catch (JsonException) { }
                if (!contratoRbac) {
                    var codigo = contexto.Response.StatusCode switch { 401 => "RBAC_NO_AUTENTICADO", 403 => "RBAC_OPERACION_NO_AUTORIZADA", _ => "RBAC_SOLICITUD_INVALIDA" };
                    error = contexto.RequestServices.GetRequiredService<IRbacErrorResponseFactory>().CrearRespuestaErrorAdministrativoRbac(
                        new RbacAdministracionException(codigo, "frontera", "validar_peticion"), contexto.TraceIdentifier, reloj.ElapsedMilliseconds);
                }
            }
            contexto.Response.Body = original;
            if (error is not null) {
                contexto.Response.StatusCode = error.EstadoHttp;
                contexto.Response.ContentLength = null;
                await contexto.Response.WriteAsJsonAsync(error.Respuesta, Json, contexto.RequestAborted).ConfigureAwait(false);
            } else { buffer.Position = 0; await buffer.CopyToAsync(original, contexto.RequestAborted).ConfigureAwait(false); }
        }
        finally { contexto.Response.Body = original; }
    }
}

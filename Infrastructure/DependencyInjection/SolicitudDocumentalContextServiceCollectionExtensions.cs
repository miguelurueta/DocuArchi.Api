using MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext.DocumentExtraction;
using DocuArchi.Api.Infrastructure.GestionCorrespondencia.GestionSolicitud.AgentContext;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext.Indexing;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace DocuArchi.Api.Infrastructure.DependencyInjection;

/// <summary>Composición de metadata y lectura preparada; reutiliza resolutores, persistencia y ACL de los módulos existentes.</summary>
public static class SolicitudDocumentalContextServiceCollectionExtensions
{
    /// <summary>Registra el caso de uso y decora autorización preservando el descriptor anterior.</summary>
    /// <param name="servicios">Servicios después de registrar los módulos documentales existentes.</param>
    /// <param name="configuracion">Configuración del host; no se modifica ni se consulta OCR en esta fase.</param>
    /// <returns>Misma colección con dependencias propias de solicitud.</returns>
    public static IServiceCollection AgregarContextoDocumentalSolicitud(this IServiceCollection servicios, IConfiguration configuracion)
    {
        servicios.TryAddScoped<ISolicitudDocumentalConsultaAdapter, SolicitudDocumentalConsultaAdapter>();
        servicios.AddScoped<ISolicitudDocumentalContextRepository, SolicitudDocumentalContextRepository>();
        servicios.AddScoped<ISolicitudDocumentalContextService, SolicitudDocumentalContextService>();
        servicios.AddScoped<SolicitudDocumentalContextErrorResponseFactory>();
        servicios.TryAddScoped<ISolicitudDocumentalContextIndexRepository, SolicitudDocumentalContextIndexRepository>();
        servicios.TryAddScoped<ISolicitudDocumentalContextEventRepository, SolicitudDocumentalContextEventRepository>();
        servicios.TryAddScoped<IReferenciaTareaIndexacionRepository, ReferenciaTareaIndexacionRepository>();
        servicios.TryAddScoped<IPreparacionDocumentoProcesamientoRepository, PreparacionDocumentoProcesamientoRepository>();
        servicios.TryAddScoped<IDisponibilidadPersistidaProcesamientoService, DisponibilidadPersistidaProcesamientoService>();
        servicios.TryAddScoped<IStorageProcessingPreparedTextReadService, StorageProcessingPreparedTextReadService>();
        servicios.TryAddScoped<ISolicitudDocumentalExtractionService, SolicitudDocumentalExtractionService>();
        servicios.TryAddScoped<IConsultaContextoPreparadoSolicitudService, ConsultaContextoPreparadoSolicitudService>();
        servicios.TryAddScoped<ISolicitudDocumentalContextIndexingService, SolicitudDocumentalContextIndexingService>();
        servicios.TryAddScoped<ISeguimientoIndexacionSolicitudRepository, SeguimientoIndexacionSolicitudRepository>();
        servicios.TryAddScoped<IActorIndexacionSolicitudRepository, ActorIndexacionSolicitudRepository>();
        servicios.TryAddScoped<IReconciliacionIndexacionSolicitudService, ReconciliacionIndexacionSolicitudService>();
        servicios.AddScoped<FronteraHttpSolicitudDocumental>();
        var anterior = servicios.LastOrDefault(d => d.ServiceType == typeof(IAuthorizationMiddlewareResultHandler));
        servicios.RemoveAll<IAuthorizationMiddlewareResultHandler>();
        servicios.Add(ServiceDescriptor.Describe(typeof(IAuthorizationMiddlewareResultHandler), proveedor =>
            new ResultadoAutorizacionSolicitudDocumental(CrearHandlerAnteriorSolicitud(proveedor, anterior)), anterior?.Lifetime ?? ServiceLifetime.Singleton));
        return servicios;
    }

    /// <summary>Reconstruye el registro previo con su implementación y lifetime sin autorreferencia.</summary>
    /// <param name="proveedor">Proveedor del lifetime original.</param>
    /// <param name="anterior">Descriptor efectivo antes de instalar el decorador.</param>
    /// <returns>Handler anterior o handler estándar si no había uno registrado.</returns>
    private static IAuthorizationMiddlewareResultHandler CrearHandlerAnteriorSolicitud(IServiceProvider proveedor, ServiceDescriptor? anterior)
    {
        if (anterior?.ImplementationInstance is IAuthorizationMiddlewareResultHandler instancia) return instancia;
        if (anterior?.ImplementationFactory is not null) return (IAuthorizationMiddlewareResultHandler)anterior.ImplementationFactory(proveedor);
        if (anterior?.ImplementationType is not null) return (IAuthorizationMiddlewareResultHandler)ActivatorUtilities.CreateInstance(proveedor, anterior.ImplementationType);
        return new AuthorizationMiddlewareResultHandler();
    }
}

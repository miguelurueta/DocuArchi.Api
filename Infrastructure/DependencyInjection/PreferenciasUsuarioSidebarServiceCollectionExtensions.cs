using DocuArchi.Api.Infrastructure.Account.Preferencias.Sidebar;
using DocuArchi.Api.Infrastructure.Swagger;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;
using MiApp.Services.Service.Account.Preferencias.Sidebar;

namespace DocuArchi.Api.Infrastructure.DependencyInjection;

/// <summary>Composición modular de preferencias que reutiliza datos y preserva el handler de autorización efectivo.</summary>
public static class PreferenciasUsuarioSidebarServiceCollectionExtensions
{
    /// <summary>Registra el componente, sus esquemas Swagger y un decorador del handler anterior.</summary>
    /// <param name="servicios">Contenedor existente, después de registrar los módulos históricos.</param>
    /// <returns>Misma colección con el recorrido de sidebar y dependencias de vida adecuada.</returns>
    public static IServiceCollection AgregarPreferenciasUsuarioSidebar(this IServiceCollection servicios)
    {
        servicios.TryAddSingleton<TimeProvider>(TimeProvider.System);
        servicios.TryAddScoped<IDapperCrudTransactionalEngine>(proveedor =>
            proveedor.GetRequiredService<IDapperCrudEngine>() as IDapperCrudTransactionalEngine
                ?? throw new InvalidOperationException("El motor existente no dispone de mutaciones transaccionales exactas."));
        servicios.AddScoped<IIdentidadSidebarRepository, IdentidadSidebarRepository>();
        servicios.AddScoped<IPreferenciaSidebarRepository, PreferenciaSidebarRepository>();
        servicios.AddScoped<IPropietarioSidebarService, PropietarioSidebarService>();
        servicios.AddScoped<IPreferenciaSidebarService, PreferenciaSidebarService>();
        servicios.AddScoped<PreferenciaSidebarErrorResponseFactory>();
        servicios.AddScoped<FronteraHttpPreferenciaSidebar>();
        var anterior = servicios.LastOrDefault(d => d.ServiceType == typeof(IAuthorizationMiddlewareResultHandler));
        servicios.RemoveAll<IAuthorizationMiddlewareResultHandler>();
        servicios.Add(ServiceDescriptor.Describe(typeof(IAuthorizationMiddlewareResultHandler), proveedor =>
            new ResultadoAutorizacionPreferenciaSidebar(CrearHandlerAnteriorSidebar(proveedor, anterior)), anterior?.Lifetime ?? ServiceLifetime.Singleton));
        servicios.ConfigureSwaggerGen(opciones =>
        {
            opciones.SchemaFilter<PreferenciaSidebarSchemaFilter>();
            opciones.OperationFilter<PreferenciaSidebarOperationFilter>();
        });
        return servicios;
    }

    /// <summary>Reconstruye exactamente el descriptor efectivo previo, sin autorreferencia ni reemplazo funcional.</summary>
    /// <param name="proveedor">Proveedor del lifetime original.</param>
    /// <param name="anterior">Registro efectivo antes de instalar el decorador, si existía.</param>
    /// <returns>Instancia anterior o handler estándar cuando aún no había uno registrado.</returns>
    private static IAuthorizationMiddlewareResultHandler CrearHandlerAnteriorSidebar(IServiceProvider proveedor, ServiceDescriptor? anterior)
    {
        if (anterior?.ImplementationInstance is IAuthorizationMiddlewareResultHandler instancia) return instancia;
        if (anterior?.ImplementationFactory is not null) return (IAuthorizationMiddlewareResultHandler)anterior.ImplementationFactory(proveedor);
        if (anterior?.ImplementationType is not null) return (IAuthorizationMiddlewareResultHandler)ActivatorUtilities.CreateInstance(proveedor, anterior.ImplementationType);
        return new AuthorizationMiddlewareResultHandler();
    }
}

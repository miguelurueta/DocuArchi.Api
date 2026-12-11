using DocuArchi.Api.Infrastructure.Administracion;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DocuArchi.Api.Infrastructure.DependencyInjection;

/// <summary>Composición modular administrativa; conserva lectores internos y agrega consultas propias.</summary>
public static class AdministracionServiceCollectionExtensions
{
    /// <summary>Registra políticas, contexto, unidad, consultas, comandos y diagnóstico sin provisionar bases ni emitir claims.</summary>
    /// <param name="services">Contenedor existente de la API.</param>
    /// <param name="configuration">Configuración acreditada del servidor.</param>
    /// <returns>Misma colección con componentes administrativos.</returns>
    /// <remarks>Nombre público compatible AddAdministracion ya invocado por Program.cs; excepción LEG-07.</remarks>
    public static IServiceCollection AddAdministracion(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IRbacPermissionRepository, RbacPermissionRepository>();
        services.AddScoped<IRbacPermissionService, RbacPermissionService>();
        services.Configure<RbacAdministracionOpciones>(configuration.GetSection("Administracion:Rbac"));
        services.AddScoped<IRbacAdministracionContextoResolver, RbacAdministracionContextoResolver>();
        services.AddSingleton<IRbacDelegacionGuardas, RbacDelegacionGuardas>();
        services.AddScoped<IRbacUnidadTrabajo, RbacUnidadTrabajo>();
        services.AddScoped<IRbacRegistroComandoRepository, RbacRegistroComandoRepository>();
        services.AddScoped<IRbacAdministracionConsultasRepository, RbacAdministracionConsultasRepository>();
        services.AddScoped<IRbacAdministracionConsultasService, RbacAdministracionConsultasService>();
        services.AddScoped<IRbacGestionPerfilesRepository,RbacGestionPerfilesRepository>();
        services.AddScoped<IRbacGestionPerfilesService,RbacGestionPerfilesService>();
        services.AddScoped<IRbacPermisosPerfilRepository,RbacPermisosPerfilRepository>();
        services.AddScoped<IRbacPermisosPerfilService,RbacPermisosPerfilService>();
        services.AddSingleton<IRbacImpactoGestionService,RbacImpactoGestionService>();
        services.AddScoped<IRbacErrorResponseFactory,RbacErrorResponseFactory>();
        services.AddTransient<IStartupFilter, RbacFronteraStartupFilter>();
        services.AddAutoMapper(config => { config.AddProfile<RbacAdministracionMapping>(); config.AddProfile<RbacPermisosPerfilMapping>(); });
        services.AddAuthorization(options => {
            foreach (var capacidad in RbacCapacidades.Todas)
                options.AddPolicy(capacidad, policy => policy.RequireAuthenticatedUser().RequireClaim("perm", capacidad));
        });
        return services;
    }
}

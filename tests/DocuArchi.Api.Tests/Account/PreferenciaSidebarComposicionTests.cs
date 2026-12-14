using System.Reflection;
using System.Text.Json;
using DocuArchi.Api.Controllers.Account.Preferencias.Sidebar;
using DocuArchi.Api.Infrastructure.DependencyInjection;
using DocuArchi.Api.Infrastructure.Swagger;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;
using MiApp.DTOs.DTOs.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;
using MiApp.Services.Service.Account.Preferencias.Sidebar;
using Moq;
using Swashbuckle.AspNetCore.Swagger;
using Xunit;

namespace DocuArchi.Api.Tests.Account;

public sealed class PreferenciaSidebarComposicionTests
{
    [Fact]
    public void DiRegistraServiciosScopedYConservaRelojSingleton()
    {
        var servicios=new ServiceCollection();
        servicios.AgregarPreferenciasUsuarioSidebar();
        foreach(var tipo in new[]{typeof(IPreferenciaSidebarService),typeof(IPropietarioSidebarService),typeof(IPreferenciaSidebarRepository),typeof(IIdentidadSidebarRepository)})
            Assert.Equal(ServiceLifetime.Scoped,Assert.Single(servicios,d=>d.ServiceType==tipo).Lifetime);
        Assert.Equal(ServiceLifetime.Singleton,Assert.Single(servicios,d=>d.ServiceType==typeof(TimeProvider)).Lifetime);
    }

    [Theory]
    [InlineData("v1")]
    [InlineData("cross-cutting")]
    public void SwaggerAgregaSoloDosOperacionesYConservaContratosHistoricos(string documento)
    {
        var anterior=CrearDocumento(documento,false);
        var actual=CrearDocumento(documento,true);
        const string ruta="/api/account/me/preferencias/sidebar";
        Assert.Equal(anterior.Paths!.Count+1,actual.Paths!.Count);
        foreach(var par in anterior.Paths)
        {
            Assert.True(actual.Paths.ContainsKey(par.Key));
            Assert.Equal(Serializar(par.Value),Serializar(actual.Paths[par.Key]));
        }
        foreach(var esquema in anterior.Components!.Schemas!)
            Assert.Equal(Serializar(esquema.Value),Serializar(actual.Components!.Schemas![esquema.Key]));
        var operaciones=actual.Paths[ruta].Operations!;
        Assert.Equal(new[]{HttpMethod.Get,HttpMethod.Put}.OrderBy(m=>m.Method),operaciones.Keys.OrderBy(m=>m.Method));
        foreach(var (metodo,operacion) in operaciones)
        {
            Assert.Equal("Cuenta.Preferencias",Assert.Single(operacion.Tags!).Name);
            Assert.Equal((metodo==HttpMethod.Put?new[]{"200","400","401","403","409","500","503"}:new[]{"200","400","401","403","500","503"}).Order(),operacion.Responses!.Keys.Order());
        }
        var solicitud=actual.Components!.Schemas![nameof(GuardarPreferenciaSidebarSolicitud)];
        Assert.Equal(new[]{"expectedRevision","sidebarColor","sidebarPattern"},solicitud.Required!.Order());
        Assert.False(solicitud.AdditionalPropertiesAllowed);
        Assert.Equal(6,solicitud.Properties!["sidebarColor"].Enum!.Count);
        Assert.Equal(6,solicitud.Properties!["sidebarPattern"].Enum!.Count);
        var respuesta=actual.Components.Schemas[nameof(PreferenciaSidebarRespuesta)];
        Assert.True(respuesta.Properties!["updatedAt"].Type!.Value.HasFlag(JsonSchemaType.Null));
    }

    private static OpenApiDocument CrearDocumento(string nombre,bool sidebar)
    {
        var servicios=new ServiceCollection();servicios.AddLogging();
        var ambiente=new Mock<IWebHostEnvironment>();
        ambiente.SetupGet(e=>e.ApplicationName).Returns(typeof(PreferenciaSidebarController).Assembly.GetName().Name!);
        ambiente.SetupGet(e=>e.EnvironmentName).Returns("Production");
        servicios.AddSingleton(ambiente.Object);servicios.AddSingleton<IHostEnvironment>(ambiente.Object);
        servicios.AddControllers().AddJsonOptions(o=>o.JsonSerializerOptions.PropertyNamingPolicy=null)
            .ConfigureApplicationPartManager(p=>{
                p.ApplicationParts.Clear();p.ApplicationParts.Add(new AssemblyPart(typeof(PreferenciaSidebarController).Assembly));
                if(!sidebar)p.FeatureProviders.Add(new ExcluirSidebar());
            });
        servicios.AddEndpointsApiExplorer();
        servicios.AddSwaggerGen(o=>{
            o.SwaggerDoc(nombre,new OpenApiInfo{Title="Compatibilidad SCRUM-508",Version="v1"});
            // La clasificación de Program.cs mantiene account en cross-cutting.
            o.DocInclusionPredicate((doc,api)=>doc=="v1"||EsTransversal(api.RelativePath?.ToLowerInvariant()??""));
            o.OperationFilter<UploadTemporalChunkOperationFilter>();
            o.OperationFilter<ListaDocumentosRadicadosOperacionalOperationFilter>();
        });
        if(sidebar)servicios.AgregarPreferenciasUsuarioSidebar();
        using var proveedor=servicios.BuildServiceProvider();
        return proveedor.GetRequiredService<ISwaggerProvider>().GetSwagger(nombre);
    }

    private static bool EsTransversal(string ruta)=>!new[]{"api/gestor-documental/","api/gestordocumental/","api/instrumentos-archivisticos","api/gestion-expedientes","api/archivo/","api/estructura-organica/","api/gestion-correspondencia/","api/gestioncorrespondencia/","api/workflow/","api/workflowinboxgestion/","api/radicacion/","api/tramite/","api/plantillaradicado/","api/configuracionplantilla/"}.Any(ruta.StartsWith);

    private static string Serializar(IOpenApiSerializable modelo)
    {
        using var texto=new StringWriter();
        modelo.SerializeAsV3(new OpenApiJsonWriter(texto));
        return texto.ToString();
    }

    private sealed class ExcluirSidebar:IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> partes,ControllerFeature feature)
        {
            var controlador=feature.Controllers.Single(c=>c.AsType()==typeof(PreferenciaSidebarController));
            feature.Controllers.Remove(controlador);
        }
    }
}

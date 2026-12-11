using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text.Json;
using DocuArchi.Api.Controllers.Administracion.Seguridad.Rbac;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using Moq;
using Swashbuckle.AspNetCore.Swagger;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacMetadatosYOpenApiTests
{
    internal const string MensajeMetadatos="Los datos esperados de nombre o descripción no coinciden con el perfil actual. Vuelva a cargarlo y revise los cambios antes de guardar.";

    [Theory]
    [InlineData("concurrencia","comparar_metadatos",false,false,true)]
    [InlineData("persistencia","comparar_metadatos",false,false,false)]
    [InlineData("concurrencia","comparar_huella",false,false,false)]
    [InlineData("concurrencia","comparar_metadatos",true,false,false)]
    [InlineData("concurrencia","comparar_metadatos",false,true,false)]
    [InlineData("concurrencia","comparar_metadatos",true,true,false)]
    public async Task Error_de_metadatos_precisa_causa_conocida_sin_ocultar_dependencia_o_commit(string etapa,string operacion,bool dependencia,bool incierto,bool preciso)
    {
        var causa=new RbacAdministracionException("RBAC_ESTADO_EN_CONFLICTO",etapa,operacion,dependencia?new Exception("SELECT secreto; password=privado; C:\\datos\\persona"):null);
        Exception error=causa;
        if(incierto){var d=new DatabaseOperationDiagnostics();d.AttemptCommit();d.Capture("fixture.confirmacion",causa);error=new DatabaseOperationDiagnosticException(d);}
        var repo=new Mock<IRbacGestionPerfilesRepository>();
        repo.Setup(r=>r.EjecutarGestionPerfilOAsignacionRbacAsync(It.IsAny<RbacAdministracionContexto>(),It.IsAny<RbacComandoCompartido>(),It.IsAny<string>(),It.IsAny<Func<RbacEstadoGestion,RbacImpactoGestion>>(),It.IsAny<CancellationToken>())).ThrowsAsync(error);
        var registros=new ConcurrentQueue<string>();
        await using var host=await RbacHttpProductionTests.IniciarAsync(registros:registros,configurarGestion:s=>s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var c=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_PERFIL_EDITAR");
        var respuesta=await RbacGestionPerfilesTests.EnviarAsync(c,"PATCH","/perfiles/OPERADOR",new{Nombre="Nombre nuevo privado",Descripcion="Descripcion privada",NombreEsperado="Nombre anterior privado",DescripcionEsperada=(string?)null,Motivo="Motivo privado",EstadoEsperado="activo"},Guid.NewGuid().ToString("D"));
        Assert.Equal(incierto?503:409,(int)respuesta.StatusCode);
        var texto=await respuesta.Content.ReadAsStringAsync();using var j=JsonDocument.Parse(texto);var body=j.RootElement;
        Assert.False(body.GetProperty("success").GetBoolean());Assert.Equal(JsonValueKind.Null,body.GetProperty("data").ValueKind);
        var codigo=incierto?"RBAC_RESULTADO_INCIERTO":"RBAC_ESTADO_EN_CONFLICTO";
        Assert.Equal(codigo,body.GetProperty("message").GetString());Assert.Equal(codigo,body.GetProperty("errors")[0].GetProperty("Code").GetString());
        var meta=body.GetProperty("meta");var id=meta.GetProperty("RequestId").GetString()!;var diag=meta.GetProperty("Metadata");
        Assert.Equal(preciso?"RBAC_METADATOS_ESPERADOS_DESACTUALIZADOS":dependencia?"DEPENDENCY_CAUSE_AVAILABLE":"NO_ADDITIONAL_CAUSE",diag.GetProperty("TechnicalCode").GetString());
        if(preciso){Assert.Equal(MensajeMetadatos,body.GetProperty("errors")[0].GetProperty("UserMessage").GetString());Assert.Contains("No se modificó el perfil",diag.GetProperty("TechnicalDetail").GetString());}
        else if(!incierto)Assert.Equal("La operación no coincide con el estado o la clave registrados.",body.GetProperty("errors")[0].GetProperty("UserMessage").GetString());
        Assert.Equal(incierto?"commit":etapa,diag.GetProperty("Stage").GetString());Assert.Equal(incierto?"confirmar_unidad":operacion,diag.GetProperty("Operation").GetString());
        Assert.Contains(registros,line=>line.Contains(id)&&line.Contains("errorCode="+codigo)&&line.Contains("usuarioId=141"));
        foreach(var privado in new[]{"Nombre nuevo privado","Nombre anterior privado","Descripcion privada","Motivo privado","SELECT","password=privado","persona"}){
            Assert.DoesNotContain(privado,texto);Assert.DoesNotContain(registros,line=>line.Contains(privado));
        }
    }

    private sealed class SoloGestionRbac : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts,ControllerFeature feature)
        {feature.Controllers.Clear();feature.Controllers.Add(typeof(RbacGestionPerfilesController).GetTypeInfo());}
    }

    [Fact]
    public void OpenApi_generado_declara_exito_y_errores_de_las_seis_operaciones_sin_borrado()
    {
        var s=new ServiceCollection();s.AddLogging();var ambiente=new Mock<IWebHostEnvironment>();
        ambiente.SetupGet(e=>e.ApplicationName).Returns(typeof(RbacGestionPerfilesController).Assembly.GetName().Name!);
        ambiente.SetupGet(e=>e.EnvironmentName).Returns("Production");s.AddSingleton(ambiente.Object);s.AddSingleton<IHostEnvironment>(ambiente.Object);
        s.AddControllers().ConfigureApplicationPartManager(p=>{p.ApplicationParts.Clear();p.ApplicationParts.Add(new AssemblyPart(typeof(RbacGestionPerfilesController).Assembly));p.FeatureProviders.Clear();p.FeatureProviders.Add(new SoloGestionRbac());});
        s.AddEndpointsApiExplorer();s.AddSwaggerGen(o=>o.SwaggerDoc("v1",new OpenApiInfo{Title="RBAC",Version="v1"}));
        using var provider=s.BuildServiceProvider();var doc=provider.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        Assert.Equal(6,doc.Paths!.Count);
        foreach(var ruta in doc.Paths){
            Assert.DoesNotContain(HttpMethod.Delete,ruta.Value.Operations!.Keys);
            foreach(var operacion in ruta.Value.Operations){
                var crear=ruta.Key.EndsWith("/perfiles")&&operacion.Key==HttpMethod.Post;
                var estados=(crear?new[]{"201","400","401","403","409","500","503"}:new[]{"200","400","401","403","404","409","500","503"}).OrderBy(x=>x,StringComparer.Ordinal);
                Assert.Equal(estados,operacion.Value.Responses!.Keys.OrderBy(x=>x,StringComparer.Ordinal));
                foreach(var respuesta in operacion.Value.Responses.Values){Assert.True(respuesta.Content!.ContainsKey("application/json"));Assert.NotNull(respuesta.Content["application/json"].Schema);}
            }
        }
        Assert.Contains(doc.Components!.Schemas!.Values,esquema=>esquema.Properties is not null&&new[]{"success","message","data","meta","errors"}.All(esquema.Properties.ContainsKey));
    }
}

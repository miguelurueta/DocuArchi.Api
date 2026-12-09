using System.Net;
using System.Text.Json;
using AutoMapper;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacAmpliacionContratoTests
{
    [Theory]
    [InlineData("/usuarios")]
    [InlineData("/perfiles/OPERADOR/catalogo-permisos?EstadoAsignacion=sin_asignar")]
    public async Task Nuevas_consultas_preservan_envelope_y_politica(string ruta)
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync();
        using var cliente=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_CONSULTAR");
        var respuesta=await cliente.GetAsync("/api/administracion/seguridad/rbac"+ruta);
        Assert.Equal(HttpStatusCode.OK,respuesta.StatusCode);
        using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Array,json.RootElement.GetProperty("data").ValueKind);
        Assert.Equal("OK",json.RootElement.GetProperty("message").GetString());
        Assert.Equal(3,json.RootElement.GetProperty("meta").GetProperty("Total").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("meta").GetProperty("RequestId").GetString()));
        using var negativo=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_AUDITORIA_CONSULTAR");
        Assert.Equal(HttpStatusCode.Forbidden,(await negativo.GetAsync("/api/administracion/seguridad/rbac"+ruta)).StatusCode);
        using var anonimo=RbacHttpProductionTests.Cliente(host);
        Assert.Equal(HttpStatusCode.Unauthorized,(await anonimo.GetAsync("/api/administracion/seguridad/rbac"+ruta)).StatusCode);
    }

    [Theory]
    [InlineData("/perfiles/OPERADOR/catalogo-permisos?EstadoAsignacion=incorrecto")]
    [InlineData("/perfiles/OPERADOR/catalogo-permisos?RelacionActiva=false")]
    [InlineData("/permisos?EstadoAsignacion=ausente")]
    [InlineData("/permisos?PerfilCodigo=OPERADOR")]
    [InlineData("/usuarios?Modulo=ADMINISTRADOR")]
    [InlineData("/usuarios?PageSize=101")]
    [InlineData("/usuarios?ActorId=141")]
    public async Task Filtros_ajenos_o_invalidos_producen_400_controlado(string ruta)
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync();
        using var cliente=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_CONSULTAR");
        var respuesta=await cliente.GetAsync("/api/administracion/seguridad/rbac"+ruta);
        Assert.Equal(HttpStatusCode.BadRequest,respuesta.StatusCode);
        using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("RBAC_SOLICITUD_INVALIDA",json.RootElement.GetProperty("errors")[0].GetProperty("Code").GetString());
        Assert.True(json.RootElement.GetProperty("meta").GetProperty("Metadata").TryGetProperty("Stage",out _));
    }

    [Theory]
    [InlineData("activo")]
    [InlineData("inactivo")]
    [InlineData("ausente")]
    [InlineData("sin_asignar")]
    public async Task Catalogo_contextual_admite_los_cuatro_filtros(string estado)
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync();
        using var cliente=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_CONSULTAR");
        Assert.Equal(HttpStatusCode.OK,(await cliente.GetAsync("/api/administracion/seguridad/rbac/perfiles/OPERADOR/catalogo-permisos?EstadoAsignacion="+estado)).StatusCode);
    }

    [Fact]
    public void Mapping_preserva_nulos_contextuales_y_origenes_descriptivos()
    {
        var configuracion=new MapperConfiguration(c=>c.AddProfile<RbacAdministracionMapping>(),Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        var mapper=configuracion.CreateMapper();
        var fila=new RbacConsultaFila { Codigo="ADM_MENU_VER",Nombre="Menu",Modulo="ADMINISTRADOR",PerfilCodigo="OPERADOR",
            EstadoAsignacion="ausente",PermisosVinculados=3,PermisosActivos=1,UsuariosVinculados=2,UsuariosActivos=1,
            PerfilesOrigen=["OPERADOR","SEGUNDO"],PerfilesOrigenDetalle=[new(){Codigo="OPERADOR",Nombre="Operador"},new(){Codigo="SEGUNDO",Nombre="Segundo"}] };
        var contextual=mapper.Map<RbacPermisoContextualDto>(fila);
        Assert.Null(contextual.RelacionActiva);Assert.Null(contextual.AsignadoEn);Assert.Null(contextual.AsignadoPor);
        Assert.Equal("ADM_MENU_VER",contextual.Permiso.Codigo);
        var efectivo=mapper.Map<RbacPermisoEfectivoDto>(fila);
        Assert.Equal(new[]{"OPERADOR","SEGUNDO"},efectivo.PerfilesOrigen);
        Assert.Equal("Segundo",efectivo.PerfilesOrigenDetalle[1].Nombre);
        var perfil=mapper.Map<RbacPerfilDto>(fila);
        Assert.Equal(3,perfil.PermisosVinculados);Assert.Equal(1,perfil.PermisosActivos);
        Assert.Equal(2,perfil.UsuariosVinculados);Assert.Equal(1,perfil.UsuariosActivos);
    }

    [Fact]
    public void Auditoria_conserva_Id_numerico_y_agrega_representacion_decimal_exacta()
    {
        var evento=new RbacEventoDto { Origen="gestion",Id=9007199254740993UL };
        using var json=JsonDocument.Parse(JsonSerializer.Serialize(evento));
        Assert.Equal(9007199254740993UL,json.RootElement.GetProperty("Id").GetUInt64());
        Assert.Equal("9007199254740993",json.RootElement.GetProperty("IdExacto").GetString());
        Assert.Equal("gestion:9007199254740993",json.RootElement.GetProperty("ClaveEvento").GetString());
    }
}

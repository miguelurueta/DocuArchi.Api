using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Moq;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacGestionPerfilesTests
{
    internal const string Base="/api/administracion/seguridad/rbac";
    internal static readonly string[] Capacidades=RbacCapacidades.Todas.ToArray();
    public static IEnumerable<object[]> Comandos()
    {
        yield return ["POST","/usuarios/142/perfiles/OPERADOR/asignar","ADM_RBAC_USUARIO_ASIGNAR",new {Motivo="Prueba",EstadoEsperado="ausente",HuellaImpactoEsperada=new string('a',64)},200];
        yield return ["POST","/usuarios/142/perfiles/OPERADOR/revocar","ADM_RBAC_USUARIO_REVOCAR",new {Motivo="Prueba",EstadoEsperado="activo",HuellaImpactoEsperada=new string('a',64)},200];
        yield return ["POST","/perfiles","ADM_RBAC_PERFIL_CREAR",new {Codigo="NUEVO",Nombre="Nuevo",Descripcion=(string?)null,Motivo="Prueba",EstadoEsperado="ausente"},201];
        yield return ["PATCH","/perfiles/OPERADOR","ADM_RBAC_PERFIL_EDITAR",new {Nombre="Operador",Descripcion=(string?)null,NombreEsperado="Operador",DescripcionEsperada=(string?)null,Motivo="Prueba",EstadoEsperado="activo"},200];
        yield return ["POST","/perfiles/OPERADOR/activar","ADM_RBAC_PERFIL_ESTADO",new {Motivo="Prueba",EstadoEsperado="inactivo",HuellaImpactoEsperada=new string('a',64)},200];
        yield return ["POST","/perfiles/OPERADOR/desactivar","ADM_RBAC_PERFIL_ESTADO",new {Motivo="Prueba",EstadoEsperado="activo",HuellaImpactoEsperada=new string('a',64)},200];
    }

    internal static async Task<HttpResponseMessage> EnviarAsync(HttpClient cliente,string verbo,string ruta,object cuerpo,string? clave=null)
    {
        using var request=new HttpRequestMessage(new HttpMethod(verbo),Base+ruta){Content=JsonContent.Create(cuerpo)};
        if(clave is not null)request.Headers.Add("Idempotency-Key",clave);
        return await cliente.SendAsync(request);
    }

    [Theory,MemberData(nameof(Comandos))]
    public async Task Seis_acciones_usan_capacidad_especifica_y_envelope_historico(string verbo,string ruta,string permiso,object cuerpo,int http)
    {
        var repo=new Mock<IRbacGestionPerfilesRepository>();
        repo.Setup(r=>r.EjecutarGestionPerfilOAsignacionRbacAsync(It.IsAny<RbacAdministracionContexto>(),It.IsAny<RbacComandoCompartido>(),It.IsAny<string>(),It.IsAny<Func<RbacEstadoGestion,RbacImpactoGestion>>(),It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RbacComandoConfirmado(new(){PerfilId=2,CambioAplicado=true,EstadoAnterior="ausente",EstadoActual="inactivo",EstadoHttp=http},true));
        await using var host=await RbacHttpProductionTests.IniciarAsync(configurarGestion:s=>s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente=RbacHttpProductionTests.Cliente(host,permiso);
        var respuesta=await EnviarAsync(cliente,verbo,ruta,cuerpo,Guid.NewGuid().ToString("D"));
        var texto=await respuesta.Content.ReadAsStringAsync();Assert.True((int)respuesta.StatusCode==http,texto);
        using var json=JsonDocument.Parse(texto);var data=json.RootElement.GetProperty("data");
        Assert.Equal("OK",json.RootElement.GetProperty("message").GetString());Assert.True(data.GetProperty("Reproducido").GetBoolean());
        Assert.True(data.GetProperty("CambioAplicado").GetBoolean());Assert.Equal("ausente",data.GetProperty("EstadoAnterior").GetString());
        Assert.Equal("inactivo",data.GetProperty("EstadoActual").GetString());Assert.Equal(0,data.GetProperty("UsuariosAfectados").GetInt32());
        Assert.False(data.GetProperty("RequiereNuevoLogin").GetBoolean());Assert.Equal(6,data.EnumerateObject().Count());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("meta").GetProperty("RequestId").GetString()));
        foreach(var secreto in new[]{"HuellaImpactoEsperada","Clave","Motivo","PerfilId"})Assert.DoesNotContain(secreto,texto);
        using var sinPermiso=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_CONSULTAR");
        Assert.Equal(HttpStatusCode.Forbidden,(await EnviarAsync(sinPermiso,verbo,ruta,cuerpo,Guid.NewGuid().ToString("D"))).StatusCode);
        using var anonimo=RbacHttpProductionTests.Cliente(host);
        Assert.Equal(HttpStatusCode.Unauthorized,(await EnviarAsync(anonimo,verbo,ruta,cuerpo,Guid.NewGuid().ToString("D"))).StatusCode);
    }

    [Theory,InlineData(null),InlineData(""),InlineData("incorrecta"),InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Clave_ausente_o_invalida_es_400_sin_repositorio(string? clave)
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync();using var c=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_PERFIL_CREAR");
        var r=await EnviarAsync(c,"POST","/perfiles",new{Codigo="NUEVO",Nombre="Nuevo",Descripcion=(string?)null,Motivo="Prueba",EstadoEsperado="ausente"},clave);
        Assert.Equal(HttpStatusCode.BadRequest,r.StatusCode);
    }

    [Theory,InlineData("Activo"),InlineData("ActorId"),InlineData("Alias"),InlineData("Permisos"),InlineData("Usuarios")]
    public async Task Propiedades_inyectadas_rechazadas_por_binding_cerrado(string campo)
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync();using var c=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_PERFIL_CREAR");
        var body=new Dictionary<string,object?>{{"Codigo","NUEVO"},{"Nombre","Nuevo"},{"Descripcion",null},{"Motivo","Prueba"},{"EstadoEsperado","ausente"},{campo,true}};
        var r=await EnviarAsync(c,"POST","/perfiles",body,Guid.NewGuid().ToString("D"));Assert.Equal(HttpStatusCode.BadRequest,r.StatusCode);
        var texto=await r.Content.ReadAsStringAsync();Assert.DoesNotContain("JsonException",texto);Assert.Contains("RBAC_SOLICITUD_INVALIDA",texto);
    }

    [Theory,InlineData(""),InlineData("&Origen=gestion"),InlineData("&Familia=perfil"),InlineData("&ActorId=141"),InlineData("&DestinatarioId=142"),InlineData("&DesdeUtc=2026-01-01")]
    public async Task R06_admite_solo_codigo_exacto_y_conserva_rechazo_de_filtros_de_auditoria(string extra)
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync();using var c=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_CONSULTAR");
        var r=await c.GetAsync(Base+"/usuarios/142/perfiles?PerfilCodigo=OPERADOR"+extra);
        Assert.Equal(extra=="" ? HttpStatusCode.OK : HttpStatusCode.BadRequest,r.StatusCode);
    }

    [Theory,MemberData(nameof(Comandos))]
    public async Task Fallo_de_comando_conserva_causa_correlacion_y_sanitizacion_Production(string verbo,string ruta,string permiso,object cuerpo,int _)
    {
        var repo=new Mock<IRbacGestionPerfilesRepository>();
        repo.Setup(r=>r.EjecutarGestionPerfilOAsignacionRbacAsync(It.IsAny<RbacAdministracionContexto>(),It.IsAny<RbacComandoCompartido>(),It.IsAny<string>(),It.IsAny<Func<RbacEstadoGestion,RbacImpactoGestion>>(),It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE","persistencia","actualizar_recurso",new InvalidOperationException(@"SELECT privado; password=secreto; C:\datos\persona")));
        await using var host=await RbacHttpProductionTests.IniciarAsync(configurarGestion:s=>s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var c=RbacHttpProductionTests.Cliente(host,permiso);var r=await EnviarAsync(c,verbo,ruta,cuerpo,Guid.NewGuid().ToString("D"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable,r.StatusCode);var texto=await r.Content.ReadAsStringAsync();
        using var j=JsonDocument.Parse(texto);var meta=j.RootElement.GetProperty("meta");
        Assert.False(string.IsNullOrWhiteSpace(meta.GetProperty("RequestId").GetString()));
        Assert.Equal("DEPENDENCY_CAUSE_AVAILABLE",meta.GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
        foreach(var secreto in new[]{"SELECT","privado","secreto",@"C:\datos"})Assert.DoesNotContain(secreto,texto);
    }

    [Theory]
    [InlineData("concurrencia","crear_perfil",true)]
    [InlineData("concurrencia","comparar_metadatos",false)]
    [InlineData("idempotencia","comparar_huella",false)]
    public async Task Conflicto_de_creacion_explica_codigo_existente_sin_reclasificar_otros_conflictos(string etapa,string operacion,bool duplicado)
    {
        var repo=new Mock<IRbacGestionPerfilesRepository>();
        repo.Setup(r=>r.EjecutarGestionPerfilOAsignacionRbacAsync(It.IsAny<RbacAdministracionContexto>(),It.IsAny<RbacComandoCompartido>(),It.IsAny<string>(),It.IsAny<Func<RbacEstadoGestion,RbacImpactoGestion>>(),It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RbacAdministracionException("RBAC_ESTADO_EN_CONFLICTO",etapa,operacion));
        await using var host=await RbacHttpProductionTests.IniciarAsync(configurarGestion:s=>s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var c=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_PERFIL_CREAR");
        var r=await EnviarAsync(c,"POST","/perfiles",new{Codigo="NUEVO",Nombre="Nombre privado",Descripcion=(string?)null,Motivo="Motivo privado",EstadoEsperado="ausente"},Guid.NewGuid().ToString("D"));
        Assert.Equal(HttpStatusCode.Conflict,r.StatusCode);
        var text=await r.Content.ReadAsStringAsync();using var json=JsonDocument.Parse(text);var body=json.RootElement;
        Assert.Equal("RBAC_ESTADO_EN_CONFLICTO",body.GetProperty("message").GetString());
        var error=body.GetProperty("errors")[0];Assert.Equal("RBAC_ESTADO_EN_CONFLICTO",error.GetProperty("Code").GetString());
        Assert.Equal(duplicado ? "Ya existe un perfil con ese código. Use un código diferente para crear el perfil." : operacion=="comparar_metadatos" ? "Los datos esperados de nombre o descripción no coinciden con el perfil actual. Vuelva a cargarlo y revise los cambios antes de guardar." : "La operación no coincide con el estado o la clave registrados.",error.GetProperty("UserMessage").GetString());
        var meta=body.GetProperty("meta");Assert.False(string.IsNullOrWhiteSpace(meta.GetProperty("RequestId").GetString()));
        var diag=meta.GetProperty("Metadata");Assert.Equal(etapa,diag.GetProperty("Stage").GetString());Assert.Equal(operacion,diag.GetProperty("Operation").GetString());
        Assert.Equal(duplicado ? "RBAC_PERFIL_CODIGO_EXISTENTE" : operacion=="comparar_metadatos" ? "RBAC_METADATOS_ESPERADOS_DESACTUALIZADOS" : "NO_ADDITIONAL_CAUSE",diag.GetProperty("TechnicalCode").GetString());
        if(duplicado)Assert.Contains("código equivalente",diag.GetProperty("TechnicalDetail").GetString());
        foreach(var value in new[]{"NUEVO","Nombre privado","Motivo privado"})Assert.DoesNotContain(value,text);
    }

    [Theory]
    [InlineData("estado_esperado","perfil","inactivo","activo",false,"RBAC_ESTADO_ESPERADO_DESACTUALIZADO")]
    [InlineData("estado_esperado","usuario_perfil","ausente","activo",false,"RBAC_ESTADO_ESPERADO_DESACTUALIZADO")]
    [InlineData("huella_impacto","perfil","activo","activo",false,"RBAC_REVISION_IMPACTO_DESACTUALIZADA")]
    [InlineData("SELECT password=privado","perfil","inactivo","activo",false,"NO_ADDITIONAL_CAUSE")]
    [InlineData("estado_esperado","perfil","valor_privado","activo",false,"NO_ADDITIONAL_CAUSE")]
    [InlineData(null,"perfil","inactivo","activo",false,"NO_ADDITIONAL_CAUSE")]
    [InlineData("estado_esperado","perfil","activo","activo",false,"NO_ADDITIONAL_CAUSE")]
    [InlineData("estado_esperado","ruta_privada","inactivo","activo",false,"NO_ADDITIONAL_CAUSE")]
    [InlineData("estado_esperado","perfil","inactivo","activo",true,"NO_ADDITIONAL_CAUSE")]
    public async Task Revision_obsoleta_publica_causa_acreditada_y_preserva_fallback_y_commit_incierto(string? motivo,string recurso,string esperado,string actual,bool incierto,string codigoTecnico)
    {
        var causa=new RbacAdministracionException("RBAC_ESTADO_EN_CONFLICTO","concurrencia","comparar_revision");
        if(motivo is not null)causa.Data["rbac.conflict.reason"]=motivo;
        causa.Data["rbac.conflict.resource"]=recurso;causa.Data["rbac.conflict.expected"]=esperado;causa.Data["rbac.conflict.actual"]=actual;
        Exception error=causa;
        if(incierto){var diagnostico=new MiApp.Repository.Repositorio.DataAccess.DatabaseOperationDiagnostics();diagnostico.AttemptCommit();diagnostico.Capture("fixture.confirmacion",causa);error=new MiApp.Repository.Repositorio.DataAccess.DatabaseOperationDiagnosticException(diagnostico);}
        var repo=new Mock<IRbacGestionPerfilesRepository>();
        repo.Setup(r=>r.EjecutarGestionPerfilOAsignacionRbacAsync(It.IsAny<RbacAdministracionContexto>(),It.IsAny<RbacComandoCompartido>(),It.IsAny<string>(),It.IsAny<Func<RbacEstadoGestion,RbacImpactoGestion>>(),It.IsAny<CancellationToken>())).ThrowsAsync(error);
        await using var host=await RbacHttpProductionTests.IniciarAsync(configurarGestion:s=>s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var c=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_PERFIL_ESTADO");
        var r=await EnviarAsync(c,"POST","/perfiles/OPERADOR/activar",new{Motivo="Motivo privado",EstadoEsperado="inactivo",HuellaImpactoEsperada=new string('0',64)},Guid.NewGuid().ToString("D"));
        Assert.Equal(incierto?HttpStatusCode.ServiceUnavailable:HttpStatusCode.Conflict,r.StatusCode);
        var text=await r.Content.ReadAsStringAsync();using var json=JsonDocument.Parse(text);var body=json.RootElement;
        Assert.Equal(incierto?"RBAC_RESULTADO_INCIERTO":"RBAC_ESTADO_EN_CONFLICTO",body.GetProperty("message").GetString());
        var e=body.GetProperty("errors")[0];Assert.Equal(body.GetProperty("message").GetString(),e.GetProperty("Code").GetString());
        var meta=body.GetProperty("meta");Assert.False(string.IsNullOrWhiteSpace(meta.GetProperty("RequestId").GetString()));var diag=meta.GetProperty("Metadata");
        Assert.Equal(codigoTecnico,diag.GetProperty("TechnicalCode").GetString());
        if(incierto){Assert.Equal("confirmar_unidad",diag.GetProperty("Operation").GetString());Assert.True(diag.GetProperty("CommitAttempted").GetBoolean());}
        else {
            Assert.Equal("comparar_revision",diag.GetProperty("Operation").GetString());
            if(codigoTecnico=="RBAC_ESTADO_ESPERADO_DESACTUALIZADO"){
                Assert.Contains(recurso=="perfil"?"El perfil está activo, pero se esperaba inactivo":"La asignación está activa, pero se esperaba ausente",e.GetProperty("UserMessage").GetString());
                Assert.Contains("No se aplicaron cambios",diag.GetProperty("TechnicalDetail").GetString());
            }else if(codigoTecnico=="RBAC_REVISION_IMPACTO_DESACTUALIZADA"){
                Assert.Contains("información usada para revisar el impacto cambió",e.GetProperty("UserMessage").GetString());Assert.Contains("estado esperado coincide",diag.GetProperty("TechnicalDetail").GetString());
            }else Assert.Equal("La operación no coincide con el estado o la clave registrados.",e.GetProperty("UserMessage").GetString());
        }
        foreach(var secret in new[]{"SELECT","password=privado","valor_privado","ruta_privada","Motivo privado","rbac.conflict.reason"})Assert.DoesNotContain(secret,text);
    }

    [Theory,InlineData("NO_EXISTE"),InlineData("OPERADOR")]
    public async Task Previsualizacion_exige_capacidad_de_operacion_antes_de_revelar_recurso(string perfil)
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync();using var c=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_CONSULTAR");
        Assert.Equal(HttpStatusCode.Forbidden,(await c.GetAsync(Base+"/perfiles/"+perfil+"?OperacionImpacto=activar")).StatusCode);
    }

    [Fact]
    public void Impacto_cuenta_diferencia_efectiva_y_huella_distingue_vias_con_igual_cantidad()
    {
        var servicio=new RbacImpactoGestionService(new RbacDelegacionGuardas());
        var contexto=new RbacAdministracionContexto(141,1,7,"gestion");
        var comando=new RbacComandoCompartido{Familia="usuario_perfil",Operacion="asignar",PerfilCodigo="OPERADOR",DestinatarioId=142};
        RbacEstadoGestion Estado(uint alternativa,bool invertir=false)=>new(){
            Perfiles=(invertir ? new[]{new RbacPerfilGestion{Id=3,Codigo="SEGUNDO",Activo=true},new RbacPerfilGestion{Id=2,Codigo="OPERADOR",Activo=true}} : new[]{new RbacPerfilGestion{Id=2,Codigo="OPERADOR",Activo=true},new RbacPerfilGestion{Id=3,Codigo="SEGUNDO",Activo=true}}),
            Personas=[new(){Id=142,Activo=true}],Membresias=[new(){UsuarioId=142,PerfilId=3,Activo=true}],
            Concesiones=[new(){PerfilId=2,PermisoId=10,Activo=true},new(){PerfilId=3,PermisoId=alternativa,Activo=true}],
            Permisos=[new(){Id=10,Codigo="ADM_MENU_VER",Activo=true},new(){Id=11,Codigo="ADM_OTRO",Activo=true}]};
        var primero=servicio.CalcularImpactoEfectivoGestionRbac(contexto,comando,Estado(10));
        var orden=servicio.CalcularImpactoEfectivoGestionRbac(contexto,comando,Estado(10,true));
        var sustitucion=servicio.CalcularImpactoEfectivoGestionRbac(contexto,comando,Estado(11));
        Assert.Equal(0,primero.UsuariosAfectados);Assert.False(primero.RequiereNuevoLogin);Assert.Equal(primero.HuellaImpacto,orden.HuellaImpacto);
        Assert.NotEqual(primero.HuellaImpacto,sustitucion.HuellaImpacto);Assert.Equal(1,sustitucion.UsuariosAfectados);Assert.True(sustitucion.RequiereNuevoLogin);
    }
    [Fact]
    public void Impacto_completo_supera_PageSize_y_distingue_estados_de_persona_permiso_y_vinculo()
    {
        var servicio=new RbacImpactoGestionService(new RbacDelegacionGuardas());
        var contexto=new RbacAdministracionContexto(141,1,7,"gestion");
        var estado=new RbacEstadoGestion {
            Perfiles=[new(){Id=2,Codigo="OPERADOR",Activo=true}],
            Personas=Enumerable.Range(1000,201).Select(id=>new RbacPersonaGestion{Id=(uint)id,Activo=id!=1200}).ToArray(),
            Membresias=Enumerable.Range(1000,201).Select(id=>new RbacMembresiaGestion{UsuarioId=(uint)id,PerfilId=2,Activo=true}).ToArray(),
            Permisos=[new(){Id=10,Codigo="ADM_MENU_VER",Activo=true}],Concesiones=[new(){PerfilId=2,PermisoId=10,Activo=true}]
        };
        var desactivar=new RbacComandoCompartido{Familia="perfil",Operacion="desactivar",PerfilCodigo="OPERADOR"};
        Assert.Equal(200,servicio.CalcularImpactoEfectivoGestionRbac(contexto,desactivar,estado).UsuariosAfectados);
        estado.Permisos[0].Activo=false;Assert.Equal(0,servicio.CalcularImpactoEfectivoGestionRbac(contexto,desactivar,estado).UsuariosAfectados);
        estado.Permisos[0].Activo=true;estado.Concesiones[0].Activo=false;Assert.Equal(0,servicio.CalcularImpactoEfectivoGestionRbac(contexto,desactivar,estado).UsuariosAfectados);
        estado.Concesiones[0].Activo=true;estado.Perfiles[0].Activo=false;
        var activar=new RbacComandoCompartido{Familia="perfil",Operacion="activar",PerfilCodigo="OPERADOR"};
        Assert.Equal(200,servicio.CalcularImpactoEfectivoGestionRbac(contexto,activar,estado).UsuariosAfectados);
        estado.Membresias[0].Activo=false;Assert.Equal(199,servicio.CalcularImpactoEfectivoGestionRbac(contexto,activar,estado).UsuariosAfectados);
    }

}

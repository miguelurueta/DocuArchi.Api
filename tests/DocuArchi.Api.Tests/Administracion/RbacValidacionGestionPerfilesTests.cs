using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using Moq;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacValidacionGestionPerfilesTests
{
    public static IEnumerable<object[]> CasosValidacion()
    {
        foreach(var comando in RbacGestionPerfilesTests.Comandos())
        foreach(var caso in new[]{"clave_ausente","clave_vacia","clave_formato","clave_cero","clave_sin_guiones","motivo_vacio","motivo_espacios","motivo_largo","motivo_unicode","motivo_nulo_interno"})
            yield return [comando[0],comando[1],comando[2],comando[3],caso];
    }

    [Theory,MemberData(nameof(CasosValidacion))]
    public async Task Seis_comandos_explican_clave_y_motivo_sin_persistir_ni_publicar_valores(string verbo,string ruta,string permiso,object original,string caso)
    {
        var repo=new Mock<IRbacGestionPerfilesRepository>(MockBehavior.Strict);
        var registros=new ConcurrentQueue<string>();
        await using var host=await RbacHttpProductionTests.IniciarAsync(registros:registros,configurarGestion:s=>s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente=RbacHttpProductionTests.Cliente(host,permiso);
        var cuerpo=JsonSerializer.SerializeToElement(original).EnumerateObject().ToDictionary(p=>p.Name,p=>(object?)p.Value);
        string? clave=Guid.NewGuid().ToString("D");var claveOriginal=clave;
        var codigo=caso switch {
            "clave_ausente" or "clave_vacia"=>"RBAC_CLAVE_IDEMPOTENCIA_AUSENTE",
            "clave_formato" or "clave_cero" or "clave_sin_guiones"=>"RBAC_CLAVE_IDEMPOTENCIA_INVALIDA",
            "motivo_vacio" or "motivo_espacios"=>"RBAC_MOTIVO_OBLIGATORIO",
            "motivo_largo"=>"RBAC_MOTIVO_DEMASIADO_LARGO",
            _=>"RBAC_MOTIVO_CARACTERES_INVALIDOS"};
        switch(caso){
            case "clave_ausente":clave=null;break;
            case "clave_vacia":clave="";break;
            case "clave_formato":clave="valor-privado-clave";break;
            case "clave_cero":clave=Guid.Empty.ToString("D");break;
            case "clave_sin_guiones":clave=Guid.NewGuid().ToString("N");break;
            case "motivo_vacio":cuerpo["Motivo"]="";break;
            case "motivo_espacios":cuerpo["Motivo"]="   ";break;
            case "motivo_largo":cuerpo["Motivo"]=new string('x',251)+"contenido-privado";break;
            case "motivo_unicode":cuerpo["Motivo"]="contenido-privado-😀";break;
            case "motivo_nulo_interno":cuerpo["Motivo"]="contenido-privado-\0";break;
        }
        var response=await RbacGestionPerfilesTests.EnviarAsync(cliente,verbo,ruta,cuerpo,clave);
        Assert.Equal(HttpStatusCode.BadRequest,response.StatusCode);
        var texto=await response.Content.ReadAsStringAsync();using var json=JsonDocument.Parse(texto);var body=json.RootElement;
        Assert.False(body.GetProperty("success").GetBoolean());Assert.Equal(JsonValueKind.Null,body.GetProperty("data").ValueKind);
        Assert.Equal("RBAC_SOLICITUD_INVALIDA",body.GetProperty("message").GetString());
        var error=body.GetProperty("errors")[0];Assert.Equal("RBAC_SOLICITUD_INVALIDA",error.GetProperty("Code").GetString());
        var mensaje=error.GetProperty("UserMessage").GetString()!;Assert.NotEqual("Revise los parámetros de la consulta.",mensaje);
        var esperado=codigo switch {
            "RBAC_CLAVE_IDEMPOTENCIA_AUSENTE"=>"Falta la clave de idempotencia. Envíe el encabezado Idempotency-Key con un UUID válido para esta operación.",
            "RBAC_CLAVE_IDEMPOTENCIA_INVALIDA"=>"La clave de idempotencia no es válida. Envíe Idempotency-Key como UUID con guiones, distinto de cero.",
            "RBAC_MOTIVO_OBLIGATORIO"=>"El motivo es obligatorio. Escriba una explicación de la operación antes de confirmar.",
            "RBAC_MOTIVO_DEMASIADO_LARGO"=>"El motivo supera los 250 caracteres. Reduzca la explicación y vuelva a confirmar.",
            _=>"El motivo contiene caracteres que el sistema no admite. Quite símbolos no compatibles, como emojis, y caracteres nulos."};
        Assert.Equal(esperado,mensaje);
        var meta=body.GetProperty("meta");var requestId=meta.GetProperty("RequestId").GetString()!;Assert.False(string.IsNullOrWhiteSpace(requestId));
        var diag=meta.GetProperty("Metadata");Assert.Equal("validacion",diag.GetProperty("Stage").GetString());
        Assert.Equal(caso.StartsWith("clave_")?"validar_clave":"validar_intencion",diag.GetProperty("Operation").GetString());
        Assert.Equal(codigo,diag.GetProperty("TechnicalCode").GetString());Assert.False(string.IsNullOrWhiteSpace(diag.GetProperty("TechnicalDetail").GetString()));
        Assert.Contains(registros,line=>line.Contains(requestId)&&line.Contains("stage=validacion")&&line.Contains("errorCode=RBAC_SOLICITUD_INVALIDA")&&line.Contains("usuarioId=141"));
        foreach(var privado in new[]{"valor-privado-clave","contenido-privado","rbac.validation.reason",claveOriginal!}){
            Assert.DoesNotContain(privado,texto);Assert.DoesNotContain(registros,line=>line.Contains(privado));
        }
        if(!string.IsNullOrEmpty(clave)){Assert.DoesNotContain(clave,texto);Assert.DoesNotContain(registros,line=>line.Contains(clave));}
        repo.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("desconocida")]
    [InlineData("sin_causa")]
    [InlineData("operacion_distinta")]
    [InlineData("etapa_distinta")]
    [InlineData("causa_no_textual")]
    [InlineData("dependencia")]
    [InlineData("commit_incierto")]
    [InlineData("codigo_distinto")]
    public async Task Causa_de_validacion_no_se_infiere_fuera_de_contexto_ni_oculta_commit_incierto(string variante)
    {
        var causa=new RbacAdministracionException(variante=="codigo_distinto"?"RBAC_ESTADO_EN_CONFLICTO":"RBAC_SOLICITUD_INVALIDA",variante=="etapa_distinta"?"persistencia":"validacion",variante=="operacion_distinta"?"consultar_rbac":"validar_intencion",variante=="dependencia"?new Exception("password=privado"):null);
        if(variante!="sin_causa")causa.Data["rbac.validation.reason"]=variante switch {"desconocida"=>"SELECT password=privado", "causa_no_textual"=>17, _=>(object)"motivo_ausente"};
        Exception error=causa;
        if(variante=="commit_incierto"){
            var diagnostico=new DatabaseOperationDiagnostics();diagnostico.AttemptCommit();diagnostico.Capture("fixture.commit",causa);error=new DatabaseOperationDiagnosticException(diagnostico);
        }
        var repo=new Mock<IRbacGestionPerfilesRepository>();
        repo.Setup(r=>r.EjecutarGestionPerfilOAsignacionRbacAsync(It.IsAny<RbacAdministracionContexto>(),It.IsAny<RbacComandoCompartido>(),It.IsAny<string>(),It.IsAny<Func<RbacEstadoGestion,RbacImpactoGestion>>(),It.IsAny<CancellationToken>())).ThrowsAsync(error);
        await using var host=await RbacHttpProductionTests.IniciarAsync(configurarGestion:s=>s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_USUARIO_REVOCAR");
        var response=await RbacGestionPerfilesTests.EnviarAsync(cliente,"POST","/usuarios/142/perfiles/OPERADOR/revocar",new{Motivo="Explicacion privada",EstadoEsperado="activo",HuellaImpactoEsperada=new string('a',64)},Guid.NewGuid().ToString("D"));
        Assert.Equal(variante=="commit_incierto"?503:variante=="codigo_distinto"?409:400,(int)response.StatusCode);
        var text=await response.Content.ReadAsStringAsync();using var json=JsonDocument.Parse(text);var body=json.RootElement;
        Assert.Equal(variante=="commit_incierto"?"RBAC_RESULTADO_INCIERTO":variante=="codigo_distinto"?"RBAC_ESTADO_EN_CONFLICTO":"RBAC_SOLICITUD_INVALIDA",body.GetProperty("message").GetString());
        var diag=body.GetProperty("meta").GetProperty("Metadata");Assert.Equal(variante=="dependencia"?"DEPENDENCY_CAUSE_AVAILABLE":"NO_ADDITIONAL_CAUSE",diag.GetProperty("TechnicalCode").GetString());
        if(variante=="commit_incierto")Assert.Equal("confirmar_unidad",diag.GetProperty("Operation").GetString());
        else if(variante!="codigo_distinto")Assert.Equal("Revise los parámetros de la consulta.",body.GetProperty("errors")[0].GetProperty("UserMessage").GetString());
        foreach(var privado in new[]{"password=privado","SELECT","rbac.validation.reason","Explicacion privada"})Assert.DoesNotContain(privado,text);
    }
}

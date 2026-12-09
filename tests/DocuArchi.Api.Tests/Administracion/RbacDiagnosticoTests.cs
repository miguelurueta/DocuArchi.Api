using System.Data;
using System.Text.Json;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacDiagnosticoTests
{
    private sealed class Registro : ILogger<RbacErrorResponseFactory>
    {
        public List<string> Lineas { get; }=[];
        public IDisposable? BeginScope<TState>(TState state) where TState:notnull => null;
        public bool IsEnabled(LogLevel logLevel)=>true;
        public void Log<TState>(LogLevel level,EventId id,TState state,Exception? exception,Func<TState,Exception?,string> formatter)
        { Assert.Null(exception); Lineas.Add(formatter(state,exception)); }
    }

    [Fact] public void Respuesta_y_logs_comparten_correlacion_y_no_copian_secretos_antes_de_truncar()
    {
        var log=new Registro(); var fabrica=new RbacErrorResponseFactory(log);
        var privado=new string('x',12000)+"password=privado; token=secreto; SELECT persona FROM tabla; C:\\privado\\datos";
        var error=fabrica.CrearRespuestaErrorAdministrativoRbac(new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE","persistencia","consultar_filas",new Exception(privado)),"correlacion-rbac",17,141);
        var json=JsonSerializer.Serialize(error.Respuesta);
        Assert.Equal(503,error.EstadoHttp); Assert.Equal("correlacion-rbac",error.Respuesta.meta!.RequestId);
        Assert.Contains("correlacion-rbac",Assert.Single(log.Lineas));
        foreach(var secreto in new[]{"privado","secreto","SELECT","C:\\",new string('x',100)}) {
            Assert.DoesNotContain(secreto,json); Assert.DoesNotContain(secreto,log.Lineas[0]);
        }
        Assert.Equal("persistencia",error.Respuesta.meta.Metadata!["Stage"]);
        Assert.Equal("consultar_filas",error.Respuesta.meta.Metadata["Operation"]);
    }

    [Fact] public void Causa_desconocida_no_se_inventa_y_resultado_fallido_sin_excepcion_se_distingue()
    {
        var fabrica=new RbacErrorResponseFactory(new Registro());
        var desconocida=fabrica.CrearRespuestaErrorAdministrativoRbac(new Exception("detalle privado"),"fixture",0);
        Assert.Equal("CAUSE_UNCLASSIFIED",desconocida.Respuesta.meta!.Metadata!["TechnicalCode"]);
        var resultadoFallido=fabrica.CrearRespuestaErrorAdministrativoRbac(new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE","persistencia","consultar_filas"),"fixture",0);
        Assert.Equal("NO_ADDITIONAL_CAUSE",resultadoFallido.Respuesta.meta!.Metadata!["TechnicalCode"]);
        Assert.Equal(503,resultadoFallido.EstadoHttp);
    }

    [Fact] public void Correlacion_no_confiable_se_reemplaza_sin_registrarla()
    {
        var log=new Registro(); var fabrica=new RbacErrorResponseFactory(log);
        var resultado=fabrica.CrearRespuestaErrorAdministrativoRbac(new Exception(),"token=privado\r\n"+new string('s',100),0);
        Assert.Matches("^[a-f0-9]{32}$",resultado.Respuesta.meta!.RequestId!);
        Assert.DoesNotContain("privado",string.Join("",log.Lineas));
    }

    private static RbacUnidadTrabajo Unidad(Mock<IDbTransaction> transaction, bool fuenteDisponible=true,int codigoResultado=0)
    {
        var connection=new Mock<IDbConnection>(); connection.Setup(c=>c.BeginTransaction(IsolationLevel.RepeatableRead)).Returns(transaction.Object);
        var factory=new Mock<IDbConnectionFactory>(); factory.Setup(f=>f.GetAvailableAliases()).Returns(["gestion"]);
        factory.Setup(f=>f.ProviderBsd()).Returns("mysql"); factory.Setup(f=>f.GetOpenConnectionAsync("gestion")).ReturnsAsync(connection.Object);
        var engine=new Mock<IDapperCrudEngine>();
        engine.Setup(e=>e.GetAllBeginTransAsync<RbacValorNumerico>(It.IsAny<QueryOptions>(),connection.Object,transaction.Object,false))
            .ReturnsAsync(new QueryResult<RbacValorNumerico> { Success=fuenteDisponible,Data=[new() { Valor=1 }],ErrorCode=codigoResultado,
                ErrorMessage=codigoResultado==0 ? "" : "password=privado; SELECT datos FROM tabla" });
        return new(factory.Object,engine.Object);
    }

    [Fact] public async Task Rollback_secundario_no_reemplaza_causa_primaria()
    {
        var transaction=new Mock<IDbTransaction>(); transaction.Setup(t=>t.Rollback()).Throws(new Exception("password=secundario"));
        var primaria=new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE","auditoria","insertar_evento",new Exception("password=primario"));
        var ex=await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>Unidad(transaction).EjecutarTrabajoRbacConAutorizacionVigenteAsync<int>(new(141,1,7,"gestion"),"ADM_RBAC_CONSULTAR",false,_=>Task.FromException<int>(primaria)));
        Assert.Same(primaria,ex.Diagnostic.Cause); Assert.Single(ex.Diagnostic.Secondary);
        var publico=new RbacErrorResponseFactory(new Registro()).CrearRespuestaErrorAdministrativoRbac(ex,"rollback",1);
        Assert.Equal(503,publico.EstadoHttp); Assert.Equal(true,publico.Respuesta.meta!.Metadata!["SecondaryFailure"]);
        Assert.DoesNotContain("password",JsonSerializer.Serialize(publico));
    }

    [Fact] public async Task Resultado_del_engine_fallido_sin_excepcion_llega_como_503_con_etapa_real()
    {
        var ex=await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>Unidad(new(),false).EjecutarTrabajoRbacConAutorizacionVigenteAsync(new(141,1,7,"gestion"),"ADM_RBAC_CONSULTAR",false,_=>Task.FromResult(1)));
        var causa=Assert.IsType<RbacAdministracionException>(ex.Diagnostic.Cause); Assert.Null(causa.InnerException);
        var respuesta=new RbacErrorResponseFactory(new Registro()).CrearRespuestaErrorAdministrativoRbac(ex,"sin-causa",0);
        Assert.Equal(503,respuesta.EstadoHttp); Assert.Equal("persistencia",respuesta.Respuesta.meta!.Metadata!["Stage"]);
        Assert.Equal("NO_ADDITIONAL_CAUSE",respuesta.Respuesta.meta.Metadata["TechnicalCode"]);
    }

    [Fact] public async Task Resultado_sin_excepcion_preserva_codigo_y_detalle_interno_sin_exponerlo()
    {
        var ex=await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>Unidad(new(),false,1270).EjecutarTrabajoRbacConAutorizacionVigenteAsync(new(141,1,7,"gestion"),"ADM_RBAC_CONSULTAR",false,_=>Task.FromResult(1)));
        var causa=Assert.IsType<RbacAdministracionException>(ex.Diagnostic.Cause); Assert.Null(causa.InnerException);
        Assert.Equal(1270,causa.Data["rbac.engine.error_code"]); Assert.Contains("privado",Assert.IsType<string>(causa.Data["rbac.engine.error_message"]));
        var log=new Registro(); var respuesta=new RbacErrorResponseFactory(log).CrearRespuestaErrorAdministrativoRbac(ex,"resultado-con-codigo",0);
        Assert.Equal(503,respuesta.EstadoHttp); Assert.Equal("ENGINE_1270",respuesta.Respuesta.meta!.Metadata!["TechnicalCode"]);
        Assert.DoesNotContain("privado",JsonSerializer.Serialize(respuesta)); Assert.DoesNotContain("SELECT",string.Join("",log.Lineas));
    }

    [Fact] public async Task Fallo_de_commit_es_resultado_incierto_no_rollback_confirmado()
    {
        var transaction=new Mock<IDbTransaction>(); transaction.Setup(t=>t.Commit()).Throws(new Exception("conexion perdida"));
        var ex=await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>Unidad(transaction).EjecutarTrabajoRbacConAutorizacionVigenteAsync(new(141,1,7,"gestion"),"ADM_RBAC_CONSULTAR",false,_=>Task.FromResult(1)));
        Assert.True(ex.Diagnostic.CommitAttempted); Assert.False(ex.Diagnostic.CommitConfirmed);
        var publico=new RbacErrorResponseFactory(new Registro()).CrearRespuestaErrorAdministrativoRbac(ex,"commit",1);
        Assert.Equal("RBAC_RESULTADO_INCIERTO",publico.Respuesta.message); Assert.Equal(503,publico.EstadoHttp);
    }
}

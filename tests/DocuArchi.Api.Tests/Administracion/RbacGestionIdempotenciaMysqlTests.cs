using System.Net;
using System.Text.Json;
using Dapper;
using MySql.Data.MySqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using Moq;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.DataAccess;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

[Collection("SCRUM504_FIXTURE")]
public sealed class RbacGestionIdempotenciaMysqlTests
{
    private const string Base=RbacGestionPerfilesTests.Base;
    private static async Task<T> SqlAsync<T>(string sql,object? args=null) {
        await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();return await c.ExecuteScalarAsync<T>(sql,args);
    }
    private static async Task EjecutarAsync(string sql,object? args=null) {
        await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();await c.ExecuteAsync(sql,args);
    }
    private static async Task<JsonElement> LeerAsync(HttpResponseMessage r,int esperado) {
        var texto=await r.Content.ReadAsStringAsync();Assert.True((int)r.StatusCode==esperado,texto);using var j=JsonDocument.Parse(texto);return j.RootElement.Clone();
    }
    [RbacFixtureFact] public Task Crear_concurrente_reproduce_201_y_reautoriza()=>VerificarComandoAsync("crear");
    [RbacFixtureFact] public Task Editar_concurrente_conserva_resultado_historico_y_reautoriza()=>VerificarComandoAsync("editar");
    [RbacFixtureFact] public Task Activar_concurrente_reproduce_aunque_cambie_impacto_y_reautoriza()=>VerificarComandoAsync("activar");
    [RbacFixtureFact] public Task Desactivar_concurrente_reproduce_aunque_cambie_impacto_y_reautoriza()=>VerificarComandoAsync("desactivar");
    [RbacFixtureFact] public Task Asignar_concurrente_no_duplica_membresia_y_reautoriza()=>VerificarComandoAsync("asignar");
    [RbacFixtureFact] public Task Revocar_concurrente_preserva_autoria_y_reautoriza()=>VerificarComandoAsync("revocar");

    private static async Task VerificarComandoAsync(string op)
    {
        var codigo="SCRUM505_IDEM_"+Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var key=Guid.NewGuid().ToString("D");uint perfilId=0;
        var capacidad=op switch {"crear"=>"ADM_RBAC_PERFIL_CREAR","editar"=>"ADM_RBAC_PERFIL_EDITAR","asignar"=>"ADM_RBAC_USUARIO_ASIGNAR","revocar"=>"ADM_RBAC_USUARIO_REVOCAR",_=>"ADM_RBAC_PERFIL_ESTADO"};
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true);
        using var c=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        try {
            var body=new Dictionary<string,object?>{{"Motivo","Intencion aislada"}};
            var ruta=op=="crear" ? "/perfiles" : op=="editar" ? "/perfiles/"+codigo : op is "asignar" or "revocar" ? "/usuarios/142/perfiles/"+codigo+"/"+op : "/perfiles/"+codigo+"/"+op;
            var verbo=op=="editar" ? "PATCH" : "POST";var http=op=="crear" ? 201 : 200;
            if(op!="crear") {
                await EjecutarAsync("INSERT INTO adm_perfil(codigo,nombre,activo,creado_en) VALUES(@codigo,'Inicial',@activo,UTC_TIMESTAMP())",new{codigo,activo=op!="activar"});
                perfilId=await SqlAsync<uint>("SELECT id_perfil FROM adm_perfil WHERE codigo=@codigo",new{codigo});
                if(op=="revocar")await EjecutarAsync("INSERT INTO adm_usuario_perfil(id_Remit_Dest_Int,id_perfil,activo,asignado_en,asignado_por) VALUES(142,@perfilId,1,UTC_TIMESTAMP(),141)",new{perfilId});
            }
            if(op is "crear" or "editar") {
                body["Nombre"]="Nombre nuevo";body["Descripcion"]="Descripcion nueva";body["EstadoEsperado"]=op=="crear" ? "ausente" : "activo";
                if(op=="crear")body["Codigo"]=codigo;
                else {body["NombreEsperado"]="Inicial";body["DescripcionEsperada"]=null;}
            } else {
                var revision=await LeerAsync(await c.GetAsync(Base+"/perfiles/"+codigo+"?OperacionImpacto="+op+(op is "asignar" or "revocar" ? "&UsuarioImpactoId=142" : "")),200);
                var impacto=revision.GetProperty("meta").GetProperty("Metadata").GetProperty("Impacto");
                body["EstadoEsperado"]=impacto.GetProperty("EstadoAnterior").GetString();body["HuellaImpactoEsperada"]=impacto.GetProperty("HuellaImpacto").GetString();
            }
            var responses=await Task.WhenAll(RbacGestionPerfilesTests.EnviarAsync(c,verbo,ruta,body,key),RbacGestionPerfilesTests.EnviarAsync(c,verbo,ruta,body,key));
            var resultados=new[]{await LeerAsync(responses[0],http),await LeerAsync(responses[1],http)};
            Assert.Single(resultados,x=>x.GetProperty("data").GetProperty("Reproducido").GetBoolean());
            Assert.All(resultados,x=>Assert.True(x.GetProperty("data").GetProperty("CambioAplicado").GetBoolean()));
            if(perfilId==0)perfilId=await SqlAsync<uint>("SELECT id_perfil FROM adm_perfil WHERE codigo=@codigo",new{codigo});
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key}));
            var original=resultados[0].GetProperty("data").GetProperty("EstadoActual").GetString();
            await EjecutarAsync("UPDATE adm_perfil SET activo=1-activo WHERE id_perfil=@perfilId",new{perfilId});
            var replay=await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(c,verbo,ruta,body,key),http);
            Assert.True(replay.GetProperty("data").GetProperty("Reproducido").GetBoolean());Assert.Equal(original,replay.GetProperty("data").GetProperty("EstadoActual").GetString());
            var divergente=new Dictionary<string,object?>(body){["Motivo"]="Otra intencion"};
            Assert.Equal(HttpStatusCode.Conflict,(await RbacGestionPerfilesTests.EnviarAsync(c,verbo,ruta,divergente,key)).StatusCode);
            await EjecutarAsync("UPDATE adm_perfil_permiso pp JOIN adm_permiso pe ON pe.id_permiso=pp.id_permiso SET pp.activo=0 WHERE pp.id_perfil=1 AND pe.codigo=@capacidad",new{capacidad});
            Assert.Equal(HttpStatusCode.Forbidden,(await RbacGestionPerfilesTests.EnviarAsync(c,verbo,ruta,body,key)).StatusCode);
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key}));
        } finally {
            await EjecutarAsync("UPDATE adm_perfil_permiso pp JOIN adm_permiso pe ON pe.id_permiso=pp.id_permiso SET pp.activo=1 WHERE pp.id_perfil=1 AND pe.codigo=@capacidad",new{capacidad});
            if(perfilId==0)perfilId=await SqlAsync<uint>("SELECT COALESCE(MAX(id_perfil),0) FROM adm_perfil WHERE codigo=@codigo",new{codigo});
            foreach(var tabla in new[]{"adm_rbac_gestion_evento","adm_usuario_perfil","adm_perfil_permiso","adm_perfil"})await EjecutarAsync("DELETE FROM "+tabla+" WHERE id_perfil=@perfilId",new{perfilId});
        }
    }

    [RbacFixtureFact]
    public async Task Comando_confirmado_permanece_exitoso_si_falla_GET_posterior()
    {
        var codigo="SCRUM505_LECTURA_"+Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();var key=Guid.NewGuid().ToString("D");
        var lectura=new Mock<IRbacAdministracionConsultasRepository>();
        lectura.Setup(r=>r.ConsultarProyeccionAdministrativaRbacAsync(It.IsAny<RbacAdministracionContexto>(),It.IsAny<RbacConsultaCriterios>(),It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE","consulta","consultar_filas"));
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true,configurarGestion:s=>s.Replace(ServiceDescriptor.Singleton(lectura.Object)));
        using var c=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        try {
            var body=new{Codigo=codigo,Nombre="Creado",Descripcion=(string?)null,Motivo="Confirmacion independiente",EstadoEsperado="ausente"};
            await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",body,key),201);
            Assert.Equal(HttpStatusCode.ServiceUnavailable,(await c.GetAsync(Base+"/perfiles/"+codigo)).StatusCode);
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil WHERE codigo=@codigo",new{codigo}));
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key}));
            var replay=await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",body,key),201);Assert.True(replay.GetProperty("data").GetProperty("Reproducido").GetBoolean());
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key}));
        } finally {await EjecutarAsync("DELETE FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key});await EjecutarAsync("DELETE FROM adm_perfil WHERE codigo=@codigo",new{codigo});}
    }

    private sealed class RegistroAuditoriaFallida(IRbacRegistroComandoRepository interno) : IRbacRegistroComandoRepository
    {
        public Task<RbacComandoConfirmado> AplicarOReproducirComandoRbacAuditadoAsync(RbacAdministracionContexto contexto,RbacComandoCompartido comando,string requestId,
            Func<RbacSesionRepositorio,Task<RbacResultadoComando>> aplicar,CancellationToken cancellationToken=default)
            => interno.AplicarOReproducirComandoRbacAuditadoAsync(contexto,comando,requestId,async sesion=> {
                var r=await aplicar(sesion);
                await sesion.RegistrarEventoAuditoriaComandoRbacAsync(new(){["clave_idempotencia"]=comando.Clave.ToString("D"),["huella_solicitud"]=new string('a',64),
                    ["familia"]=comando.Familia,["operacion"]=comando.Operacion,["id_perfil"]=r.PerfilId,["perfil_codigo"]=comando.PerfilCodigo,
                    ["id_actor"]=uint.MaxValue,["estado_anterior"]=r.EstadoAnterior,["estado_actual"]=r.EstadoActual,["cambio_aplicado"]=true,
                    ["motivo"]="Fallo sintetico",["request_id"]=requestId,["fecha_utc"]=DateTime.UtcNow,["resultado_json"]="{}",["estado_http"]=201});
                return r;
            },cancellationToken);
    }

    [RbacFixtureFact]
    public async Task Fallo_real_FK_de_auditoria_revierte_perfil_creado_y_preserva_causa_HTTP()
    {
        var codigo="SCRUM505_FALLO_"+Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();var key=Guid.NewGuid().ToString("D");
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true,configurarGestion:s=>s.Replace(ServiceDescriptor.Scoped<IRbacRegistroComandoRepository>(p=>new RegistroAuditoriaFallida(new RbacRegistroComandoRepository(p.GetRequiredService<IRbacUnidadTrabajo>())))));
        using var c=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        var r=await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",new{Codigo=codigo,Nombre="Rollback",Descripcion=(string?)null,Motivo="Fallo auditoria",EstadoEsperado="ausente"},key),503);
        Assert.Equal("auditoria",r.GetProperty("meta").GetProperty("Metadata").GetProperty("Stage").GetString());
        Assert.Equal("MYSQL_1452",r.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
        Assert.Equal(0,await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil WHERE codigo=@codigo",new{codigo}));
        Assert.Equal(0,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key}));
    }
    private sealed class UnidadConfirmacionPerdida(IRbacUnidadTrabajo unidad,Func<bool> perderConfirmacion) : IRbacUnidadTrabajo
    {
        public async Task<T> EjecutarTrabajoRbacConAutorizacionVigenteAsync<T>(RbacAdministracionContexto contexto,string capacidad,bool escritura,
            Func<RbacSesionRepositorio,Task<T>> trabajo,CancellationToken cancellationToken=default)
        {
            var resultado=await unidad.EjecutarTrabajoRbacConAutorizacionVigenteAsync(contexto,capacidad,escritura,trabajo,cancellationToken);
            if(escritura && perderConfirmacion()) {
                var diagnostico=new DatabaseOperationDiagnostics();diagnostico.AttemptCommit();
                diagnostico.Capture("fixture.confirmacion",new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE","commit","confirmar_unidad",new IOException("Confirmacion sintetica perdida")));
                throw new DatabaseOperationDiagnosticException(diagnostico);
            }
            return resultado;
        }
    }

    [RbacFixtureFact]
    public async Task Confirmacion_perdida_tras_commit_real_se_reconcilia_con_misma_clave_y_un_solo_evento()
    {
        var codigo="SCRUM505_INCIERTO_"+Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();var key=Guid.NewGuid().ToString("D");var pendiente=1;
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true,configurarGestion:s=>s.Replace(ServiceDescriptor.Scoped<IRbacUnidadTrabajo>(p=>
            new UnidadConfirmacionPerdida(new RbacUnidadTrabajo(p.GetRequiredService<IDbConnectionFactory>(),p.GetRequiredService<IDapperCrudEngine>()),()=>Interlocked.Exchange(ref pendiente,0)==1))));
        using var c=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        try {
            var body=new{Codigo=codigo,Nombre="Incierto",Descripcion=(string?)null,Motivo="Confirmacion perdida controlada",EstadoEsperado="ausente"};
            var incierto=await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",body,key),503);
            Assert.Equal("RBAC_RESULTADO_INCIERTO",incierto.GetProperty("message").GetString());
            var meta=incierto.GetProperty("meta").GetProperty("Metadata");Assert.True(meta.GetProperty("CommitAttempted").GetBoolean());Assert.False(meta.GetProperty("CommitConfirmed").GetBoolean());
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil WHERE codigo=@codigo",new{codigo}));
            var replay=await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",body,key),201);
            Assert.True(replay.GetProperty("data").GetProperty("Reproducido").GetBoolean());Assert.True(replay.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key}));
        } finally {await EjecutarAsync("DELETE FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key});await EjecutarAsync("DELETE FROM adm_perfil WHERE codigo=@codigo",new{codigo});}
    }

}

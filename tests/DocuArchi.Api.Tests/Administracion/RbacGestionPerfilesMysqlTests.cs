using System.Net;
using System.Text.Json;
using Dapper;
using MySql.Data.MySqlClient;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

[Collection("SCRUM504_FIXTURE")]
public sealed class RbacGestionPerfilesMysqlTests
{
    private const string Base=RbacGestionPerfilesTests.Base;
    private static async Task<T> SqlAsync<T>(string sql,object? parametros=null)
    {
        await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();
        return await c.ExecuteScalarAsync<T>(sql,parametros);
    }
    private static async Task EjecutarAsync(string sql,object? parametros=null)
    {
        await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();await c.ExecuteAsync(sql,parametros);
    }
    private static async Task<JsonElement> JsonAsync(HttpResponseMessage respuesta,int esperado=200)
    {
        var texto=await respuesta.Content.ReadAsStringAsync();Assert.True((int)respuesta.StatusCode==esperado,texto);
        using var j=JsonDocument.Parse(texto);return j.RootElement.Clone();
    }
    private static async Task<object> RevisionAsync(HttpClient c,string perfil,string operacion,uint? usuario=null)
    {
        var j=await JsonAsync(await c.GetAsync(Base+"/perfiles/"+perfil+"?OperacionImpacto="+operacion+(usuario.HasValue ? "&UsuarioImpactoId="+usuario : "")));
        var impacto=j.GetProperty("meta").GetProperty("Metadata").GetProperty("Impacto");
        return new {Motivo="Recorrido aislado SCRUM505",EstadoEsperado=impacto.GetProperty("EstadoAnterior").GetString(),HuellaImpactoEsperada=impacto.GetProperty("HuellaImpacto").GetString()};
    }

    [RbacFixtureFact]
    public async Task Seis_comandos_reales_transiciones_noop_replay_impacto_y_R06_paginado()
    {
        var codigo="SCRUM505_"+Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var permiso="ADM_"+codigo;uint perfilId=0,permisoId=0;
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true);
        using var c=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        try {
            var keyCrear=Guid.NewGuid().ToString("D");
            var crear=new{Codigo=codigo,Nombre="Perfil de prueba",Descripcion=(string?)null,Motivo="Creacion aislada",EstadoEsperado="ausente"};
            var r=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",crear,keyCrear),201);
            Assert.True(r.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());Assert.False(r.GetProperty("data").GetProperty("Reproducido").GetBoolean());
            Assert.Equal("inactivo",r.GetProperty("data").GetProperty("EstadoActual").GetString());
            perfilId=await SqlAsync<uint>("SELECT id_perfil FROM adm_perfil WHERE codigo=@codigo",new{codigo});
            Assert.Equal(0,await SqlAsync<int>("SELECT COUNT(*) FROM adm_usuario_perfil WHERE id_perfil=@perfilId",new{perfilId}));
            Assert.Equal(0,await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil_permiso WHERE id_perfil=@perfilId",new{perfilId}));
            var editar=new{Nombre="Perfil de prueba",Descripcion=(string?)null,NombreEsperado="Perfil de prueba",DescripcionEsperada=(string?)null,Motivo="Noop aislado",EstadoEsperado="inactivo"};
            var keyNoop=Guid.NewGuid().ToString("D");
            var noop=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"PATCH","/perfiles/"+codigo,editar,keyNoop));
            Assert.False(noop.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());Assert.False(noop.GetProperty("data").GetProperty("Reproducido").GetBoolean());
            var noopReplay=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"PATCH","/perfiles/"+codigo,editar,keyNoop));
            Assert.False(noopReplay.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());Assert.True(noopReplay.GetProperty("data").GetProperty("Reproducido").GetBoolean());
            var editado=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"PATCH","/perfiles/"+codigo,
                new{Nombre="Perfil editado",Descripcion="Descripcion nueva",NombreEsperado="Perfil de prueba",DescripcionEsperada=(string?)null,Motivo="Editar aislado",EstadoEsperado="inactivo"},Guid.NewGuid().ToString("D")));
            Assert.True(editado.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());
            Assert.Equal(HttpStatusCode.Conflict,(await RbacGestionPerfilesTests.EnviarAsync(c,"PATCH","/perfiles/"+codigo,editar,Guid.NewGuid().ToString("D"))).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",crear,Guid.NewGuid().ToString("D"))).StatusCode);
            await EjecutarAsync("INSERT INTO adm_permiso(codigo,nombre,modulo,activo,creado_en) VALUES(@permiso,'Unico de prueba','ADMINISTRADOR',1,UTC_TIMESTAMP())",new{permiso});
            permisoId=await SqlAsync<uint>("SELECT id_permiso FROM adm_permiso WHERE codigo=@permiso",new{permiso});
            await EjecutarAsync("INSERT INTO adm_perfil_permiso(id_perfil,id_permiso,activo,asignado_en,asignado_por) VALUES(@perfilId,@permisoId,1,UTC_TIMESTAMP(),141)",new{perfilId,permisoId});
            var activar=await RevisionAsync(c,codigo,"activar");
            await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles/"+codigo+"/activar",activar,Guid.NewGuid().ToString("D")));
            var vinculoLeido=await JsonAsync(await c.GetAsync(Base+"/usuarios/142/perfiles?PerfilCodigo="+codigo));
            Assert.Equal(0,vinculoLeido.GetProperty("meta").GetProperty("Total").GetInt32());
            var asignar=await RevisionAsync(c,codigo,"asignar",142);var keyAsignar=Guid.NewGuid().ToString("D");
            var asignado=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/asignar",asignar,keyAsignar));
            Assert.Equal(1,asignado.GetProperty("data").GetProperty("UsuariosAfectados").GetInt32());Assert.True(asignado.GetProperty("data").GetProperty("RequiereNuevoLogin").GetBoolean());
            var eventosAntesConflicto=await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@perfilId",new{perfilId});
            Assert.Equal(HttpStatusCode.Conflict,(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/asignar",asignar,Guid.NewGuid().ToString("D"))).StatusCode);
            Assert.Equal(eventosAntesConflicto,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@perfilId",new{perfilId}));
            var fecha=await SqlAsync<DateTime>("SELECT asignado_en FROM adm_usuario_perfil WHERE id_perfil=@perfilId AND id_Remit_Dest_Int=142",new{perfilId});
            var replay=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/asignar",asignar,keyAsignar));
            Assert.True(replay.GetProperty("data").GetProperty("Reproducido").GetBoolean());Assert.Equal(1,replay.GetProperty("data").GetProperty("UsuariosAfectados").GetInt32());
            Assert.NotEqual(asignado.GetProperty("meta").GetProperty("RequestId").GetString(),replay.GetProperty("meta").GetProperty("RequestId").GetString());
            var mismaAsignacion=await RevisionAsync(c,codigo,"asignar",142);var keyConcurrente=Guid.NewGuid().ToString("D");
            var antesEventos=await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@perfilId",new{perfilId});
            var concurrentes=await Task.WhenAll(RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/asignar",mismaAsignacion,keyConcurrente),RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/asignar",mismaAsignacion,keyConcurrente));
            var resultados=new[]{await JsonAsync(concurrentes[0]),await JsonAsync(concurrentes[1])};
            Assert.Single(resultados,x=>x.GetProperty("data").GetProperty("Reproducido").GetBoolean());
            Assert.All(resultados,x=>Assert.False(x.GetProperty("data").GetProperty("CambioAplicado").GetBoolean()));
            Assert.Equal(antesEventos+1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@perfilId",new{perfilId}));
            Assert.Equal(fecha,await SqlAsync<DateTime>("SELECT asignado_en FROM adm_usuario_perfil WHERE id_perfil=@perfilId AND id_Remit_Dest_Int=142",new{perfilId}));
            var exacta=await JsonAsync(await c.GetAsync(Base+"/usuarios/142/perfiles?PerfilCodigo="+codigo+"&PageSize=1"));
            Assert.Equal(1,exacta.GetProperty("meta").GetProperty("Total").GetInt32());Assert.True(exacta.GetProperty("data")[0].GetProperty("RelacionActiva").GetBoolean());
            var primera=await JsonAsync(await c.GetAsync(Base+"/usuarios/142/perfiles?PageSize=1"));
            Assert.NotEqual(codigo,primera.GetProperty("data")[0].GetProperty("Perfil").GetProperty("Codigo").GetString());
            var ausencia=await JsonAsync(await c.GetAsync(Base+"/usuarios/142/perfiles?PerfilCodigo=NO_EXISTE"));
            Assert.Equal(0,ausencia.GetProperty("meta").GetProperty("Total").GetInt32());Assert.Equal(0,ausencia.GetProperty("data").GetArrayLength());
            var revocar=await RevisionAsync(c,codigo,"revocar",142);
            await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/revocar",revocar,Guid.NewGuid().ToString("D")));
            Assert.Equal(fecha,await SqlAsync<DateTime>("SELECT asignado_en FROM adm_usuario_perfil WHERE id_perfil=@perfilId AND id_Remit_Dest_Int=142",new{perfilId}));
            var inactiva=await JsonAsync(await c.GetAsync(Base+"/usuarios/142/perfiles?PerfilCodigo="+codigo));
            Assert.False(inactiva.GetProperty("data")[0].GetProperty("RelacionActiva").GetBoolean());Assert.True(inactiva.GetProperty("data")[0].GetProperty("Perfil").GetProperty("Activo").GetBoolean());
            await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/asignar",await RevisionAsync(c,codigo,"asignar",142),Guid.NewGuid().ToString("D")));
            Assert.Equal(0,await SqlAsync<int>("SELECT COUNT(*) FROM adm_usuario_perfil WHERE id_perfil=@perfilId AND revocado_en IS NOT NULL",new{perfilId}));
            var desactivar=await RevisionAsync(c,codigo,"desactivar");
            var desactivado=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles/"+codigo+"/desactivar",desactivar,Guid.NewGuid().ToString("D")));
            Assert.Equal(1,desactivado.GetProperty("data").GetProperty("UsuariosAfectados").GetInt32());
            Assert.Equal(1,await SqlAsync<int>("SELECT activo FROM adm_usuario_perfil WHERE id_perfil=@perfilId AND id_Remit_Dest_Int=142",new{perfilId}));
            var crearReplay=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",crear,keyCrear),201);
            Assert.True(crearReplay.GetProperty("data").GetProperty("Reproducido").GetBoolean());Assert.Equal("inactivo",crearReplay.GetProperty("data").GetProperty("EstadoActual").GetString());
            await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles/"+codigo+"/activar",await RevisionAsync(c,codigo,"activar"),Guid.NewGuid().ToString("D")));
            var historico=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",crear,keyCrear),201);
            Assert.Equal("inactivo",historico.GetProperty("data").GetProperty("EstadoActual").GetString());
            var vigente=await JsonAsync(await c.GetAsync(Base+"/perfiles/"+codigo));Assert.True(vigente.GetProperty("data").GetProperty("Activo").GetBoolean());
            var vieja=await RevisionAsync(c,codigo,"revocar",142);
            await EjecutarAsync("UPDATE adm_perfil_permiso SET id_permiso=@permisoId WHERE id_perfil=3 AND id_permiso=10",new{permisoId});
            var cantidadEventos=await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@perfilId",new{perfilId});
            var rechazada=await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/revocar",vieja,Guid.NewGuid().ToString("D"));Assert.Equal(HttpStatusCode.Conflict,rechazada.StatusCode);
            Assert.Equal(cantidadEventos,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@perfilId",new{perfilId}));
            var conservado=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/142/perfiles/"+codigo+"/revocar",await RevisionAsync(c,codigo,"revocar",142),Guid.NewGuid().ToString("D")));
            Assert.Equal(0,conservado.GetProperty("data").GetProperty("UsuariosAfectados").GetInt32());Assert.False(conservado.GetProperty("data").GetProperty("RequiereNuevoLogin").GetBoolean());
            await EjecutarAsync("UPDATE adm_perfil_permiso SET activo=0 WHERE id_perfil=1 AND id_permiso=5");
            Assert.Equal(HttpStatusCode.Forbidden,(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",crear,keyCrear)).StatusCode);
        } finally {
            await EjecutarAsync("UPDATE adm_perfil_permiso SET activo=1 WHERE id_perfil=1 AND id_permiso=5");
            if(permisoId!=0)await EjecutarAsync("UPDATE adm_perfil_permiso SET id_permiso=10 WHERE id_perfil=3 AND id_permiso=@permisoId",new{permisoId});
            if(perfilId!=0)foreach(var tabla in new[]{"adm_rbac_gestion_evento","adm_usuario_perfil","adm_perfil_permiso","adm_perfil"})await EjecutarAsync("DELETE FROM "+tabla+" WHERE id_perfil=@perfilId",new{perfilId});
            if(permisoId!=0)await EjecutarAsync("DELETE FROM adm_permiso WHERE id_permiso=@permisoId",new{permisoId});
        }
    }

    [RbacFixtureFact]
    public async Task Revocacion_ausente_no_fabrica_filas_y_permite_persona_inactiva()
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true);
        using var c=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        var key=Guid.NewGuid().ToString("D");
        try {
            var cuerpo=await RevisionAsync(c,"OPERADOR","revocar",143);
            var r=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/usuarios/143/perfiles/OPERADOR/revocar",cuerpo,key));
            Assert.False(r.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());Assert.Equal("ausente",r.GetProperty("data").GetProperty("EstadoActual").GetString());
            Assert.Equal(0,await SqlAsync<int>("SELECT COUNT(*) FROM adm_usuario_perfil WHERE id_perfil=2 AND id_Remit_Dest_Int=143"));
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key AND cambio_aplicado=0",new{key}));
            Assert.Equal(HttpStatusCode.Forbidden,(await c.GetAsync(Base+"/perfiles/ADMIN_SEGURIDAD_RBAC?OperacionImpacto=desactivar")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await c.GetAsync(Base+"/perfiles/OPERADOR?OperacionImpacto=asignar&UsuarioImpactoId=141")).StatusCode);
        } finally {await EjecutarAsync("DELETE FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new{key});}
    }

    [RbacFixtureFact]
    public async Task Crear_codigo_existente_y_equivalente_por_collation_devuelve_causa_precisa_sin_nuevos_registros()
    {
        var canonical="SCRUM505_DUP_"+Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var legacy=canonical.ToLowerInvariant();uint perfilId=0;
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true);
        using var c=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        try {
            await EjecutarAsync("INSERT INTO adm_perfil(codigo,nombre,activo,creado_en) VALUES(@legacy,'Perfil historico',0,UTC_TIMESTAMP())",new{legacy});
            perfilId=await SqlAsync<uint>("SELECT id_perfil FROM adm_perfil WHERE codigo=@legacy",new{legacy});
            var body=new{Codigo=canonical,Nombre="No debe insertarse",Descripcion=(string?)null,Motivo="Duplicado aislado",EstadoEsperado="ausente"};
            var result=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",body,Guid.NewGuid().ToString("D")),409);
            Assert.Equal("RBAC_ESTADO_EN_CONFLICTO",result.GetProperty("errors")[0].GetProperty("Code").GetString());
            Assert.Equal("Ya existe un perfil con ese código. Use un código diferente para crear el perfil.",result.GetProperty("errors")[0].GetProperty("UserMessage").GetString());
            Assert.Equal("RBAC_PERFIL_CODIGO_EXISTENTE",result.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
            await EjecutarAsync("UPDATE adm_perfil SET codigo=@canonical WHERE id_perfil=@perfilId",new{canonical,perfilId});
            var exacto=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST","/perfiles",body,Guid.NewGuid().ToString("D")),409);
            Assert.Equal("RBAC_PERFIL_CODIGO_EXISTENTE",exacto.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
            Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil WHERE codigo=@canonical",new{canonical}));
            Assert.Equal(0,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@perfilId",new{perfilId}));
            Assert.Equal("Perfil historico",await SqlAsync<string>("SELECT nombre FROM adm_perfil WHERE id_perfil=@perfilId",new{perfilId}));
        } finally {if(perfilId!=0)await EjecutarAsync("DELETE FROM adm_perfil WHERE id_perfil=@perfilId",new{perfilId});}
    }

    [RbacFixtureFact]
    public async Task Conflictos_de_estado_y_huella_se_distinguen_en_cuatro_operaciones_sin_mutar_recurso()
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true);
        using var c=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        var original=await SqlAsync<string?>("SELECT descripcion FROM adm_perfil WHERE id_perfil=2");
        try {
            foreach(var operation in new[]{"activar","desactivar","asignar","revocar"}) {
                var membership=operation is "asignar" or "revocar";
                var route=membership?"/usuarios/142/perfiles/OPERADOR/"+operation:"/perfiles/OPERADOR/"+operation;
                var review=await JsonAsync(await c.GetAsync(Base+"/perfiles/OPERADOR?OperacionImpacto="+operation+(membership?"&UsuarioImpactoId=142":"")));
                var impact=review.GetProperty("meta").GetProperty("Metadata").GetProperty("Impacto");
                var current=impact.GetProperty("EstadoAnterior").GetString();var hash=impact.GetProperty("HuellaImpacto").GetString();
                var events=await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=2");
                var stateBody=new{Motivo="Estado aislado obsoleto",EstadoEsperado=membership?"ausente":"inactivo",HuellaImpactoEsperada=hash};
                var state=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST",route,stateBody,Guid.NewGuid().ToString("D")),409);
                Assert.Equal("RBAC_ESTADO_ESPERADO_DESACTUALIZADO",state.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
                Assert.Contains(membership?"La asignación está activa":"El perfil está activo",state.GetProperty("errors")[0].GetProperty("UserMessage").GetString());
                // Cambio relevante posterior a la revision: mismo estado, huella distinta.
                await EjecutarAsync("UPDATE adm_perfil SET descripcion=@descripcion WHERE id_perfil=2",new{descripcion="Revision posterior "+Guid.NewGuid().ToString("N")});
                var hashBody=new{Motivo="Impacto aislado obsoleto",EstadoEsperado=current,HuellaImpactoEsperada=hash};
                var stale=await JsonAsync(await RbacGestionPerfilesTests.EnviarAsync(c,"POST",route,hashBody,Guid.NewGuid().ToString("D")),409);
                Assert.Equal("RBAC_REVISION_IMPACTO_DESACTUALIZADA",stale.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
                Assert.Equal("comparar_revision",stale.GetProperty("meta").GetProperty("Metadata").GetProperty("Operation").GetString());
                Assert.Contains("información usada para revisar el impacto cambió",stale.GetProperty("errors")[0].GetProperty("UserMessage").GetString());
                Assert.Equal(events,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=2"));
                Assert.Equal(1,await SqlAsync<int>("SELECT activo FROM adm_perfil WHERE id_perfil=2"));
                Assert.Equal(1,await SqlAsync<int>("SELECT activo FROM adm_usuario_perfil WHERE id_perfil=2 AND id_Remit_Dest_Int=142"));
                await EjecutarAsync("UPDATE adm_perfil SET descripcion=@original WHERE id_perfil=2",new{original});
            }
        } finally {await EjecutarAsync("UPDATE adm_perfil SET descripcion=@original WHERE id_perfil=2",new{original});}
    }
}

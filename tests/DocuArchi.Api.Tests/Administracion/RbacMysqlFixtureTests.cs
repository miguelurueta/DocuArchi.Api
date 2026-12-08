using System.Data;
using Dapper;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacFixtureFactAttribute : FactAttribute
{
    public RbacFixtureFactAttribute() { if (Environment.GetEnvironmentVariable("SCRUM504_FIXTURE_PORT") is null && Environment.GetEnvironmentVariable("SCRUM504_FIXTURE_CONNECTION") is null) Skip="Requiere fixture MySQL externo scrum504_fixture; no se provisiona desde pruebas/API."; }
}

[CollectionDefinition("SCRUM504_FIXTURE",DisableParallelization=true)]
public sealed class RbacMysqlCollection { }

[Collection("SCRUM504_FIXTURE")]
public sealed class RbacMysqlFixtureTests
{
    private static readonly RbacAdministracionContexto Contexto=new(141,1,7,"gestion");
    internal static string Conexion => ObtenerConexionFixtureAislado();

    // El perfil privado permite probar el proveedor real sin incrustar credenciales ni tocar docuarchi.
    private static string ObtenerConexionFixtureAislado()
    {
        var privada=Environment.GetEnvironmentVariable("SCRUM504_FIXTURE_CONNECTION");
        var valor=string.IsNullOrWhiteSpace(privada)
            ? $"Server=127.0.0.1;Port={uint.Parse(Environment.GetEnvironmentVariable("SCRUM504_FIXTURE_PORT")!)};Database=scrum504_fixture;User ID=root;SslMode=Disabled;AllowPublicKeyRetrieval=True;"
            : privada;
        var opciones=new MySqlConnectionStringBuilder(valor);
        if (opciones.Server is not ("localhost" or "127.0.0.1") ||
            !System.Text.RegularExpressions.Regex.IsMatch(opciones.Database,@"^scrum504_fixture(?:_[a-f0-9]{12})?$"))
            throw new InvalidOperationException("SCRUM504_ISOLATED_FIXTURE_REQUIRED");
        return opciones.ConnectionString;
    }

    private static RbacUnidadTrabajo Unidad(string? conexion=null)
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["DbEngine"]="mysql", ["ConnectionStrings:MySqlConnection_gestion"]=conexion??Conexion }).Build();
        var factory=new DbConnectionFactoryImpl(config,"gestion");
        return new(factory,new DapperCrudEngine(factory));
    }

    private static RbacConsultaCriterios Consulta(RbacConsultaTipo tipo,int page=1,int pageSize=100,string? perfil=null,uint usuario=0)
        => new() { Tipo=tipo,Page=page,PageSize=pageSize,PerfilCodigo=perfil,UsuarioId=usuario };

    private static async Task EjecutarSqlFixtureAsync(string sql)
    { await using var connection=new MySqlConnection(Conexion); await connection.OpenAsync(); await connection.ExecuteAsync(sql); }

    [RbacFixtureFact] public async Task Pagina_y_total_real_no_dependen_del_numero_de_filas_retornadas()
    {
        var repo=new RbacAdministracionConsultasRepository(Unidad());
        var primera=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Perfiles,1,2));
        var segunda=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Perfiles,2,2));
        var vacia=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Perfiles,3,2));
        Assert.Equal(4,primera.Total); Assert.Equal(4,segunda.Total); Assert.Equal(4,vacia.Total);
        Assert.Equal(2,primera.Filas.Length); Assert.Equal(2,segunda.Filas.Length); Assert.Empty(vacia.Filas);
        Assert.Empty(primera.Filas.Select(f=>f.Id).Intersect(segunda.Filas.Select(f=>f.Id)));
    }

    [RbacFixtureFact] public async Task Relaciones_conservan_estados_y_destinatario_multiple()
    {
        var repo=new RbacAdministracionConsultasRepository(Unidad());
        var perfil=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Perfil,perfil:"OPERADOR")); Assert.Equal("OPERADOR",Assert.Single(perfil.Filas).Codigo);
        var permisos=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.PerfilPermisos,perfil:"OPERADOR"));
        Assert.True(Assert.Single(permisos.Filas).RelacionActiva);
        var miembros=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.PerfilUsuarios,perfil:"OPERADOR")); Assert.Equal(142u,Assert.Single(miembros.Filas).UsuarioId);
        var asignaciones=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.UsuarioPerfiles,usuario:142));
        Assert.Equal(3,asignaciones.Total); Assert.Contains(asignaciones.Filas,f=>!f.Activo && f.RelacionActiva);
        var catalogo=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Permisos)); Assert.Equal(11,catalogo.Total);
    }

    [RbacFixtureFact] public async Task Union_efectiva_conserva_dos_origenes_y_sobrevive_a_revocar_una_via()
    {
        var repo=new RbacAdministracionConsultasRepository(Unidad());
        var antes=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.UsuarioEfectivos,usuario:142));
        Assert.Equal("ADM_MENU_VER",Assert.Single(antes.Filas).Codigo); Assert.Equal(new[]{"OPERADOR","SEGUNDO"},antes.Filas[0].PerfilesOrigen);
        try {
            await EjecutarSqlFixtureAsync("UPDATE adm_usuario_perfil SET activo=0 WHERE id_Remit_Dest_Int=142 AND id_perfil=2");
            var despues=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.UsuarioEfectivos,usuario:142));
            Assert.Equal("SEGUNDO",Assert.Single(Assert.Single(despues.Filas).PerfilesOrigen));
        } finally { await EjecutarSqlFixtureAsync("UPDATE adm_usuario_perfil SET activo=1 WHERE id_Remit_Dest_Int=142 AND id_perfil=2"); }
    }

    [RbacFixtureFact] public async Task Revocar_autoridad_vigente_deniega_antes_de_revelar_recurso()
    {
        try {
            await EjecutarSqlFixtureAsync("UPDATE adm_usuario_perfil SET activo=0 WHERE id_Remit_Dest_Int=141 AND id_perfil=1");
            var ex=await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>new RbacAdministracionConsultasRepository(Unidad())
                .ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Perfil,perfil:"NO_EXISTE")));
            Assert.Equal("RBAC_OPERACION_NO_AUTORIZADA",Assert.IsType<RbacAdministracionException>(ex.Diagnostic.Cause).Codigo);
        } finally { await EjecutarSqlFixtureAsync("UPDATE adm_usuario_perfil SET activo=1 WHERE id_Remit_Dest_Int=141 AND id_perfil=1"); }
    }

    [RbacFixtureFact] public async Task Fuente_inexistente_conserva_causa_del_proveedor()
    {
        var rota=new MySqlConnectionStringBuilder(Conexion) { Database="scrum504_fixture_no_existe" }.ConnectionString;
        var ex=await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>new RbacAdministracionConsultasRepository(Unidad(rota))
            .ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Perfiles)));
        Assert.IsType<MySqlException>(Assert.IsType<RbacAdministracionException>(ex.Diagnostic.Cause).InnerException); Assert.False(ex.Diagnostic.CommitAttempted);
    }

    private static RbacComandoCompartido Comando(Guid clave,string familia="perfil",string operacion="editar",uint? destinatario=null) => new() {
        Clave=clave,Familia=familia,Operacion=operacion,PerfilCodigo="OPERADOR",Motivo="Fixture externo sintetico",EstadoEsperado="activo",DestinatarioId=destinatario,
        Nombre=familia=="perfil" ? "Operador" : null, NombreEsperado=familia=="perfil" ? "Operador" : null };

    private static RbacResultadoComando Resultado() => new() { PerfilId=2,CambioAplicado=false,EstadoAnterior="activo",EstadoActual="activo" };

    [RbacFixtureFact] public async Task Key_global_reproduce_resultado_y_detecta_otra_familia_o_actor()
    {
        var repo=new RbacRegistroComandoRepository(Unidad()); var clave=Guid.NewGuid(); var llamadas=0;
        var primero=await repo.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(clave),"fixture-primero",_=>{ llamadas++; return Task.FromResult(Resultado()); });
        var replay=await repo.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(clave),"fixture-replay",_=>{ llamadas++; return Task.FromResult(Resultado()); });
        Assert.False(primero.Reproducido); Assert.True(replay.Reproducido); Assert.Equal(1,llamadas);
        var ex=await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>repo.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(clave,"usuario_perfil","asignar",142),"fixture-conflicto",_=>Task.FromResult(Resultado())));
        Assert.Equal("RBAC_ESTADO_EN_CONFLICTO",Assert.IsType<RbacAdministracionException>(ex.Diagnostic.Cause).Codigo);
        var auditoria=await new RbacAdministracionConsultasRepository(Unidad()).ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Auditoria));
        Assert.Contains(auditoria.Filas,f=>f.Familia=="perfil" && f.PermisoCodigo is null && f.Origen=="gestion");
    }

    [RbacFixtureFact] public async Task Dos_comandos_concurrentes_con_misma_key_aplican_una_sola_vez()
    {
        var repo=new RbacRegistroComandoRepository(Unidad()); var clave=Guid.NewGuid(); var llamadas=0;
        async Task<RbacResultadoComando> Aplicar(RbacSesionRepositorio _) { Interlocked.Increment(ref llamadas); await Task.Delay(60); return Resultado(); }
        var resultados=await Task.WhenAll(repo.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(clave),"fixture-concurrente-1",Aplicar),repo.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(clave),"fixture-concurrente-2",Aplicar));
        Assert.Equal(1,llamadas); Assert.Single(resultados,r=>r.Reproducido);
    }

    [RbacFixtureFact] public async Task Resultado_interno_invalido_no_se_atribuye_al_body_del_cliente()
    {
        var registro=new RbacRegistroComandoRepository(Unidad());
        var ex=await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>registro.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(Guid.NewGuid()),"fixture-resultado-invalido",
            _=>Task.FromResult(new RbacResultadoComando { PerfilId=0,EstadoAnterior="activo",EstadoActual="activo" })));
        Assert.Equal("RBAC_OPERACION_FALLIDA",Assert.IsType<RbacAdministracionException>(ex.Diagnostic.Cause).Codigo);
        Assert.False(ex.Diagnostic.CommitAttempted);
    }

    [RbacFixtureFact] public async Task Replay_conserva_impacto_y_necesidad_de_login_del_resultado_original()
    {
        var comando=new RbacComandoCompartido { Clave=Guid.NewGuid(),Familia="usuario_perfil",Operacion="asignar",PerfilCodigo="OPERADOR",
            DestinatarioId=142,Motivo="Asignación sintética revisada",EstadoEsperado="inactivo" };
        var registro=new RbacRegistroComandoRepository(Unidad());
        try {
            await EjecutarSqlFixtureAsync("UPDATE adm_usuario_perfil SET activo=0 WHERE id_Remit_Dest_Int=142 AND id_perfil=2");
            var inicial=await registro.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,comando,"fixture-impacto",async sesion=>{
                var previo=await sesion.ConsultarFilasRbacEnTransaccionAsync<RbacValorNumerico>(new QueryOptions { TableName="adm_usuario_perfil",RawSelect="activo AS Valor",
                    Filters=new() { ["id_Remit_Dest_Int"]=142,["id_perfil"]=2 },Limit=1 },true);
                Assert.Equal(0,Assert.Single(previo).Valor);
                await sesion.ActualizarCamposRecursoRbacEnTransaccionAsync(new QueryOptions { TableName="adm_usuario_perfil",Filters=new() { ["id_Remit_Dest_Int"]=142,["id_perfil"]=2 },UpdateValues=new() { ["activo"]=1 } });
                return new RbacResultadoComando { PerfilId=2,CambioAplicado=true,EstadoAnterior="inactivo",EstadoActual="activo",UsuariosAfectados=1,RequiereNuevoLogin=true };
            });
            var repetido=await registro.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,comando,"fixture-impacto-replay",_=>throw new InvalidOperationException("No debe repetirse la mutación."));
            Assert.False(inicial.Reproducido); Assert.True(repetido.Reproducido);
            Assert.Equal(1,repetido.Resultado.UsuariosAfectados); Assert.True(repetido.Resultado.RequiereNuevoLogin);
        } finally { await EjecutarSqlFixtureAsync("UPDATE adm_usuario_perfil SET activo=1 WHERE id_Remit_Dest_Int=142 AND id_perfil=2"); }
    }

    [RbacFixtureFact] public async Task Auditoria_combina_historia_y_tres_familias_sin_permiso_ficticio()
    {
        var registro=new RbacRegistroComandoRepository(Unidad());
        await registro.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(Guid.NewGuid()),"fixture-familia-perfil",_=>Task.FromResult(Resultado()));
        await registro.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(Guid.NewGuid(),"usuario_perfil","asignar",142),"fixture-familia-usuario",_=>Task.FromResult(Resultado()));
        await registro.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,new() { Clave=Guid.NewGuid(),Familia="perfil_permiso",Operacion="asignar",PerfilCodigo="OPERADOR",
            PermisoCodigo="ADM_MENU_VER",Motivo="Fixture sintetico",EstadoEsperado="activo" },"fixture-familia-permiso",_=>Task.FromResult(Resultado()));
        await using var conn=new MySqlConnection(Conexion); await conn.OpenAsync();
        await conn.ExecuteAsync("INSERT INTO adm_rbac_evento(clave_idempotencia,huella_solicitud,id_perfil,id_permiso,perfil_codigo,permiso_codigo,id_actor,operacion,estado_anterior,estado_actual,cambio_aplicado,motivo,usuarios_afectados,request_id,fecha_utc) VALUES(@key,@hash,2,10,'OPERADOR','ADM_MENU_VER',141,'asignar','activo','activo',0,'Fixture historico',1,'fixture-historico',UTC_TIMESTAMP())",
            new { key=Guid.NewGuid().ToString("D"),hash=new string('a',64) });
        var pagina=await new RbacAdministracionConsultasRepository(Unidad()).ConsultarProyeccionAdministrativaRbacAsync(Contexto,Consulta(RbacConsultaTipo.Auditoria));
        Assert.Contains(pagina.Filas,f=>f.Origen=="historico");
        foreach(var familia in new[]{"perfil","usuario_perfil","perfil_permiso"}) Assert.Contains(pagina.Filas,f=>f.Origen=="gestion" && f.Familia==familia);
        Assert.Contains(pagina.Filas,f=>f.Familia=="usuario_perfil" && f.DestinatarioId==142 && f.PermisoCodigo is null);
    }

    [RbacFixtureFact] public async Task Ocho_rutas_http_usando_servicio_y_repositorio_mysql_reales()
    {
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true);
        using var cliente=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_CONSULTAR","ADM_RBAC_AUDITORIA_CONSULTAR");
        foreach (var ruta in new[] { "/perfiles","/perfiles/OPERADOR","/permisos","/perfiles/OPERADOR/permisos",
            "/perfiles/OPERADOR/usuarios","/usuarios/142/perfiles","/usuarios/142/permisos-efectivos","/auditoria" }) {
            var respuesta=await cliente.GetAsync("/api/administracion/seguridad/rbac"+ruta);
            Assert.True((int)respuesta.StatusCode==200,await respuesta.Content.ReadAsStringAsync());
        }
        try {
            await EjecutarSqlFixtureAsync("UPDATE adm_usuario_perfil SET activo=0 WHERE id_Remit_Dest_Int=141 AND id_perfil=1");
            Assert.Equal(403,(int)(await cliente.GetAsync("/api/administracion/seguridad/rbac/perfiles")).StatusCode);
        } finally { await EjecutarSqlFixtureAsync("UPDATE adm_usuario_perfil SET activo=1 WHERE id_Remit_Dest_Int=141 AND id_perfil=1"); }
    }

    [RbacFixtureFact] public async Task Fallo_de_evento_revierte_mutacion_y_no_fabrica_exito()
    {
        var repo=new RbacRegistroComandoRepository(Unidad()); var clave=Guid.NewGuid();
        await Assert.ThrowsAsync<DatabaseOperationDiagnosticException>(()=>repo.AplicarOReproducirComandoRbacAuditadoAsync(Contexto,Comando(clave),"fixture-rollback",async sesion=>{
            // Un repositorio colaborador cambia el estado usando la MISMA sesión; el evento resultará inválido por FK.
            await sesion.ActualizarCamposRecursoRbacEnTransaccionAsync(new QueryOptions { TableName="adm_perfil",
                Filters=new() { ["id_perfil"]=2 },UpdateValues=new() { ["nombre"]="No conservar" } });
            return new RbacResultadoComando { PerfilId=4294967295,CambioAplicado=true,EstadoAnterior="activo",EstadoActual="activo" };
        }));
        await using var conn=new MySqlConnection(Conexion); await conn.OpenAsync();
        Assert.Equal(1,await conn.ExecuteScalarAsync<int>("SELECT activo FROM adm_perfil WHERE id_perfil=2"));
        Assert.Equal("Operador",await conn.ExecuteScalarAsync<string>("SELECT nombre FROM adm_perfil WHERE id_perfil=2"));
        Assert.Equal(0,await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key",new { key=clave.ToString("D") }));
    }
}

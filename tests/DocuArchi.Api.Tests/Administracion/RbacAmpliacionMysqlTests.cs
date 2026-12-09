using Dapper;
using Microsoft.Extensions.Configuration;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using MySql.Data.MySqlClient;
using System.Text.Json;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

[Collection("SCRUM504_FIXTURE")]
public sealed class RbacAmpliacionMysqlTests
{
    private const string Base="/api/administracion/seguridad/rbac";
    private static readonly RbacAdministracionContexto Contexto=new(141,1,7,"gestion");
    private static RbacAdministracionConsultasRepository Repositorio()
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["DbEngine"]="mysql",["ConnectionStrings:MySqlConnection_gestion"]=RbacMysqlFixtureTests.Conexion }).Build();
        var fabrica=new DbConnectionFactoryImpl(config,"gestion");
        return new(new RbacUnidadTrabajo(fabrica,new DapperCrudEngine(fabrica)));
    }
    private static async Task PrepararAsync()
    {
        await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();
        foreach(var sql in new[]{
            "INSERT INTO adm_perfil(id_perfil,codigo,nombre,activo,creado_en) VALUES(910,'FIXTURE_AMPLIACION','Ampliacion',0,UTC_TIMESTAMP())",
            "INSERT INTO adm_permiso(id_permiso,codigo,nombre,modulo,activo,creado_en) VALUES(910,'ADM_FIXTURE_A','A','FIXTURE_AMPLIACION',1,UTC_TIMESTAMP()),(911,'ADM_FIXTURE_B','B','FIXTURE_AMPLIACION',1,UTC_TIMESTAMP()),(912,'ADM_FIXTURE_C','C','FIXTURE_AMPLIACION',1,UTC_TIMESTAMP()),(913,'ADM_FIXTURE_D','D','FIXTURE_AMPLIACION',0,UTC_TIMESTAMP())",
            "INSERT INTO adm_perfil_permiso(id_perfil,id_permiso,activo,asignado_en,asignado_por) VALUES(910,910,1,UTC_TIMESTAMP(),141),(910,911,0,UTC_TIMESTAMP(),141),(910,913,1,UTC_TIMESTAMP(),141)",
            "INSERT INTO adm_usuario_perfil(id_Remit_Dest_Int,id_perfil,activo,asignado_en) VALUES(142,910,1,UTC_TIMESTAMP()),(143,910,1,UTC_TIMESTAMP())",
            "INSERT INTO remit_dest_interno VALUES(144,'fixture_sin_perfil',1)"
        })await c.ExecuteAsync(sql);
    }
    private static async Task LimpiarAsync()
    {
        await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();
        foreach(var sql in new[]{"DELETE FROM adm_rbac_gestion_evento WHERE id_perfil=910","DELETE FROM adm_usuario_perfil WHERE id_perfil=910",
            "DELETE FROM adm_perfil_permiso WHERE id_perfil=910","DELETE FROM adm_perfil WHERE id_perfil=910",
            "DELETE FROM adm_permiso WHERE id_permiso BETWEEN 910 AND 913","DELETE FROM remit_dest_interno WHERE id_Remit_Dest_Int=144"})await c.ExecuteAsync(sql);
    }

    [RbacFixtureFact]
    public async Task Catalogo_contextual_distingue_ausente_revocado_activo_y_pagina_sin_asignar()
    {
        try {
            await PrepararAsync();var repo=Repositorio();
            var pagina=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,new(){Tipo=RbacConsultaTipo.PerfilCatalogoPermisos,
                PerfilCodigo="FIXTURE_AMPLIACION",Modulo="FIXTURE_AMPLIACION",Page=1,PageSize=10});
            Assert.Equal(4,pagina.Total);Assert.Equal(new[]{"activo","inactivo","ausente","activo"},pagina.Filas.Select(f=>f.EstadoAsignacion));
            Assert.Null(pagina.Filas[2].RelacionContextualActiva);Assert.Null(pagina.Filas[2].AsignacionContextualEn);
            foreach(var page in new[]{1,2}){
                var sin=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,new(){Tipo=RbacConsultaTipo.PerfilCatalogoPermisos,
                    PerfilCodigo="FIXTURE_AMPLIACION",Modulo="FIXTURE_AMPLIACION",EstadoAsignacion="sin_asignar",Activo=true,Page=page,PageSize=1});
                Assert.Equal(2,sin.Total);Assert.Equal(page==1?"ADM_FIXTURE_B":"ADM_FIXTURE_C",Assert.Single(sin.Filas).Codigo);
            }
            var anterior=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,new(){Tipo=RbacConsultaTipo.PerfilPermisos,
                PerfilCodigo="FIXTURE_AMPLIACION",RelacionActiva=false,Page=1,PageSize=10});
            Assert.Equal("ADM_FIXTURE_B",Assert.Single(anterior.Filas).Codigo);
        } finally {await LimpiarAsync();}
    }

    [RbacFixtureFact]
    public async Task Conteos_no_confunden_perfil_inactivo_persona_inactiva_y_membresias()
    {
        try {
            await PrepararAsync();var repo=Repositorio();
            var perfil=Assert.Single((await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,new(){Tipo=RbacConsultaTipo.Perfil,
                PerfilCodigo="FIXTURE_AMPLIACION",Page=1,PageSize=1})).Filas);
            Assert.False(perfil.Activo);Assert.Equal(3,perfil.PermisosVinculados);Assert.Equal(1,perfil.PermisosActivos);
            Assert.Equal(2,perfil.UsuariosVinculados);Assert.Equal(1,perfil.UsuariosActivos);
            var miembros=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,new(){Tipo=RbacConsultaTipo.PerfilUsuarios,
                PerfilCodigo="FIXTURE_AMPLIACION",Page=1,PageSize=1});
            Assert.Equal(2,miembros.Total);Assert.Equal(2,Assert.Single(miembros.Filas).OtrosPerfilesActivos);
            var delUsuario=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,new(){Tipo=RbacConsultaTipo.UsuarioPerfiles,
                UsuarioId=142,Page=1,PageSize=10});
            Assert.Equal(1,Assert.Single(delUsuario.Filas,f=>f.Codigo=="FIXTURE_AMPLIACION").PermisosActivos);
        } finally {await LimpiarAsync();}
    }

    [RbacFixtureFact]
    public async Task Selector_incluye_persona_sin_perfil_y_efectivos_conserva_todos_los_origenes()
    {
        try {
            await PrepararAsync();var repo=Repositorio();
            var usuarios=await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,new(){Tipo=RbacConsultaTipo.Usuarios,
                Buscar="fixture_sin_perfil",Activo=true,Page=1,PageSize=1});
            Assert.Equal(1,usuarios.Total);Assert.Equal(144U,Assert.Single(usuarios.Filas).UsuarioId);
            var efectivo=Assert.Single((await repo.ConsultarProyeccionAdministrativaRbacAsync(Contexto,new(){Tipo=RbacConsultaTipo.UsuarioEfectivos,
                UsuarioId=142,Page=1,PageSize=1})).Filas);
            Assert.Equal(new[]{"OPERADOR","SEGUNDO"},efectivo.PerfilesOrigen);
            Assert.Equal(new[]{"Operador","Segundo"},efectivo.PerfilesOrigenDetalle.Select(p=>p.Nombre));
            Assert.Equal("Ver menu",efectivo.Nombre);
        } finally {await LimpiarAsync();}
    }

    [RbacFixtureFact]
    public async Task E2e_http_production_ampliado_con_repo_mysql_real_y_revocacion()
    {
        try {
            await PrepararAsync();
            await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();
            await c.ExecuteAsync("INSERT INTO adm_rbac_gestion_evento(id_evento,clave_idempotencia,huella_solicitud,familia,operacion,id_perfil,perfil_codigo,id_actor,estado_anterior,estado_actual,cambio_aplicado,motivo,request_id,fecha_utc,estado_http,resultado_json) VALUES(9007199254740993,@key,@hash,'perfil','editar',910,'FIXTURE_AMPLIACION',141,'activo','activo',0,'privado-no-publicar','fixture-exacto',UTC_TIMESTAMP(),200,'{}')",new{key=Guid.NewGuid().ToString("D"),hash=new string('c',64)});
            await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true);
            using var cliente=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_CONSULTAR","ADM_RBAC_AUDITORIA_CONSULTAR");
            foreach(var ruta in new[]{"/usuarios?Buscar=fixture_sin_perfil","/perfiles/FIXTURE_AMPLIACION/catalogo-permisos?EstadoAsignacion=sin_asignar&Modulo=FIXTURE_AMPLIACION&PageSize=1"}){
                var r=await cliente.GetAsync(Base+ruta);Assert.Equal(200,(int)r.StatusCode);
                using var j=JsonDocument.Parse(await r.Content.ReadAsStringAsync());Assert.True(j.RootElement.GetProperty("success").GetBoolean());
                var fila=j.RootElement.GetProperty("data")[0];
                if(ruta.StartsWith("/usuarios")){Assert.Equal(144U,fila.GetProperty("UsuarioId").GetUInt32());Assert.False(fila.TryGetProperty("Nombre",out _));}
                else{Assert.Equal(2,j.RootElement.GetProperty("meta").GetProperty("Total").GetInt32());Assert.Equal("inactivo",fila.GetProperty("EstadoAsignacion").GetString());}
            }
            var auditoria=await cliente.GetAsync(Base+"/auditoria?PerfilCodigo=FIXTURE_AMPLIACION");
            var texto=await auditoria.Content.ReadAsStringAsync();Assert.DoesNotContain("privado-no-publicar",texto);
            using(var j=JsonDocument.Parse(texto)){var fila=j.RootElement.GetProperty("data")[0];Assert.Equal("9007199254740993",fila.GetProperty("IdExacto").GetString());Assert.Equal("gestion:9007199254740993",fila.GetProperty("ClaveEvento").GetString());}
            using var soloAuditor=RbacHttpProductionTests.Cliente(host,"ADM_RBAC_AUDITORIA_CONSULTAR");
            Assert.Equal(200,(int)(await soloAuditor.GetAsync(Base+"/auditoria")).StatusCode);
            Assert.Equal(403,(int)(await soloAuditor.GetAsync(Base+"/usuarios")).StatusCode);
            Assert.Equal(404,(int)(await cliente.GetAsync(Base+"/perfiles/NO_EXISTE/catalogo-permisos")).StatusCode);
            await c.ExecuteAsync("UPDATE adm_usuario_perfil SET activo=0 WHERE id_Remit_Dest_Int=141 AND id_perfil=1");
            Assert.Equal(403,(int)(await cliente.GetAsync(Base+"/perfiles/NO_EXISTE/catalogo-permisos")).StatusCode);
        } finally {
            await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();
            await c.ExecuteAsync("UPDATE adm_usuario_perfil SET activo=1 WHERE id_Remit_Dest_Int=141 AND id_perfil=1");
            await LimpiarAsync();
        }
    }
}

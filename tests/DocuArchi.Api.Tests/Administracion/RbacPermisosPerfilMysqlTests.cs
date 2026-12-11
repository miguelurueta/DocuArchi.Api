using System.Net;
using Dapper;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySql.Data.MySqlClient;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacPermisosPerfilFixtureTheoryAttribute : TheoryAttribute
{
    public RbacPermisosPerfilFixtureTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("SCRUM504_FIXTURE_PORT") is null
            && Environment.GetEnvironmentVariable("SCRUM504_FIXTURE_CONNECTION") is null)
            Skip = "Requiere fixture MySQL externo; las pruebas no provisionan tablas.";
    }
}

[Collection("SCRUM504_FIXTURE")]
public sealed class RbacPermisosPerfilMysqlTests
{
    private static async Task<T> SqlAsync<T>(string sql, object? args = null, string? connection = null)
    {
        await using var c = new MySqlConnection(connection ?? RbacMysqlFixtureTests.Conexion);
        await c.OpenAsync();
        return (await c.ExecuteScalarAsync<T>(sql, args))!;
    }
    private static async Task EjecutarAsync(string sql, object? args = null, string? connection = null)
    {
        await using var c = new MySqlConnection(connection ?? RbacMysqlFixtureTests.Conexion);
        await c.OpenAsync(); await c.ExecuteAsync(sql, args);
    }
    private sealed class Recursos(string perfil, string permiso, uint perfilId, uint permisoId, string? connection) : IAsyncDisposable
    {
        public string Perfil => perfil;
        public string Permiso => permiso;
        public uint PerfilId => perfilId;
        public uint PermisoId => permisoId;
        public async ValueTask DisposeAsync()
        {
            foreach (var tabla in new[] { "adm_rbac_gestion_evento", "adm_usuario_perfil", "adm_perfil_permiso", "adm_perfil" })
                await EjecutarAsync("DELETE FROM " + tabla + " WHERE id_perfil=@perfilId", new { perfilId }, connection);
            await EjecutarAsync("DELETE FROM adm_permiso WHERE id_permiso=@permisoId", new { permisoId }, connection);
        }
    }
    private static async Task<Recursos> PrepararAsync(string? perfil = null, string? permiso = null, string? connection = null, bool otrosIds = false)
    {
        perfil ??= "S506_" + Guid.NewGuid().ToString("N")[..14].ToUpperInvariant();
        permiso ??= "ADM_" + perfil;
        await EjecutarAsync("INSERT INTO adm_perfil(codigo,nombre,activo,creado_en) VALUES(@perfil,'Perfil sintetico SCRUM506',1,UTC_TIMESTAMP())", new { perfil }, connection);
        await EjecutarAsync("INSERT INTO adm_permiso(codigo,nombre,modulo,activo,creado_en) VALUES(@permiso,'Permiso sintetico','ADMINISTRADOR',1,UTC_TIMESTAMP())", new { permiso }, connection);
        var perfilId = await SqlAsync<uint>("SELECT id_perfil FROM adm_perfil WHERE codigo=@perfil", new { perfil }, connection);
        var permisoId = await SqlAsync<uint>("SELECT id_permiso FROM adm_permiso WHERE codigo=@permiso", new { permiso }, connection);
        if (otrosIds)
        {
            await EjecutarAsync("UPDATE adm_perfil SET id_perfil=id_perfil+10000 WHERE id_perfil=@perfilId", new { perfilId }, connection);
            await EjecutarAsync("UPDATE adm_permiso SET id_permiso=id_permiso+10000 WHERE id_permiso=@permisoId", new { permisoId }, connection);
            perfilId += 10000; permisoId += 10000;
        }
        await EjecutarAsync("INSERT INTO adm_usuario_perfil(id_Remit_Dest_Int,id_perfil,activo,asignado_en,asignado_por) VALUES(142,@perfilId,1,UTC_TIMESTAMP(),141)", new { perfilId }, connection);
        return new(perfil, permiso, perfilId, permisoId, connection);
    }
    private static Task<HttpResponseMessage> EnviarAsync(HttpClient c, Recursos r, string op, string esperado, string? key = null, string motivo = "Prueba integral")
        => RbacPermisosPerfilTests.EnviarAsync(c, op, esperado, key, r.Perfil, r.Permiso, motivo);

    [RbacFixtureFact]
    public async Task Seis_transiciones_replay_autoria_y_estados_reales_son_atomicos()
    {
        await using var r = await PrepararAsync();
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true);
        using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR", "ADM_RBAC_REVOCAR");
        var key = Guid.NewGuid().ToString("D");
        var crear = await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "ausente", key, "  Motivo normalizado  "));
        Assert.True(crear.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());
        Assert.Equal(1, crear.GetProperty("data").GetProperty("UsuariosAfectados").GetInt32());
        Assert.Equal(141, await SqlAsync<int>("SELECT asignado_por FROM adm_perfil_permiso WHERE id_perfil=@PerfilId AND id_permiso=@PermisoId", r));
        var fecha = await SqlAsync<DateTime>("SELECT asignado_en FROM adm_perfil_permiso WHERE id_perfil=@PerfilId AND id_permiso=@PermisoId", r);
        var replay = await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "ausente", key, "Motivo normalizado"));
        Assert.Equal(crear.GetProperty("data").GetRawText(), replay.GetProperty("data").GetRawText());
        Assert.NotEqual(crear.GetProperty("meta").GetProperty("RequestId").GetString(), replay.GetProperty("meta").GetProperty("RequestId").GetString());
        var noop = await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "activo"));
        Assert.False(noop.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());
        Assert.Equal(fecha, await SqlAsync<DateTime>("SELECT asignado_en FROM adm_perfil_permiso WHERE id_perfil=@PerfilId AND id_permiso=@PermisoId", r));
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(c, r, "asignar", "ausente")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(c, r, "asignar", "ausente", key, "Otro motivo")).StatusCode);
        await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "revocar", "activo"));
        Assert.Equal(0, await SqlAsync<int>("SELECT activo FROM adm_perfil_permiso WHERE id_perfil=@PerfilId AND id_permiso=@PermisoId", r));
        Assert.Equal(141, await SqlAsync<int>("SELECT asignado_por FROM adm_perfil_permiso WHERE id_perfil=@PerfilId AND id_permiso=@PermisoId", r));
        Assert.Equal(fecha, await SqlAsync<DateTime>("SELECT asignado_en FROM adm_perfil_permiso WHERE id_perfil=@PerfilId AND id_permiso=@PermisoId", r));
        var revocarNoop = await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "revocar", "inactivo"));
        Assert.False(revocarNoop.GetProperty("data").GetProperty("CambioAplicado").GetBoolean());
        await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "inactivo"));
        Assert.Equal(5, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@PerfilId AND familia='perfil_permiso'", r));
        Assert.Equal(1, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key", new { key }));
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_evento WHERE id_perfil=@PerfilId", r));
        await using var ausente = await PrepararAsync();
        var sinRelacion = await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, ausente, "revocar", "ausente"));
        Assert.Equal("ausente", sinRelacion.GetProperty("data").GetProperty("EstadoActual").GetString());
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil_permiso WHERE id_perfil=@PerfilId", ausente));
        Assert.Equal(1, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@PerfilId AND cambio_aplicado=0", ausente));
    }

    [RbacFixtureFact]
    public async Task Jwt_con_claim_viejo_no_autoriza_mutacion_ni_replay_tras_revocacion_viva()
    {
        await using var r = await PrepararAsync();
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true);
        using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        var key = Guid.NewGuid().ToString("D");
        await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "ausente", key));
        try
        {
            await EjecutarAsync("UPDATE adm_perfil_permiso SET activo=0 WHERE id_perfil=1 AND id_permiso=8");
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(c, r, "asignar", "ausente", key)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(c, r, "asignar", "activo")).StatusCode);
            Assert.Equal(1, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@PerfilId", r));
        }
        finally { await EjecutarAsync("UPDATE adm_perfil_permiso SET activo=1 WHERE id_perfil=1 AND id_permiso=8"); }
    }

    [RbacPermisosPerfilFixtureTheory]
    [InlineData("perfil_inactivo", 409), InlineData("permiso_inactivo", 409), InlineData("propio", 403)]
    [InlineData("perfil_ausente", 404), InlineData("permiso_ausente", 404)]
    [InlineData("perfil_reservado", 403), InlineData("permiso_reservado", 403)]
    public async Task Destinos_no_delegables_no_generan_cambio_ni_evento(string caso, int esperado)
    {
        await using var r = await PrepararAsync();
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true);
        using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        if (caso == "perfil_inactivo") await EjecutarAsync("UPDATE adm_perfil SET activo=0 WHERE id_perfil=@PerfilId", r);
        if (caso == "permiso_inactivo") await EjecutarAsync("UPDATE adm_permiso SET activo=0 WHERE id_permiso=@PermisoId", r);
        if (caso == "propio") await EjecutarAsync("INSERT INTO adm_usuario_perfil(id_Remit_Dest_Int,id_perfil,activo,asignado_en,asignado_por) VALUES(141,@PerfilId,1,UTC_TIMESTAMP(),141)", r);
        var perfil = caso == "perfil_ausente" ? "NO_EXISTE_506" : caso == "perfil_reservado" ? "ADMIN_SEGURIDAD_RBAC" : r.Perfil;
        var permiso = caso == "permiso_ausente" ? "ADM_NO_EXISTE_506" : caso == "permiso_reservado" ? "ADM_RBAC_ASIGNAR" : r.Permiso;
        await RbacPermisosPerfilTests.LeerAsync(await RbacPermisosPerfilTests.EnviarAsync(c, "asignar", "ausente", perfil: perfil, permiso: permiso), esperado);
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil_permiso WHERE id_perfil=@PerfilId", r));
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@PerfilId", r));
    }

    [RbacFixtureFact]
    public async Task Dos_requests_misma_key_y_dos_keys_misma_relacion_se_serializan()
    {
        await using var r = await PrepararAsync();
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true);
        using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR", "ADM_RBAC_REVOCAR");
        var key = Guid.NewGuid().ToString("D");
        var concurrentes = await Task.WhenAll(EnviarAsync(c, r, "asignar", "ausente", key), EnviarAsync(c, r, "asignar", "ausente", key));
        Assert.All(concurrentes, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var primero = await RbacPermisosPerfilTests.LeerAsync(concurrentes[0]);
        var segundo = await RbacPermisosPerfilTests.LeerAsync(concurrentes[1]);
        Assert.Equal(primero.GetProperty("data").GetRawText(), segundo.GetProperty("data").GetRawText());
        Assert.Equal(1, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@PerfilId", r));
        await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "revocar", "activo"));
        concurrentes = await Task.WhenAll(EnviarAsync(c, r, "asignar", "inactivo"), EnviarAsync(c, r, "asignar", "inactivo"));
        Assert.Single(concurrentes, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(concurrentes, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(1, await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil_permiso WHERE id_perfil=@PerfilId AND id_permiso=@PermisoId", r));
        Assert.Equal(3, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@PerfilId", r));
    }

    private sealed class RegistroConFalloAuditoria(IRbacRegistroComandoRepository interno) : IRbacRegistroComandoRepository
    {
        public Task<RbacComandoConfirmado> AplicarOReproducirComandoRbacAuditadoAsync(RbacAdministracionContexto contexto,
            RbacComandoCompartido comando, string requestId, Func<RbacSesionRepositorio, Task<RbacResultadoComando>> aplicar,
            CancellationToken cancellationToken = default)
            => interno.AplicarOReproducirComandoRbacAuditadoAsync(contexto, comando, requestId, async sesion =>
            {
                var resultado = await aplicar(sesion);
                await sesion.RegistrarEventoAuditoriaComandoRbacAsync(new()
                {
                    ["clave_idempotencia"] = comando.Clave.ToString("D"), ["huella_solicitud"] = new string('a', 64),
                    ["familia"] = comando.Familia, ["operacion"] = comando.Operacion, ["id_perfil"] = resultado.PerfilId,
                    ["perfil_codigo"] = comando.PerfilCodigo, ["permiso_codigo"] = comando.PermisoCodigo,
                    ["id_actor"] = uint.MaxValue, ["estado_anterior"] = resultado.EstadoAnterior,
                    ["estado_actual"] = resultado.EstadoActual, ["cambio_aplicado"] = true, ["motivo"] = "Fallo sintetico",
                    ["request_id"] = requestId, ["fecha_utc"] = DateTime.UtcNow, ["resultado_json"] = "{}", ["estado_http"] = 200
                });
                return resultado;
            }, cancellationToken);
    }

    [RbacFixtureFact]
    public async Task Fallo_FK_real_en_auditoria_revierte_concesion_y_conserva_la_causa_503()
    {
        await using var r = await PrepararAsync();
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true, configurarGestion:
            s => s.Replace(ServiceDescriptor.Scoped<IRbacRegistroComandoRepository>(p =>
                new RegistroConFalloAuditoria(new RbacRegistroComandoRepository(p.GetRequiredService<IRbacUnidadTrabajo>())))));
        using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        var json = await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "ausente"), 503);
        Assert.Equal("auditoria", json.GetProperty("meta").GetProperty("Metadata").GetProperty("Stage").GetString());
        Assert.Equal("MYSQL_1452", json.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil_permiso WHERE id_perfil=@PerfilId", r));
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@PerfilId", r));
    }

    [RbacFixtureFact]
    public async Task Vias_alternativas_y_conteo_de_miembros_no_se_confunden_con_invalidacion_de_JWT()
    {
        await using var r = await PrepararAsync();
        await using var otra = await PrepararAsync(permiso: "ADM_ALTERNATIVA_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant());
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true);
        using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR", "ADM_RBAC_REVOCAR", "ADM_RBAC_CONSULTAR");
        await EjecutarAsync("INSERT INTO adm_perfil_permiso(id_perfil,id_permiso,activo,asignado_en,asignado_por) VALUES(@otro,@PermisoId,1,UTC_TIMESTAMP(),141)",
            new { otro = otra.PerfilId, r.PermisoId });
        await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "ausente"));
        var revocado = await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "revocar", "activo"));
        Assert.True(revocado.GetProperty("data").GetProperty("RequiereNuevoLogin").GetBoolean());
        Assert.Equal(1, revocado.GetProperty("data").GetProperty("UsuariosAfectados").GetInt32());
        var efectivos = await RbacPermisosPerfilTests.LeerAsync(await c.GetAsync(RbacGestionPerfilesTests.Base + "/usuarios/142/permisos-efectivos"));
        Assert.Contains(efectivos.GetProperty("data").EnumerateArray(), p => p.GetProperty("Codigo").GetString() == r.Permiso);
    }

    [RbacFixtureFact]
    public async Task Dos_bases_resuelven_codigos_con_IDs_distintos_y_la_misma_key_no_se_cruza()
    {
        var segunda = Environment.GetEnvironmentVariable("SCRUM506_FIXTURE_SECOND_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(segunda), "Se requiere segundo fixture externo para SCRUM-506.");
        var principal = new MySqlConnectionStringBuilder(RbacMysqlFixtureTests.Conexion);
        var alternativa = new MySqlConnectionStringBuilder(segunda);
        Assert.Contains(alternativa.Server, new[] { "localhost", "127.0.0.1" });
        Assert.Equal(principal.Port, alternativa.Port);
        Assert.Matches(@"^scrum504_fixture_[a-f0-9]{12}$", alternativa.Database);
        Assert.NotEqual(principal.Database, alternativa.Database);
        await using var r = await PrepararAsync();
        await using var otro = await PrepararAsync(r.Perfil, r.Permiso, segunda, true);
        Assert.NotEqual(r.PerfilId, otro.PerfilId); Assert.NotEqual(r.PermisoId, otro.PermisoId);
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["DbEngine"] = "mysql", ["ConnectionStrings:MySqlConnection_gestion"] = segunda }).Build();
        await using var segundoHost = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true, configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton<IDbConnectionFactory>(new DbConnectionFactoryImpl(config, "gestion"))));
        using var a = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        using var b = RbacHttpProductionTests.Cliente(segundoHost, "ADM_RBAC_ASIGNAR");
        var key = Guid.NewGuid().ToString("D");
        await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(a, r, "asignar", "ausente", key));
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil_permiso WHERE id_perfil=@PerfilId", otro, segunda));
        await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(b, otro, "asignar", "ausente", key));
        Assert.Equal(r.PerfilId, await SqlAsync<uint>("SELECT id_perfil FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key", new { key }));
        Assert.Equal(otro.PerfilId, await SqlAsync<uint>("SELECT id_perfil FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key", new { key }, segunda));
    }

    [RbacFixtureFact]
    public async Task Misma_key_con_otro_actor_autorizado_conflicta_sin_revelar_resultado_ajeno()
    {
        await using var r = await PrepararAsync();
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true);
        using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        var key = Guid.NewGuid().ToString("D");
        await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "ausente", key));
        try
        {
            await EjecutarAsync("INSERT INTO adm_usuario_perfil(id_Remit_Dest_Int,id_perfil,activo,asignado_en,asignado_por) VALUES(142,1,1,UTC_TIMESTAMP(),141)");
            var otro = RbacSeguridadTests.Principal(usuario: "142", uid: "142");
            ((System.Security.Claims.ClaimsIdentity)otro.Identity!).AddClaim(new("perm", "ADM_RBAC_ASIGNAR"));
            using var scope = host.Services.CreateScope();
            var servicio = scope.ServiceProvider.GetRequiredService<IRbacPermisosPerfilService>();
            var respuesta = await servicio.AsignarPermisoAPerfilRbacAsync(otro, r.Perfil, r.Permiso,
                new() { Motivo = "Prueba integral", EstadoEsperado = "ausente" }, key, "actor-distinto-506");
            Assert.Equal(409, respuesta.EstadoHttp);
            Assert.Null(respuesta.Respuesta.data);
            Assert.Equal(1, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key", new { key }));
            Assert.Equal(141, await SqlAsync<int>("SELECT id_actor FROM adm_rbac_gestion_evento WHERE clave_idempotencia=@key", new { key }));
        }
        finally { await EjecutarAsync("DELETE FROM adm_usuario_perfil WHERE id_Remit_Dest_Int=142 AND id_perfil=1"); }
    }

    private sealed class RegistroCanceladoTrasDml(IRbacRegistroComandoRepository interno, CancellationTokenSource cancelar) : IRbacRegistroComandoRepository
    {
        public Task<RbacComandoConfirmado> AplicarOReproducirComandoRbacAuditadoAsync(RbacAdministracionContexto contexto,
            RbacComandoCompartido comando, string requestId, Func<RbacSesionRepositorio, Task<RbacResultadoComando>> aplicar,
            CancellationToken cancellationToken = default)
            => interno.AplicarOReproducirComandoRbacAuditadoAsync(contexto, comando, requestId, async sesion =>
            {
                var resultado = await aplicar(sesion);
                cancelar.Cancel();
                return resultado;
            }, cancelar.Token);
    }

    [RbacFixtureFact]
    public async Task Cancelacion_de_la_unidad_tras_DML_antes_del_commit_revierte_relacion_y_evento()
    {
        await using var r = await PrepararAsync();
        using var cancelar = new CancellationTokenSource();
        await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true, configurarGestion:
            s => s.Replace(ServiceDescriptor.Scoped<IRbacRegistroComandoRepository>(p =>
                new RegistroCanceladoTrasDml(new RbacRegistroComandoRepository(p.GetRequiredService<IRbacUnidadTrabajo>()), cancelar))));
        using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        var respuesta = await EnviarAsync(c, r, "asignar", "ausente");
        Assert.True((int)respuesta.StatusCode >= 400);
        Assert.True(cancelar.IsCancellationRequested);
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_perfil_permiso WHERE id_perfil=@PerfilId", r));
        Assert.Equal(0, await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@PerfilId", r));
    }

    [RbacFixtureFact]
    public async Task Conteo_no_usa_el_limite_de_pagina_y_cuenta_membresias_activas()
    {
        await using var r = await PrepararAsync();
        var ids = Enumerable.Range(15000, 125).ToArray();
        try
        {
            foreach (var id in ids)
            {
                await EjecutarAsync("INSERT INTO remit_dest_interno(id_Remit_Dest_Int,Login_Usuario,Estado_Usuario) VALUES(@id,@login,1)", new { id, login = "fixture506_" + id });
                await EjecutarAsync("INSERT INTO adm_usuario_perfil(id_Remit_Dest_Int,id_perfil,activo,asignado_en,asignado_por) VALUES(@id,@PerfilId,1,UTC_TIMESTAMP(),141)", new { id, r.PerfilId });
            }
            await using var host = await RbacHttpProductionTests.IniciarAsync(usarFixtureReal: true);
            using var c = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
            var respuesta = await RbacPermisosPerfilTests.LeerAsync(await EnviarAsync(c, r, "asignar", "ausente"));
            Assert.Equal(126, respuesta.GetProperty("data").GetProperty("UsuariosAfectados").GetInt32());
        }
        finally
        {
            await EjecutarAsync("DELETE FROM adm_usuario_perfil WHERE id_perfil=@PerfilId AND id_Remit_Dest_Int>=15000", r);
            await EjecutarAsync("DELETE FROM remit_dest_interno WHERE id_Remit_Dest_Int IN @ids", new { ids });
        }
    }
}

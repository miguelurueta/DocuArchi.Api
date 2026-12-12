using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacPermisosPerfilTests
{
    internal const string Ruta = "/perfiles/OPERADOR/permisos/ADM_TEST/";
    internal static string Capacidad(string operacion) => operacion == "asignar" ? "ADM_RBAC_ASIGNAR" : "ADM_RBAC_REVOCAR";
    private static RbacEstadoPermisoPerfil Estado(string relacion, bool propio = false, bool activo = true) => new()
    {
        Perfil = new() { Id = 2, Codigo = "OPERADOR", Activo = activo },
        Permiso = new() { Id = 8, Codigo = "ADM_TEST", Activo = true },
        Relacion = relacion == "ausente" ? null : new() { PerfilId = 2, PermisoId = 8, Activo = relacion == "activo" },
        PerfilDelActor = propio, UsuariosAfectados = 2
    };
    private static Mock<IRbacPermisosPerfilRepository> Repositorio(RbacEstadoPermisoPerfil estado)
    {
        var repo = new Mock<IRbacPermisosPerfilRepository>(MockBehavior.Strict);
        repo.Setup(r => r.EjecutarCambioPermisoPerfilRbacAsync(It.IsAny<RbacAdministracionContexto>(),
            It.IsAny<RbacComandoCompartido>(), It.IsAny<string>(),
            It.IsAny<Func<RbacEstadoPermisoPerfil, RbacResultadoComando>>(), It.IsAny<CancellationToken>()))
            .Returns((RbacAdministracionContexto contexto, RbacComandoCompartido comando, string requestId,
                Func<RbacEstadoPermisoPerfil, RbacResultadoComando> decidir, CancellationToken ct) =>
                Task.FromResult(new RbacComandoConfirmado(decidir(estado), false)));
        return repo;
    }
    internal static async Task<JsonElement> LeerAsync(HttpResponseMessage response, int expected = 200)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == expected, text);
        using var json = JsonDocument.Parse(text);
        return json.RootElement.Clone();
    }
    internal static Task<HttpResponseMessage> EnviarAsync(HttpClient cliente, string operacion, string esperado,
        string? key = null, string? perfil = null, string? permiso = null, string motivo = "Cambio de prueba")
        => RbacGestionPerfilesTests.EnviarAsync(cliente, "POST",
            "/perfiles/" + (perfil ?? "OPERADOR") + "/permisos/" + (permiso ?? "ADM_TEST") + "/" + operacion,
            new { motivo, estadoEsperado = esperado }, key ?? Guid.NewGuid().ToString("D"));

    [Theory]
    [InlineData("asignar", "ausente", "activo", true)]
    [InlineData("asignar", "inactivo", "activo", true)]
    [InlineData("asignar", "activo", "activo", false)]
    [InlineData("revocar", "activo", "inactivo", true)]
    [InlineData("revocar", "inactivo", "inactivo", false)]
    [InlineData("revocar", "ausente", "ausente", false)]
    public async Task Transiciones_y_noop_conservan_los_siete_campos_del_contrato(string operacion, string anterior, string actual, bool cambio)
    {
        var repo = Repositorio(Estado(anterior));
        await using var host = await RbacHttpProductionTests.IniciarAsync(configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente = RbacHttpProductionTests.Cliente(host, Capacidad(operacion));
        var json = await LeerAsync(await EnviarAsync(cliente, operacion, anterior));
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.Equal("OK", json.GetProperty("message").GetString());
        var data = json.GetProperty("data");
        Assert.Equal(7, data.EnumerateObject().Count());
        Assert.Equal("OPERADOR", data.GetProperty("PerfilCodigo").GetString());
        Assert.Equal("ADM_TEST", data.GetProperty("PermisoCodigo").GetString());
        Assert.Equal(anterior, data.GetProperty("EstadoAnterior").GetString());
        Assert.Equal(actual, data.GetProperty("EstadoActual").GetString());
        Assert.Equal(cambio, data.GetProperty("CambioAplicado").GetBoolean());
        Assert.Equal(cambio, data.GetProperty("RequiereNuevoLogin").GetBoolean());
        Assert.Equal(2, data.GetProperty("UsuariosAfectados").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("meta").GetProperty("RequestId").GetString()));
        foreach (var forbidden in new[] { "Motivo", "Clave", "PerfilId", "Huella", "AsignadoPor" })
            Assert.DoesNotContain(forbidden, json.GetRawText());
    }

    [Theory, InlineData("asignar"), InlineData("revocar")]
    public async Task Capacidad_especifica_no_se_intercambia_y_no_autenticado_no_llega_a_persistencia(string operacion)
    {
        var repo = new Mock<IRbacPermisosPerfilRepository>(MockBehavior.Strict);
        await using var host = await RbacHttpProductionTests.IniciarAsync(configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var anonimo = RbacHttpProductionTests.Cliente(host);
        await LeerAsync(await EnviarAsync(anonimo, operacion, "ausente"), 401);
        using var ajeno = RbacHttpProductionTests.Cliente(host, Capacidad(operacion == "asignar" ? "revocar" : "asignar"));
        await LeerAsync(await EnviarAsync(ajeno, operacion, "ausente"), 403);
        repo.VerifyNoOtherCalls();
    }

    [Theory, InlineData(null), InlineData(""), InlineData("no-uuid"), InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Clave_invalida_es_400_antes_del_repositorio(string? key)
    {
        var repo = new Mock<IRbacPermisosPerfilRepository>(MockBehavior.Strict);
        await using var host = await RbacHttpProductionTests.IniciarAsync(configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(cliente, "POST", Ruta + "asignar",
            new { motivo = "Prueba", estadoEsperado = "ausente" }, key), 400);
        repo.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("motivo_vacio"), InlineData("motivo_largo"), InlineData("motivo_unicode"), InlineData("motivo_nulo")]
    [InlineData("estado_ambiguo"), InlineData("perfil_minuscula"), InlineData("permiso_largo")]
    public async Task Intencion_invalida_no_invoca_persistencia(string caso)
    {
        var repo = new Mock<IRbacPermisosPerfilRepository>(MockBehavior.Strict);
        await using var host = await RbacHttpProductionTests.IniciarAsync(configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        string? motivo = caso switch { "motivo_vacio" => " \t ", "motivo_largo" => new('a', 251),
            "motivo_unicode" => "emoji \U0001F600", "motivo_nulo" => null, _ => "Prueba" };
        await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(cliente, "POST",
            "/perfiles/" + (caso == "perfil_minuscula" ? "operador" : "OPERADOR") +
            "/permisos/" + (caso == "permiso_largo" ? new string('A', 121) : "ADM_TEST") + "/asignar",
            new { motivo, estadoEsperado = caso == "estado_ambiguo" ? "Activo" : "ausente" }, Guid.NewGuid().ToString("D")), 400);
        repo.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("ActorId"), InlineData("Alias"), InlineData("UsuarioId"), InlineData("Empresa")]
    [InlineData("SQL"), InlineData("HuellaImpactoEsperada")]
    public async Task Body_cerrado_rechaza_campos_ajenos(string campo)
    {
        var repo = new Mock<IRbacPermisosPerfilRepository>(MockBehavior.Strict);
        await using var host = await RbacHttpProductionTests.IniciarAsync(configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        var body = new Dictionary<string, object> { ["motivo"] = "Prueba", ["estadoEsperado"] = "ausente", [campo] = "inyectado" };
        var json = await LeerAsync(await RbacGestionPerfilesTests.EnviarAsync(cliente, "POST", Ruta + "asignar", body, Guid.NewGuid().ToString("D")), 400);
        Assert.DoesNotContain("inyectado", json.GetRawText());
        repo.VerifyNoOtherCalls();
    }

    [Theory, InlineData("query"), InlineData("header")]
    public async Task Frontera_rechaza_actor_o_alias_inyectado_sin_ejecutar_el_caso_de_uso(string canal)
    {
        var repo = new Mock<IRbacPermisosPerfilRepository>(MockBehavior.Strict);
        await using var host = await RbacHttpProductionTests.IniciarAsync(configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        using var request = new HttpRequestMessage(HttpMethod.Post, RbacGestionPerfilesTests.Base + Ruta + "asignar" +
            (canal == "query" ? "?ActorId=142" : "")) { Content = System.Net.Http.Json.JsonContent.Create(new { motivo = "Prueba", estadoEsperado = "ausente" }) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        if (canal == "header") request.Headers.Add("X-Db-Alias", "inyectado");
        await LeerAsync(await cliente.SendAsync(request), 400);
        repo.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("propio", 403), InlineData("reservado", 403), InlineData("legacy", 403)]
    [InlineData("inactivo", 409), InlineData("expectativa", 409), InlineData("ausente", 404)]
    public async Task Reglas_se_aplican_sobre_el_estado_que_entrega_la_unidad(string caso, int status)
    {
        var estado = caso == "ausente" ? new RbacEstadoPermisoPerfil() : Estado("activo", caso == "propio", caso != "inactivo");
        var repo = Repositorio(estado);
        await using var host = await RbacHttpProductionTests.IniciarAsync(configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_ASIGNAR");
        await LeerAsync(await EnviarAsync(cliente, "asignar", caso == "expectativa" ? "ausente" : "activo",
            permiso: caso == "reservado" ? "ADM_RBAC_ASIGNAR" : caso == "legacy" ? "RA_TEST" : null), status);
    }

    [Theory]
    [InlineData("conocida", 503, "DEPENDENCY_CAUSE_AVAILABLE")]
    [InlineData("sin_causa", 503, "NO_ADDITIONAL_CAUSE")]
    [InlineData("desconocida", 500, "CAUSE_UNCLASSIFIED")]
    public async Task Production_conserva_diagnostico_seguro_y_correlacion_en_respuesta_y_logs(string caso, int status, string technical)
    {
        Exception error = caso == "desconocida" ? new Exception("token=secreto; SELECT persona; C:\\privado")
            : new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE", "persistencia", "actualizar_concesion",
                caso == "sin_causa" ? null : new Exception(new string('x', 12000) + " password=secreto; SELECT persona"));
        var repo = new Mock<IRbacPermisosPerfilRepository>();
        repo.Setup(r => r.EjecutarCambioPermisoPerfilRbacAsync(It.IsAny<RbacAdministracionContexto>(),
            It.IsAny<RbacComandoCompartido>(), It.IsAny<string>(), It.IsAny<Func<RbacEstadoPermisoPerfil, RbacResultadoComando>>(),
            It.IsAny<CancellationToken>())).ThrowsAsync(error);
        var logs = new ConcurrentQueue<string>();
        await using var host = await RbacHttpProductionTests.IniciarAsync(registros: logs, configurarGestion:
            s => s.Replace(ServiceDescriptor.Singleton(repo.Object)));
        using var cliente = RbacHttpProductionTests.Cliente(host, "ADM_RBAC_REVOCAR");
        var json = await LeerAsync(await EnviarAsync(cliente, "revocar", "activo"), status);
        var meta = json.GetProperty("meta");
        Assert.Equal(technical, meta.GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
        var requestId = meta.GetProperty("RequestId").GetString()!;
        Assert.Contains(logs, line => line.Contains(requestId) && line.Contains("usuarioId=141"));
        foreach (var forbidden in new[] { "secreto", "SELECT", "C:\\privado", "persona", new string('x', 100) })
        {
            Assert.DoesNotContain(forbidden, json.GetRawText());
            Assert.DoesNotContain(logs, line => line.Contains(forbidden));
        }
    }
}

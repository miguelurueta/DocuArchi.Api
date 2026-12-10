using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Collections.Concurrent;
using DocuArchi.Api.Controllers.Administracion.Seguridad.Rbac;
using DocuArchi.Api.Infrastructure.DependencyInjection;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacHttpProductionTests
{
    private const string Base = "/api/administracion/seguridad/rbac";
    private static readonly SymmetricSecurityKey Clave = new(Enumerable.Range(1, 64).Select(i => (byte)i).ToArray());

    [Theory]
    [InlineData("/perfiles")]
    [InlineData("/perfiles/OPERADOR")]
    [InlineData("/permisos")]
    [InlineData("/perfiles/OPERADOR/permisos")]
    [InlineData("/perfiles/OPERADOR/usuarios")]
    [InlineData("/usuarios/142/perfiles")]
    [InlineData("/usuarios/142/permisos-efectivos")]
    [InlineData("/auditoria")]
    public async Task Ocho_rutas_serializan_envelope_con_proyeccion_y_correlacion(string ruta)
    {
        await using var host = await IniciarAsync();
        using var cliente = Cliente(host, "ADM_RBAC_CONSULTAR", "ADM_RBAC_AUDITORIA_CONSULTAR");
        var response = await cliente.GetAsync(Base + ruta);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        using var json = JsonDocument.Parse(body);
        Assert.True(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("OK", json.RootElement.GetProperty("message").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("meta").GetProperty("RequestId").GetString()));
        Assert.Equal(3, json.RootElement.GetProperty("meta").GetProperty("Total").GetInt32());
        Assert.DoesNotContain("motivo", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("huella", body, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/perfiles", null, 401)]
    [InlineData("/perfiles", "ADM_MENU_VER", 403)]
    [InlineData("/auditoria", "ADM_RBAC_CONSULTAR", 403)]
    [InlineData("/perfiles?PageSize=0", "ADM_RBAC_CONSULTAR", 400)]
    [InlineData("/perfiles?Page=abc", "ADM_RBAC_CONSULTAR", 400)]
    [InlineData("/usuarios/0/perfiles", "ADM_RBAC_CONSULTAR", 400)]
    [InlineData("/perfiles/no-canonico", "ADM_RBAC_CONSULTAR", 400)]
    public async Task Fallos_autenticacion_politica_y_binding_conservan_contrato(string ruta, string? permiso, int status)
    {
        await using var host = await IniciarAsync();
        using var cliente = permiso is null ? Cliente(host) : Cliente(host, permiso);
        var response = await cliente.GetAsync(Base + ruta);
        Assert.Equal(status, (int)response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(body.RootElement.GetProperty("success").GetBoolean());
        Assert.True(body.RootElement.GetProperty("errors")[0].TryGetProperty("UserMessage", out _));
        Assert.True(body.RootElement.GetProperty("meta").GetProperty("Metadata").TryGetProperty("Stage", out _));
    }

    [Theory]
    [InlineData("RBAC_OPERACION_NO_AUTORIZADA", 403)]
    [InlineData("RBAC_DEPENDENCIA_NO_DISPONIBLE", 503)]
    [InlineData("RBAC_RECURSO_NO_ENCONTRADO", 404)]
    public async Task Jwt_antiguo_fuente_caida_y_recurso_ausente_no_se_convierten_en_vacio(string codigo, int status)
    {
        await using var host = await IniciarAsync(new RbacAdministracionException(codigo, "persistencia", "consultar_filas",
            new InvalidOperationException("SELECT secreto FROM dato; password=privado; C:\\datos\\persona; token=sensible")));
        using var cliente = Cliente(host, "ADM_RBAC_CONSULTAR");
        var response = await cliente.GetAsync(Base + "/perfiles");
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(status, (int)response.StatusCode);
        foreach (var valor in new[] { "SELECT", "privado", "C:\\datos", "sensible" }) Assert.DoesNotContain(valor, body);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(codigo, json.RootElement.GetProperty("errors")[0].GetProperty("Code").GetString());
        Assert.Equal("DEPENDENCY_CAUSE_AVAILABLE", json.RootElement.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
    }

    [Fact] public async Task Fallo_inesperado_en_Production_no_inventa_causa_ni_publica_detalle_privado()
    {
        await using var host=await IniciarAsync(new InvalidOperationException("SELECT persona; password=privado; token=secreto"));
        using var cliente=Cliente(host,"ADM_RBAC_CONSULTAR");
        var respuesta=await cliente.GetAsync(Base+"/perfiles"); var texto=await respuesta.Content.ReadAsStringAsync();
        Assert.Equal(500,(int)respuesta.StatusCode);
        using var json=JsonDocument.Parse(texto);
        Assert.Equal("CAUSE_UNCLASSIFIED",json.RootElement.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
        foreach(var secreto in new[]{"SELECT","privado","secreto"}) Assert.DoesNotContain(secreto,texto);
    }

    [Fact] public async Task Respuesta_http_Production_y_logs_comparten_la_correlacion_observada()
    {
        var registros=new ConcurrentQueue<string>();
        await using var host=await IniciarAsync(new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE","persistencia","consultar_filas",new Exception("token=privado")),registros:registros);
        using var cliente=Cliente(host,"ADM_RBAC_CONSULTAR");
        var respuesta=await cliente.GetAsync(Base+"/perfiles");
        Assert.Equal(503,(int)respuesta.StatusCode);
        using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var requestId=json.RootElement.GetProperty("meta").GetProperty("RequestId").GetString()!;
        Assert.Contains(registros,linea=>linea.Contains(requestId) && linea.Contains("RBAC_DEPENDENCIA_NO_DISPONIBLE")
            && linea.Contains("stage=persistencia") && linea.Contains("usuarioId=141"));
        Assert.DoesNotContain(registros,linea=>linea.Contains("privado"));
    }

    private sealed class RegistroProvider(ConcurrentQueue<string> lineas) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName)=>new Registro(lineas,categoryName);
        public void Dispose() { }
        private sealed class Registro(ConcurrentQueue<string> lineas,string categoria) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState:notnull=>null;
            public bool IsEnabled(LogLevel level)=>level>=LogLevel.Warning;
            public void Log<TState>(LogLevel level,EventId id,TState state,Exception? exception,Func<TState,Exception?,string> formatter)
            {
                if (!categoria.Contains("RbacErrorResponseFactory")) return;
                Assert.Null(exception); lineas.Enqueue(formatter(state,exception));
            }
        }
    }

    [Fact] public async Task Politica_ausente_falla_cerrado_sin_sustituirla_por_permiso_legacy()
    {
        await using var host=await IniciarAsync(politicaAusente:true);
        using var cliente=Cliente(host,"ADM_RBAC_CONSULTAR");
        var respuesta=await cliente.GetAsync(Base+"/perfiles");
        Assert.Equal(500,(int)respuesta.StatusCode);
        using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("RBAC_OPERACION_FALLIDA",json.RootElement.GetProperty("errors")[0].GetProperty("Code").GetString());
    }

    private sealed class PoliticaAusenteProvider : Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider
    {
        private readonly Microsoft.AspNetCore.Authorization.DefaultAuthorizationPolicyProvider original =
            new(Microsoft.Extensions.Options.Options.Create(new Microsoft.AspNetCore.Authorization.AuthorizationOptions()));
        public Task<Microsoft.AspNetCore.Authorization.AuthorizationPolicy?> GetPolicyAsync(string name)=>Task.FromResult<Microsoft.AspNetCore.Authorization.AuthorizationPolicy?>(null);
        public Task<Microsoft.AspNetCore.Authorization.AuthorizationPolicy> GetDefaultPolicyAsync()=>original.GetDefaultPolicyAsync();
        public Task<Microsoft.AspNetCore.Authorization.AuthorizationPolicy?> GetFallbackPolicyAsync()=>original.GetFallbackPolicyAsync();
    }

    internal static async Task<WebApplication> IniciarAsync(Exception? fallo = null, bool usarFixtureReal = false, ConcurrentQueue<string>? registros = null, bool politicaAusente = false, Action<IServiceCollection>? configurarGestion = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ApplicationName = typeof(RbacAdministracionConsultasController).Assembly.FullName });
        if(registros is not null) builder.Logging.AddProvider(new RegistroProvider(registros));
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?> {
            ["Administracion:Rbac:Ambitos:0:Alias"]="gestion", ["Administracion:Rbac:Ambitos:0:EmpresaId"]="1",
            ["Administracion:Rbac:Ambitos:0:ModuloId"]="7", ["Administracion:Rbac:Ambitos:0:ModuloNombre"]="Gestión",
            ["Administracion:Rbac:Ambitos:0:AislamientoVerificado"]="true" });
        builder.Services.AddControllers().AddApplicationPart(typeof(RbacAdministracionConsultasController).Assembly)
            .AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = null);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o => {
            o.MapInboundClaims=false;
            o.TokenValidationParameters = new() { ValidateIssuerSigningKey=true, IssuerSigningKey=Clave, ValidateIssuer=false, ValidateAudience=false, ValidateLifetime=true };
        });
        var conexiones = new Mock<IDbConnectionFactory>(); conexiones.Setup(c => c.GetAvailableAliases()).Returns(["gestion"]);
        builder.Services.AddSingleton(conexiones.Object);
        builder.Services.AddSingleton(new Mock<MiApp.Repository.DataAccess.IDapperCrudEngine>().Object);
        builder.Services.AddAdministracion(builder.Configuration);
        if(politicaAusente) builder.Services.Replace(ServiceDescriptor.Singleton<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider,PoliticaAusenteProvider>());
        if (usarFixtureReal) {
            builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?> {
                ["DbEngine"]="mysql", ["ConnectionStrings:MySqlConnection_gestion"]=RbacMysqlFixtureTests.Conexion });
            builder.Services.Replace(ServiceDescriptor.Singleton<IDbConnectionFactory>(new DbConnectionFactoryImpl(builder.Configuration,"gestion")));
            builder.Services.AddScoped<MiApp.Repository.DataAccess.IDapperCrudEngine,MiApp.Repository.DataAccess.DapperCrudEngine>();
        }
        var repo = new Mock<IRbacAdministracionConsultasRepository>();
        repo.Setup(r => r.ConsultarProyeccionAdministrativaRbacAsync(It.IsAny<RbacAdministracionContexto>(), It.IsAny<RbacConsultaCriterios>(), It.IsAny<CancellationToken>()))
            .Returns<RbacAdministracionContexto,RbacConsultaCriterios,CancellationToken>((_,_,_) => fallo is null
                ? Task.FromResult(new RbacConsultaPagina([new() { Id=1, Codigo="OPERADOR", PerfilCodigo="OPERADOR", Nombre="Operador", PerfilesOrigen=["OPERADOR"] }],3))
                : Task.FromException<RbacConsultaPagina>(fallo));
        if (!usarFixtureReal) builder.Services.Replace(ServiceDescriptor.Singleton(repo.Object));
        configurarGestion?.Invoke(builder.Services);
        var app=builder.Build(); app.UseRouting(); app.UseAuthentication(); app.UseAuthorization(); app.MapControllers();
        await app.StartAsync(); return app;
    }

    internal static HttpClient Cliente(WebApplication host, params string[] permisos)
    {
        var address=host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var cliente=new HttpClient { BaseAddress=new Uri(address) };
        if (permisos.Length>0) {
            var claims=RbacSeguridadTests.Principal().Claims.Where(c => c.Type!="perm").Concat(permisos.Select(p => new Claim("perm",p)));
            var token=new JwtSecurityToken(claims:claims, expires:DateTime.UtcNow.AddMinutes(5), signingCredentials:new(Clave,SecurityAlgorithms.HmacSha256));
            cliente.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        }
        return cliente;
    }
}

using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using AutoMapper;
using DocuArchi.Api.Controllers.Account.Preferencias.Sidebar;
using DocuArchi.Api.Infrastructure.DependencyInjection;
using DocuArchi.Api.Infrastructure.TipologiasDocumentales.Actualizacion;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using MiApp.Models.Models.Account.Preferencias.Sidebar;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Account.Preferencias.Sidebar;
using MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Services.Service.Mapping.Account;
using Moq;
using Xunit;

namespace DocuArchi.Api.Tests.Account;

public sealed class PreferenciaSidebarHttpProductionTests
{
    internal const string Ruta = "/api/account/me/preferencias/sidebar";
    private const string RutaTipologia = "/api/gestor-documental/tipologias-documentales/actualizacion/workflow-radicacion/123";
    private static readonly SymmetricSecurityKey Clave = new(Enumerable.Range(1, 64).Select(i => (byte)i).ToArray());

    [Theory]
    [InlineData("ausente",401)]
    [InlineData("expirado",401)]
    [InlineData("invalido",401)]
    [InlineData("RECOVERY",403)]
    [InlineData("duplicado",403)]
    [InlineData("alias-ausente",403)]
    [InlineData("empresa-ajena",403)]
    public async Task AutenticacionYContextoRechazanSinLeerPreferencias(string modo, int estado)
    {
        var repo = new Mock<IPreferenciaSidebarRepository>(MockBehavior.Strict);
        await using var host = await IniciarAsync(repo.Object);
        using var cliente = Cliente(host, modo);
        await VerificarErrorAsync(await cliente.GetAsync(Ruta), estado,
            estado == 401 ? "SIDEBAR_PREFERENCE_UNAUTHORIZED" : "SIDEBAR_PREFERENCE_FORBIDDEN");
        repo.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\"}")]
    [InlineData("{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\",\"expectedRevision\":\"0\"}")]
    [InlineData("{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\",\"expectedRevision\":0,\"expectedRevision\":0}")]
    [InlineData("{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\",\"expectedRevision\":0,\"usuarioId\":999}")]
    [InlineData("{\"sidebarColor\":\"Blue\",\"sidebarPattern\":\"none\",\"expectedRevision\":0}")]
    public async Task BindingHttpRealMantieneSobreYNoEscribe(string cuerpo)
    {
        var repo = new Mock<IPreferenciaSidebarRepository>(MockBehavior.Strict);
        await using var host = await IniciarAsync(repo.Object);
        using var cliente = Cliente(host);
        await VerificarErrorAsync(await cliente.PutAsync(Ruta, new StringContent(cuerpo, Encoding.UTF8, "application/json")), 400, "SIDEBAR_PREFERENCE_INVALID");
        repo.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("GET","?usuarioId=999",null)]
    [InlineData("PUT","?empresaId=9","{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\",\"expectedRevision\":0}")]
    [InlineData("GET","","{\"usuarioId\":999}")]
    [InlineData("PUT","","")]
    public async Task SelectoresYCuerpoInvalidoSeRechazanEnFrontera(string metodo, string query, string? cuerpo)
    {
        var repo = new Mock<IPreferenciaSidebarRepository>(MockBehavior.Strict);
        await using var host = await IniciarAsync(repo.Object);
        using var cliente = Cliente(host);
        using var solicitud = new HttpRequestMessage(new HttpMethod(metodo), Ruta + query);
        if (cuerpo is not null) solicitud.Content = new StringContent(cuerpo, Encoding.UTF8, "application/json");
        await VerificarErrorAsync(await cliente.SendAsync(solicitud), 400, "SIDEBAR_PREFERENCE_INVALID");
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetAusenteNoInsertaYExponeExactamenteContrato()
    {
        var repo = new Mock<IPreferenciaSidebarRepository>(MockBehavior.Strict);
        repo.Setup(r => r.ConsultarPreferenciaSidebarAsync(100,"gestion",It.IsAny<CancellationToken>())).ReturnsAsync((PreferenciaSidebar?)null);
        await using var host = await IniciarAsync(repo.Object);
        using var cliente = Cliente(host);
        using var respuesta = await cliente.GetAsync(Ruta);
        Assert.Equal(200,(int)respuesta.StatusCode);
        Assert.Equal("no-store", respuesta.Headers.CacheControl!.ToString());
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(new[] { "success", "message", "data", "meta", "errors" }, json.RootElement.EnumerateObject().Select(p => p.Name));
        var datos = json.RootElement.GetProperty("data");
        Assert.Equal(new[] { "sidebarColor", "sidebarPattern", "revision", "updatedAt" }, datos.EnumerateObject().Select(p => p.Name));
        Assert.Equal("blue",datos.GetProperty("sidebarColor").GetString());
        Assert.Equal("none",datos.GetProperty("sidebarPattern").GetString());
        Assert.Equal(0,datos.GetProperty("revision").GetInt32());
        Assert.Equal(JsonValueKind.Null,datos.GetProperty("updatedAt").ValueKind);
        repo.Verify(r=>r.ConsultarPreferenciaSidebarAsync(100,"gestion",It.IsAny<CancellationToken>()),Times.Once);
        repo.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("conocida",503)]
    [InlineData("desconocida",500)]
    [InlineData("resultado",500)]
    [InlineData("rollback",503)]
    [InlineData("commit-incierto",500)]
    public async Task FallosProductionPublicanDiagnosticoSeguroYCausaCorrelacionada(string modo, int estado)
    {
        var privado = new string('X', 900) + " password=prohibido; SELECT token FROM privado; C:\\persona\\dato; correo@fixture.invalid";
        Exception causa = modo is "conocida" or "rollback" ? new TimeoutException(privado) : new Exception(privado);
        if (modo == "resultado") causa = new FalloResultadoSidebarException(908, null, null);
        if (modo is "rollback" or "commit-incierto")
        {
            var diagnostico = new DatabaseOperationDiagnostics();
            diagnostico.Capture(modo == "rollback" ? "ActualizarPreferenciaSidebar" : "ConfirmarPreferenciaSidebar", causa);
            if (modo == "rollback") diagnostico.CaptureSecondary("RevertirPreferenciaSidebar", new Exception(privado));
            else diagnostico.AttemptCommit();
            causa = new DatabaseOperationDiagnosticException(diagnostico);
        }
        var repo = new Mock<IPreferenciaSidebarRepository>(MockBehavior.Strict);
        repo.Setup(r => r.ConsultarPreferenciaSidebarAsync(100,"gestion",It.IsAny<CancellationToken>())).ThrowsAsync(causa);
        var registros = new ConcurrentQueue<string>();
        await using var host = await IniciarAsync(repo.Object, registros: registros);
        using var cliente = Cliente(host);
        using var respuesta = await cliente.GetAsync(Ruta);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        var json = await VerificarErrorAsync(respuesta, estado, estado == 503 ? "SIDEBAR_PREFERENCE_UNAVAILABLE" : "SIDEBAR_PREFERENCE_ERROR");
        var meta = json.GetProperty("meta");
        var metadata = meta.GetProperty("Metadata");
        Assert.True(metadata.TryGetProperty("Stage",out _));
        Assert.True(metadata.TryGetProperty("Operation",out _));
        Assert.True(metadata.TryGetProperty("TechnicalDetail",out _));
        if (modo == "conocida") Assert.Equal("DEPENDENCY_TIMEOUT",metadata.GetProperty("TechnicalCode").GetString());
        if (modo == "desconocida") Assert.False(metadata.TryGetProperty("TechnicalCode",out _));
        if (modo == "resultado") Assert.Equal(908,metadata.GetProperty("EngineErrorCode").GetInt32());
        if (modo == "rollback") Assert.True(metadata.GetProperty("RollbackFailed").GetBoolean());
        if (modo == "commit-incierto") { Assert.True(metadata.GetProperty("CommitAttempted").GetBoolean()); Assert.False(metadata.GetProperty("CommitConfirmed").GetBoolean()); }
        var requestId = meta.GetProperty("RequestId").GetString()!;
        Assert.Contains(registros, linea => linea.Contains(requestId) && linea.Contains("stage=read") && linea.Contains("usuarioId=100")
            && linea.Contains("durationMs=") && linea.Contains("metaStatus=error"));
        var texto = cuerpo + string.Join(' ',registros);
        foreach(var prohibido in new[] { "prohibido", "SELECT", "persona", "correo@fixture", new string('X',30) }) Assert.DoesNotContain(prohibido,texto);
    }

    [Theory]
    [InlineData(false,401,"TIPDOC-UPD-AUTH-REQUIRED")]
    [InlineData(true,403,"TIPDOC-UPD-ACCESS-DENIED")]
    public async Task DecoradorPreserva401Y403HistoricosDeTipologias(bool denegar, int estado, string codigo)
    {
        await using var host = await IniciarAsync(denegar: denegar);
        using var cliente = Cliente(host, denegar ? "valido" : "ausente");
        using var respuesta = await cliente.PatchAsync(RutaTipologia, new StringContent("{}",Encoding.UTF8,"application/json"));
        Assert.Equal(estado,(int)respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(codigo,json.RootElement.GetProperty("errors")[0].GetProperty("Code").GetString());
        await VerificarErrorAsync(await cliente.GetAsync(Ruta),estado,denegar ? "SIDEBAR_PREFERENCE_FORBIDDEN" : "SIDEBAR_PREFERENCE_UNAUTHORIZED");
    }

    [Fact]
    public async Task PutConflictoYParConfirmadoUsanHttpEfectivoYNoStore()
    {
        var repo = new Mock<IPreferenciaSidebarRepository>(MockBehavior.Strict);
        repo.SetupSequence(r=>r.GuardarPreferenciaSidebarAsync(100,2,"gestion","violet","school",3,It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoGuardadoSidebar { Estado = EstadoGuardadoSidebar.Guardado, Preferencia = new() {
                SidebarColor="violet",SidebarPattern="school",Revision=4,UpdatedAt=new DateTime(2026,12,13,1,2,3) } })
            .ReturnsAsync(new ResultadoGuardadoSidebar { Estado = EstadoGuardadoSidebar.RevisionEnConflicto });
        await using var host = await IniciarAsync(repo.Object);
        using var cliente = Cliente(host);
        const string cuerpo = "{\"sidebarColor\":\"violet\",\"sidebarPattern\":\"school\",\"expectedRevision\":3}";
        using var primera = await cliente.PutAsync(Ruta,new StringContent(cuerpo,Encoding.UTF8,"application/json"));
        Assert.Equal(200,(int)primera.StatusCode);
        Assert.Equal("no-store",primera.Headers.CacheControl!.ToString());
        using var json = JsonDocument.Parse(await primera.Content.ReadAsStringAsync());
        Assert.Equal("2026-12-13T01:02:03Z",json.RootElement.GetProperty("data").GetProperty("updatedAt").GetString());
        Assert.Equal(4,json.RootElement.GetProperty("data").GetProperty("revision").GetInt32());
        await VerificarErrorAsync(await cliente.PutAsync(Ruta,new StringContent(cuerpo,Encoding.UTF8,"application/json")),409,"SIDEBAR_PREFERENCE_CONFLICT");
    }

    internal static async Task<JsonElement> VerificarErrorAsync(HttpResponseMessage respuesta, int estado, string codigo)
    {
        Assert.Equal(estado,(int)respuesta.StatusCode);
        Assert.Equal("no-store",respuesta.Headers.CacheControl!.ToString());
        Assert.Equal("application/json",respuesta.Content.Headers.ContentType!.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(codigo,json.RootElement.GetProperty("message").GetString());
        Assert.Equal(codigo,json.RootElement.GetProperty("errors")[0].GetProperty("Code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("errors")[0].GetProperty("UserMessage").GetString()));
        Assert.Equal(respuesta.Headers.GetValues("X-Request-Id").Single(),json.RootElement.GetProperty("meta").GetProperty("RequestId").GetString());
        return json.RootElement.Clone();
    }

    internal static async Task<WebApplication> IniciarAsync(IPreferenciaSidebarRepository? repo = null, bool denegar = false,
        ConcurrentQueue<string>? registros = null, Action<IServiceCollection>? configurar = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName="Production", ApplicationName=typeof(PreferenciaSidebarController).Assembly.FullName });
        builder.Logging.ClearProviders();
        if (registros is not null) builder.Logging.AddProvider(new RegistroSidebarProvider(registros));
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(PreferenciaSidebarController).Assembly).AddJsonOptions(o=>o.JsonSerializerOptions.PropertyNamingPolicy=null);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>
        {
            // Se conserva el mapeo predeterminado real de Program.cs, incluido sub -> NameIdentifier.
            o.TokenValidationParameters=new() { ValidateIssuerSigningKey=true, IssuerSigningKey=Clave, ValidateIssuer=false, ValidateAudience=false,
                ValidateLifetime=true, ClockSkew=TimeSpan.Zero };
        });
        builder.Services.AddAuthorization(o=> { if(denegar) o.DefaultPolicy=new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim("fixture-allow").Build(); });
        builder.Services.AddScoped<IErrorActualizacionTipologiaFactory,ErrorActualizacionTipologiaFactory>();
        builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler,ResultadoAutorizacionActualizacionTipologia>();
        var fabrica=new Mock<IDbConnectionFactory>(); fabrica.Setup(f=>f.GetAvailableAliases()).Returns(["gestion"]);
        builder.Services.AddSingleton(fabrica.Object);
        builder.Services.AddScoped<IDapperCrudEngine,DapperCrudEngine>();
        var identidades=new Mock<IIdentidadSidebarRepository>(MockBehavior.Strict);
        identidades.Setup(i=>i.ConsultarModulosSidebarAsync(2,It.IsAny<CancellationToken>())).ReturnsAsync([
            new ModuloSidebar { ModuloId=1,EmpresaId=2,TipoModulo="GESTOR DOCUMENTAL",Alias="gestion",EstadoEmpresa=1,EstadoModulo=1 }]);
        identidades.Setup(i=>i.ConsultarIdentidadSidebarAsync(OrigenUsuarioSidebar.Gestion,100,"gestion",It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IdentidadSidebar { UsuarioGestionId=100,EmpresaId=2,AccesoVigente=true });
        identidades.Setup(i=>i.ConsultarModulosSidebarAsync(It.Is<int>(id=>id!=2),It.IsAny<CancellationToken>())).ReturnsAsync([]);
        builder.Services.AgregarPreferenciasUsuarioSidebar();
        builder.Services.Replace(ServiceDescriptor.Singleton(identidades.Object));
        if(repo is not null) builder.Services.Replace(ServiceDescriptor.Singleton(repo));
        var mapper=new MapperConfiguration(c=>c.AddProfile<PerfilSidebarPrueba>(),NullLoggerFactory.Instance).CreateMapper();
        builder.Services.AddSingleton(mapper);
        configurar?.Invoke(builder.Services);
        var app=builder.Build(); app.UseRouting(); app.UseAuthentication(); app.UseAuthorization(); app.MapControllers();
        await app.StartAsync(); return app;
    }

    internal static HttpClient Cliente(WebApplication host, string modo="valido", int modulo=1, uint usuario=100, string alias="gestion")
    {
        var direccion=host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var cliente=new HttpClient { BaseAddress=new Uri(direccion) };
        if(modo=="ausente") return cliente;
        var claims=new List<Claim> { new("uid",usuario.ToString()),new("usuarioid",usuario.ToString()),new("emp",modo=="empresa-ajena" ? "99":"2"),
            new("mod",modulo.ToString()),new("sub",$"{(modo=="empresa-ajena" ? 99:2)}:{modulo}:{usuario}"),new(ClaimTypes.NameIdentifier,usuario.ToString()) };
        if(modo!="alias-ausente") claims.Add(new("defaulalias",alias));
        if(modo=="duplicado") claims.Add(new("uid",usuario.ToString()));
        if(modo=="RECOVERY") claims.Add(new("pur","RECOVERY"));
        var expiracion=modo=="expirado" ? DateTime.UtcNow.AddMinutes(-5):DateTime.UtcNow.AddMinutes(5);
        var token=new JwtSecurityToken(claims:claims,notBefore:DateTime.UtcNow.AddMinutes(-10),expires:expiracion,signingCredentials:new(Clave,SecurityAlgorithms.HmacSha256));
        cliente.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",modo=="invalido" ? "fixture-invalido":new JwtSecurityTokenHandler().WriteToken(token));
        return cliente;
    }

    private sealed class PerfilSidebarPrueba : Profile { public PerfilSidebarPrueba()=>PreferenciaSidebarMapping.RegistrarMapeoPreferenciaSidebar(this); }

    private sealed class RegistroSidebarProvider(ConcurrentQueue<string> registros) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoria)=>new Registro(registros,categoria);
        public void Dispose() { }
        private sealed class Registro(ConcurrentQueue<string> registros,string categoria) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState:notnull=>null;
            public bool IsEnabled(LogLevel logLevel)=>true;
            public void Log<TState>(LogLevel logLevel,EventId eventId,TState state,Exception? exception,Func<TState,Exception?,string> formatter)
            { if(categoria.Contains(nameof(PreferenciaSidebarErrorResponseFactory))) { Assert.Null(exception); registros.Enqueue(formatter(state,exception)); } }
        }
    }
}

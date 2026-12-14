using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.DataAccess;
using MySql.Data.MySqlClient;
using Testcontainers.MySql;
using Xunit;
using Xunit.Abstractions;

namespace DocuArchi.Api.Tests.Account;

public sealed class PreferenciaSidebarPersistenciaHttpTests(ITestOutputHelper salida) : IAsyncLifetime
{
    private MySqlContainer? _mysql;
    private DbConnectionFactoryImpl _fabrica = null!;
    private string? _esquemaPropio;
    private bool _esquemaCreado;

    public async Task InitializeAsync()
    {
        var archivoPrivado=Environment.GetEnvironmentVariable("SCRUM508_MYSQL_FIXTURE_CONFIG");
        string conexionFixture;
        if(string.IsNullOrWhiteSpace(archivoPrivado))
        {
            _mysql=new MySqlBuilder("mysql:5.7").Build();
            await _mysql.StartAsync();
            conexionFixture=_mysql.GetConnectionString();
        }
        else
        {
            using var privado=JsonDocument.Parse(await File.ReadAllTextAsync(archivoPrivado));
            var opciones=new MySqlConnectionStringBuilder(privado.RootElement.GetProperty("ConnectionStrings").GetProperty("MySqlConnection_DA").GetString());
            if(opciones.Server is not ("localhost" or "127.0.0.1")||opciones.Port!=3306)
                throw new InvalidOperationException("FIXTURE_SERVER_NOT_AUTHORIZED");
            opciones.Database=string.Empty;opciones.Pooling=false;opciones.ConnectionTimeout=5;opciones.DefaultCommandTimeout=15;
            using var administrador=new MySqlConnection(opciones.ConnectionString);
            await administrador.OpenAsync();
            if(await administrador.ExecuteScalarAsync<string>("SELECT VERSION()")!="5.1.37-community")
                throw new InvalidOperationException("FIXTURE_SERVER_VERSION_NOT_AUTHORIZED");
            _esquemaPropio="scrum508_fixture_"+Guid.NewGuid().ToString("N");
            await administrador.ExecuteAsync($"CREATE DATABASE `{_esquemaPropio}` CHARACTER SET utf8");
            _esquemaCreado=true;opciones.Database=_esquemaPropio;conexionFixture=opciones.ConnectionString;
        }
        _fabrica = new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["DbEngine"]="mysql", ["ConnectionStrings:MySqlConnection_gestion"]=conexionFixture
        }).Build(), "gestion");
        using var conexion = await _fabrica.GetOpenConnectionAsync();
        salida.WriteLine("ServerVersion="+await conexion.ExecuteScalarAsync<string>("SELECT VERSION()"));
        salida.WriteLine("DataScope=owned-synthetic-fixture; OperationalDatabaseWrites=false");
        try
        {
        // Solo SQL estático de fixtures; no contiene delimitadores en literales o procedimientos.
        foreach(var sentencia in (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"Account","Database","schema.sql")))
            .Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
            await conexion.ExecuteAsync(sentencia);
        await conexion.ExecuteAsync("""
            INSERT INTO empresa_gestion_documental VALUES(2,1);
            INSERT INTO gestor_modulos VALUES
              (1,2,'GESTOR DOCUMENTAL','gestion',1),(2,2,'WORKFLOW DOCUMENTAL','gestion',1),
              (3,2,'DOCUARCHI CONTENEDOR','gestion',1),(4,2,'RADICACION','gestion',1),
              (5,2,'WORKFLOW DOCUMENTAL','gestion',1);
            INSERT INTO remit_dest_interno VALUES(100,2,1,NULL),(200,2,1,NULL),(300,2,0,NULL),(400,2,1,'2000-01-01');
            INSERT INTO usuario_workflow VALUES(101,100,1,NULL),(100,200,1,NULL),(102,0,1,NULL),(103,999,1,NULL),(104,100,0,NULL);
            INSERT INTO usuarios_da VALUES(100,100,1,0,NULL);
            INSERT INTO usuario_radicador VALUES(100,100);
            """);
        }
        catch
        {
            try { await DisposeAsync(); }
            catch { salida.WriteLine("FixtureCleanupFailed=true"); }
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if(_esquemaCreado)
        {
            if(_esquemaPropio is null||!System.Text.RegularExpressions.Regex.IsMatch(_esquemaPropio,"\\Ascrum508_fixture_[a-f0-9]{32}\\z"))
                throw new InvalidOperationException("FIXTURE_CLEANUP_SCOPE_INVALID");
            using var conexion=await _fabrica.GetOpenConnectionAsync();
            await conexion.ExecuteAsync($"DROP DATABASE `{_esquemaPropio}`");
            _esquemaCreado=false;salida.WriteLine("OwnedSchemaDropped=true");
        }
        else if(_mysql is not null)
        {
            await _mysql.DisposeAsync();salida.WriteLine("OwnedContainerDisposed=true");
        }
    }

    private Task<Microsoft.AspNetCore.Builder.WebApplication> IniciarHostAsync() =>
        PreferenciaSidebarHttpProductionTests.IniciarAsync(configurar: servicios => {
            servicios.Replace(ServiceDescriptor.Singleton<IDbConnectionFactory>(_fabrica));
            servicios.Replace(ServiceDescriptor.Scoped<IIdentidadSidebarRepository,IdentidadSidebarRepository>());
        });

    private static async Task<JsonElement> GuardarAsync(HttpClient cliente,int revision,string color="violet",string patron="school")
    {
        using var respuesta = await cliente.PutAsync(PreferenciaSidebarHttpProductionTests.Ruta,
            new StringContent(JsonSerializer.Serialize(new { sidebarColor=color,sidebarPattern=patron,expectedRevision=revision }),Encoding.UTF8,"application/json"));
        Assert.Equal(200,(int)respuesta.StatusCode);
        Assert.Equal("no-store",respuesta.Headers.CacheControl!.ToString());
        using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("data").Clone();
    }

    [Fact]
    public async Task ModulosCompartenSoloPropietarioAcreditadoYDenieganVinculosInvalidos()
    {
        await using var host=await IniciarHostAsync();
        using(var gestion=PreferenciaSidebarHttpProductionTests.Cliente(host)) await GuardarAsync(gestion,0);
        foreach(var (modulo,usuario) in new[]{(1,100u),(2,101u),(3,100u),(4,100u),(5,101u)})
        {
            using var cliente=PreferenciaSidebarHttpProductionTests.Cliente(host,modulo:modulo,usuario:usuario);
            using var respuesta=await cliente.GetAsync(PreferenciaSidebarHttpProductionTests.Ruta);
            Assert.Equal(200,(int)respuesta.StatusCode);
            using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            Assert.Equal("violet",json.RootElement.GetProperty("data").GetProperty("sidebarColor").GetString());
            Assert.Equal(1,json.RootElement.GetProperty("data").GetProperty("revision").GetInt32());
        }
        using(var ajeno=PreferenciaSidebarHttpProductionTests.Cliente(host,modulo:2,usuario:100))
        {
            using var respuesta=await ajeno.GetAsync(PreferenciaSidebarHttpProductionTests.Ruta);
            using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            Assert.Equal(0,json.RootElement.GetProperty("data").GetProperty("revision").GetInt32());
            await GuardarAsync(ajeno,0,"gray","nature");
        }
        foreach(var (modulo,usuario) in new[]{(2,102u),(2,103u),(2,104u),(1,300u),(1,400u)})
        {
            using var cliente=PreferenciaSidebarHttpProductionTests.Cliente(host,modulo:modulo,usuario:usuario);
            await PreferenciaSidebarHttpProductionTests.VerificarErrorAsync(await cliente.GetAsync(PreferenciaSidebarHttpProductionTests.Ruta),403,"SIDEBAR_PREFERENCE_FORBIDDEN");
            await PreferenciaSidebarHttpProductionTests.VerificarErrorAsync(await cliente.PutAsync(PreferenciaSidebarHttpProductionTests.Ruta,
                new StringContent("{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\",\"expectedRevision\":0}",Encoding.UTF8,"application/json")),403,"SIDEBAR_PREFERENCE_FORBIDDEN");
        }
        using var conexion=await _fabrica.GetOpenConnectionAsync();
        Assert.Equal(2,await conexion.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM ra_usuario_preferencia_sidebar"));
        Assert.Equal("violet",await conexion.ExecuteScalarAsync<string>("SELECT sidebar_color FROM ra_usuario_preferencia_sidebar WHERE usuario_gestion_id=100"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task DosPeticionesIndependientesConfirmanUnParYUnConflicto(int revision)
    {
        await using var host=await IniciarHostAsync();
        using var primero=PreferenciaSidebarHttpProductionTests.Cliente(host);
        using var segundo=PreferenciaSidebarHttpProductionTests.Cliente(host);
        if(revision==1) await GuardarAsync(primero,0);
        using var barrera=new Barrier(2);
        Task<HttpResponseMessage> Competir(HttpClient cliente,string color,string patron)=>Task.Run(async()=>{
            Assert.True(barrera.SignalAndWait(TimeSpan.FromSeconds(15)));
            return await cliente.PutAsync(PreferenciaSidebarHttpProductionTests.Ruta,new StringContent(JsonSerializer.Serialize(new{
                sidebarColor=color,sidebarPattern=patron,expectedRevision=revision}),Encoding.UTF8,"application/json"));
        });
        var respuestas=await Task.WhenAll(Competir(primero,"gray","nature"),Competir(segundo,"sky","technology"));
        try
        {
            var ganadora=Assert.Single(respuestas,r=>(int)r.StatusCode==200);
            await PreferenciaSidebarHttpProductionTests.VerificarErrorAsync(Assert.Single(respuestas,r=>(int)r.StatusCode==409),409,"SIDEBAR_PREFERENCE_CONFLICT");
            using var json=JsonDocument.Parse(await ganadora.Content.ReadAsStringAsync());
            var par=json.RootElement.GetProperty("data");
            using var conexion=await _fabrica.GetOpenConnectionAsync();
            var persistida=(await conexion.QueryAsync("SELECT * FROM ra_usuario_preferencia_sidebar WHERE usuario_gestion_id=100")).Single();
            Assert.Equal(revision+1,(int)persistida.revision);
            Assert.Equal(par.GetProperty("sidebarColor").GetString(),(string)persistida.sidebar_color);
            Assert.Equal(par.GetProperty("sidebarPattern").GetString(),(string)persistida.sidebar_pattern);
        }
        finally {foreach(var respuesta in respuestas) respuesta.Dispose();}
    }

    [Fact]
    public async Task FalloRealDelMotorConservaCausaHastaHttpSinConfundirAusencia()
    {
        await using var host=await IniciarHostAsync();
        using var cliente=PreferenciaSidebarHttpProductionTests.Cliente(host);
        using(var conexion=await _fabrica.GetOpenConnectionAsync())
            await conexion.ExecuteAsync("RENAME TABLE ra_usuario_preferencia_sidebar TO preferencia_fixture_no_disponible");
        using var respuesta=await cliente.GetAsync(PreferenciaSidebarHttpProductionTests.Ruta);
        var cuerpo=await PreferenciaSidebarHttpProductionTests.VerificarErrorAsync(respuesta,500,"SIDEBAR_PREFERENCE_ERROR");
        Assert.Equal(JsonValueKind.Null,cuerpo.GetProperty("data").ValueKind);
        var metadata=cuerpo.GetProperty("meta").GetProperty("Metadata");
        Assert.Equal("SCHEMA_UNAVAILABLE",metadata.GetProperty("TechnicalCode").GetString());
        Assert.Equal("ConsultarPreferenciaSidebar",metadata.GetProperty("Operation").GetString());
        Assert.True(metadata.GetProperty("EngineErrorCode").GetInt32()>0);
        foreach(var privado in new[]{"SELECT","ra_usuario_preferencia_sidebar","test;","password","stack"})
            Assert.DoesNotContain(privado,cuerpo.GetRawText());
    }

    [Fact]
    public async Task TransicionesUtcResetYReinicioRecuperanEstadoConfirmado()
    {
        JsonElement creada;
        await using(var host=await IniciarHostAsync())
        {
            using var cliente=PreferenciaSidebarHttpProductionTests.Cliente(host);
            creada=await GuardarAsync(cliente,0);
            Assert.Equal(creada.GetRawText(),(await GuardarAsync(cliente,1)).GetRawText());
            var restablecida=await GuardarAsync(cliente,1,"blue","none");
            Assert.Equal(2,restablecida.GetProperty("revision").GetInt32());
            await PreferenciaSidebarHttpProductionTests.VerificarErrorAsync(await cliente.PutAsync(PreferenciaSidebarHttpProductionTests.Ruta,
                new StringContent("{\"sidebarColor\":\"blue\",\"sidebarPattern\":\"none\",\"expectedRevision\":1}",Encoding.UTF8,"application/json")),409,"SIDEBAR_PREFERENCE_CONFLICT");
        }
        await using(var host=await IniciarHostAsync())
        {
            using var cliente=PreferenciaSidebarHttpProductionTests.Cliente(host);
            using var respuesta=await cliente.GetAsync(PreferenciaSidebarHttpProductionTests.Ruta);
            Assert.Equal(200,(int)respuesta.StatusCode);
            using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var datos=json.RootElement.GetProperty("data");
            Assert.Equal(2,datos.GetProperty("revision").GetInt32());
            Assert.Equal("blue",datos.GetProperty("sidebarColor").GetString());
            Assert.EndsWith("Z",datos.GetProperty("updatedAt").GetString());
            using var conexion=await _fabrica.GetOpenConnectionAsync();
            var fila=(await conexion.QueryAsync("SELECT * FROM ra_usuario_preferencia_sidebar WHERE usuario_gestion_id=100")).Single();
            Assert.Equal(DateTime.Parse(creada.GetProperty("updatedAt").GetString()!,null,System.Globalization.DateTimeStyles.AdjustToUniversal),(DateTime)fila.created_at);
            Assert.Equal(DateTime.Parse(datos.GetProperty("updatedAt").GetString()!,null,System.Globalization.DateTimeStyles.AdjustToUniversal),(DateTime)fila.updated_at);
            await conexion.ExecuteAsync("UPDATE ra_usuario_preferencia_sidebar SET revision=2147483647 WHERE usuario_gestion_id=100");
            Assert.Equal(int.MaxValue,(await GuardarAsync(cliente,int.MaxValue,"blue","none")).GetProperty("revision").GetInt32());
            var limite=await PreferenciaSidebarHttpProductionTests.VerificarErrorAsync(await cliente.PutAsync(PreferenciaSidebarHttpProductionTests.Ruta,
                new StringContent("{\"sidebarColor\":\"gray\",\"sidebarPattern\":\"nature\",\"expectedRevision\":2147483647}",Encoding.UTF8,"application/json")),409,"SIDEBAR_PREFERENCE_CONFLICT");
            Assert.Contains("máximo",limite.GetProperty("errors")[0].GetProperty("UserMessage").GetString());
        }
    }
}

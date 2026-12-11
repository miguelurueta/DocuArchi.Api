using System.Text.Json;
using Dapper;
using MySql.Data.MySqlClient;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

[Collection("SCRUM504_FIXTURE")]
public sealed class RbacMetadatosMysqlTests
{
    private static async Task<T> SqlAsync<T>(string sql,object? parametros=null)
    {await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();return (await c.ExecuteScalarAsync<T>(sql,parametros))!;}

    private sealed class EstadoPerfil
    {
        public string Nombre { get; set; }="";
        public string? Descripcion { get; set; }
        public bool Activo { get; set; }
        public DateTime? ActualizadoEn { get; set; }
        public uint? ActualizadoPor { get; set; }
    }
    private static async Task<string> LeerEstadoPerfilAsync(uint id)
    {
        await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();
        return JsonSerializer.Serialize(await c.QuerySingleAsync<EstadoPerfil>("SELECT nombre AS Nombre,descripcion AS Descripcion,activo AS Activo,actualizado_en AS ActualizadoEn,actualizado_por AS ActualizadoPor FROM adm_perfil WHERE id_perfil=@id",new{id}));
    }
    private static async Task EjecutarAsync(string sql,object parametros)
    {await using var c=new MySqlConnection(RbacMysqlFixtureTests.Conexion);await c.OpenAsync();await c.ExecuteAsync(sql,parametros);}

    [RbacFixtureFact]
    public async Task Nombre_descripcion_y_null_obsoletos_rechazan_sin_cambios_y_el_noop_conserva_replay()
    {
        var codigo="METADATOS505_"+Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();uint id=0;
        await using var host=await RbacHttpProductionTests.IniciarAsync(usarFixtureReal:true);
        using var cliente=RbacHttpProductionTests.Cliente(host,RbacGestionPerfilesTests.Capacidades);
        try{
            var creado=await RbacGestionPerfilesTests.EnviarAsync(cliente,"POST","/perfiles",new{Codigo=codigo,Nombre="Nombre vigente privado",Descripcion=(string?)null,Motivo="Prueba de concurrencia",EstadoEsperado="ausente"},Guid.NewGuid().ToString("D"));
            Assert.Equal(201,(int)creado.StatusCode);id=await SqlAsync<uint>("SELECT id_perfil FROM adm_perfil WHERE codigo=@codigo",new{codigo});
            var antes=await LeerEstadoPerfilAsync(id);
            foreach(var expectativa in new[]{new{Nombre="Nombre anterior privado",Descripcion=(string?)null},new{Nombre="Nombre vigente privado",Descripcion=(string?)""},new{Nombre="NOMBRE VIGENTE PRIVADO",Descripcion=(string?)null}}){
                var r=await RbacGestionPerfilesTests.EnviarAsync(cliente,"PATCH","/perfiles/"+codigo,new{Nombre="No debe persistirse",Descripcion="No debe persistirse",NombreEsperado=expectativa.Nombre,DescripcionEsperada=expectativa.Descripcion,Motivo="Revision obsoleta",EstadoEsperado="inactivo"},Guid.NewGuid().ToString("D"));
                Assert.Equal(409,(int)r.StatusCode);using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync());
                Assert.Equal(RbacMetadatosYOpenApiTests.MensajeMetadatos,json.RootElement.GetProperty("errors")[0].GetProperty("UserMessage").GetString());
                Assert.Equal("RBAC_METADATOS_ESPERADOS_DESACTUALIZADOS",json.RootElement.GetProperty("meta").GetProperty("Metadata").GetProperty("TechnicalCode").GetString());
                Assert.Equal(antes,await LeerEstadoPerfilAsync(id));
                Assert.Equal(1,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@id",new{id}));
            }
            var key=Guid.NewGuid().ToString("D");var cuerpo=new{Nombre="Nombre vigente privado",Descripcion=(string?)null,NombreEsperado="Nombre vigente privado",DescripcionEsperada=(string?)null,Motivo="Noop valido",EstadoEsperado="inactivo"};
            foreach(var reproducido in new[]{false,true}){
                var r=await RbacGestionPerfilesTests.EnviarAsync(cliente,"PATCH","/perfiles/"+codigo,cuerpo,key);Assert.Equal(200,(int)r.StatusCode);
                using var json=JsonDocument.Parse(await r.Content.ReadAsStringAsync());var data=json.RootElement.GetProperty("data");Assert.False(data.GetProperty("CambioAplicado").GetBoolean());Assert.Equal(reproducido,data.GetProperty("Reproducido").GetBoolean());
                Assert.Equal(2,await SqlAsync<int>("SELECT COUNT(*) FROM adm_rbac_gestion_evento WHERE id_perfil=@id",new{id}));
            }
        }finally{if(id!=0){await EjecutarAsync("DELETE FROM adm_rbac_gestion_evento WHERE id_perfil=@id",new{id});await EjecutarAsync("DELETE FROM adm_perfil WHERE id_perfil=@id",new{id});}}
    }
}

using System.Security.Claims;
using DocuArchi.Api.Infrastructure.DependencyInjection;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace DocuArchi.Api.Tests.Administracion;

public sealed class RbacSeguridadTests
{
    internal static ClaimsPrincipal Principal(string alias = "gestion", string usuario = "141", string uid = "141", string empresa = "1") =>
        new(new ClaimsIdentity([new("usuarioid", usuario), new("uid", uid), new("emp", empresa), new("mod", "7"),
            new("modName", "Gestión"), new("defaulalias", alias), new("perm", RbacCapacidades.Consultar)], "fixture"));

    internal static RbacAdministracionOpciones Opciones() => new() { Ambitos = [new() {
        EmpresaId = 1, ModuloId = 7, ModuloNombre = "Gestión", Alias = "gestion", AislamientoVerificado = true }] };

    private static RbacAdministracionContextoResolver Resolver(RbacAdministracionOpciones opciones)
    {
        var fabrica = new Mock<IDbConnectionFactory>();
        fabrica.Setup(f => f.GetAvailableAliases()).Returns(["gestion", "otra"]);
        return new(Options.Create(opciones), fabrica.Object);
    }

    [Fact] public void Acredita_gestion_y_alias_configurados() => Assert.Equal(new(141u, 1, 7, "gestion"), Resolver(Opciones()).ResolverContextoAcreditadoAdministracionRbac(Principal()));

    [Theory]
    [InlineData("otra", "141", "141", "1")]
    [InlineData("gestion", "141", "142", "1")]
    [InlineData("gestion", "0", "0", "1")]
    [InlineData("gestion", "141", "141", "2")]
    [InlineData("gestion", "4294967296", "4294967296", "1")]
    public void Rechaza_alias_ids_o_empresa_incoherentes(string alias, string usuario, string uid, string empresa)
        => Assert.Equal("RBAC_OPERACION_NO_AUTORIZADA", Assert.Throws<RbacAdministracionException>(
            () => Resolver(Opciones()).ResolverContextoAcreditadoAdministracionRbac(Principal(alias, usuario, uid, empresa))).Codigo);

    [Fact] public void Rechaza_claim_duplicado_y_recovery_token()
    {
        foreach (var claim in new[] { new Claim("uid", "141"), new Claim("pur", "RECOVERY") }) {
            var principal = Principal(); ((ClaimsIdentity)principal.Identity!).AddClaim(claim);
            Assert.Throws<RbacAdministracionException>(() => Resolver(Opciones()).ResolverContextoAcreditadoAdministracionRbac(principal));
        }
    }

    [Fact] public void Ausencia_o_aislamiento_no_acreditado_no_conceden_acceso()
    {
        Assert.Equal("RBAC_DEPENDENCIA_NO_DISPONIBLE", Assert.Throws<RbacAdministracionException>(() => Resolver(new()).ResolverContextoAcreditadoAdministracionRbac(Principal())).Codigo);
        var opciones = Opciones(); opciones.Ambitos[0].AislamientoVerificado = false;
        Assert.Throws<RbacAdministracionException>(() => Resolver(opciones).ResolverContextoAcreditadoAdministracionRbac(Principal()));
        opciones = Opciones(); opciones.Ambitos.Add(new() { Alias = "gestion", EmpresaId = 2, ModuloId = 7, ModuloNombre = "Gestión", AislamientoVerificado = true });
        Assert.Throws<RbacAdministracionException>(() => Resolver(opciones).ResolverContextoAcreditadoAdministracionRbac(Principal()));
    }

    [Fact] public void Permite_delegar_negocio_sin_exigir_que_actor_lo_posea()
        => new RbacDelegacionGuardas().ValidarDelegacionPerfilAUsuarioRbac(141, 142, "OPERADOR", ["ADM_MENU_VER"]);

    [Theory]
    [InlineData("ADMIN_SEGURIDAD_RBAC", false, "ADM_MENU_VER")]
    [InlineData("OPERADOR", true, "ADM_MENU_VER")]
    [InlineData("OPERADOR", false, "ADM_RBAC_CONSULTAR")]
    [InlineData("OPERADOR", false, "gd.read")]
    public void Deniega_perfiles_propios_reservados_y_autoridad_delegada(string perfil, bool propio, string permiso)
        => Assert.Throws<RbacAdministracionException>(() => new RbacDelegacionGuardas().ValidarDelegacionCambioPerfilRbac(perfil, propio, [permiso]));

    [Fact] public void Deniega_autoasignacion() => Assert.Throws<RbacAdministracionException>(
        () => new RbacDelegacionGuardas().ValidarDelegacionPerfilAUsuarioRbac(141, 141, "OPERADOR", ["ADM_MENU_VER"]));

    [Fact] public async Task Di_registra_nueve_politicas_y_conserva_lector_interno()
    {
        var servicios = new ServiceCollection(); servicios.AddLogging();
        servicios.AddAdministracion(new ConfigurationBuilder().Build());
        await using var provider = servicios.BuildServiceProvider();
        var politicas = provider.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider>();
        foreach (var capacidad in RbacCapacidades.Todas) Assert.NotNull(await politicas.GetPolicyAsync(capacidad));
        Assert.Contains(servicios, d => d.ServiceType == typeof(IRbacPermissionService));
        Assert.NotNull(provider.GetRequiredService<AutoMapper.IMapper>());
    }
}

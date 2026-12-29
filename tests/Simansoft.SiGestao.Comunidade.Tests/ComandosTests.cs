using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Api;
using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Comunidade.Tests;

public class ComandosTests(ContentoresSgbd contentores)
{
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_MigrarBaseVazia_AplicaTodas(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["migrar", $"--Sgbd={sgbd}", $"--ConnectionStrings:SiGestao={cadeia}"], TextReader.Null, saida, erro);

        Assert.True(codigo == 0, erro.ToString());
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<ComunidadeDbContext>(), cadeia);
        await using var contexto = new ComunidadeDbContext(opcoes.Options, new EmpresaActual(), new ContextoAuditoria(TimeProvider.System));
        var migracoes = await contexto.Database.GetAppliedMigrationsAsync(ct);
        using var desenho = new ComunidadeDesignTimeFactory().CreateDbContext([sgbd]);
        Assert.Equal(desenho.Database.GetMigrations(), migracoes);
        Assert.Contains(migracoes, m => m.EndsWith("_FusoEmpresa", StringComparison.Ordinal));
        Assert.Contains(migracoes, m => m.EndsWith("_Numeracao", StringComparison.Ordinal));
        Assert.Equal(0, await contexto.Set<Empresa>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Serie>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<ContadorSerie>().CountAsync(ct));
        Assert.Contains(migracoes, m => m.EndsWith("_Identidade", StringComparison.Ordinal));
        Assert.Equal(0, await contexto.Set<Utilizador>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Perfil>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<PerfilPermissao>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Acesso>().CountAsync(ct));
        Assert.Contains(migracoes, m => m.EndsWith("_AutoRegisto", StringComparison.Ordinal));
        Assert.Equal(0, await contexto.Set<Convite>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Utilizador>().CountAsync(u => u.EmailConfirmado, ct));
        Assert.Equal("date", await TipoDaColunaAsync(contexto, "ContadorSerie", "UltimaData", ct));
        Assert.Contains(migracoes, m => m.EndsWith("_FormasEntrada", StringComparison.Ordinal));
        Assert.Equal(0, await contexto.Set<ChaveAcesso>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<LoginExterno>().CountAsync(ct));
        Assert.Equal(sgbd == ContentoresSgbd.PostgreSql ? "bytea" : "varbinary", await TipoDaColunaAsync(contexto, "LoginExterno", "ChaveFornecedor", ct));
        Assert.Contains(migracoes, m => m.EndsWith("_Auditoria", StringComparison.Ordinal));
        Assert.Equal(0, await contexto.Set<RegistoAuditoria>().IgnoreQueryFilters().AsNoTracking().CountAsync(ct));
    }

    private static async Task<string?> TipoDaColunaAsync(DbContext contexto, string tabela, string coluna, CancellationToken ct)
    {
        var ligacao = contexto.Database.GetDbConnection();
        await ligacao.OpenAsync(ct);
        try
        {
            await using var comando = ligacao.CreateCommand();
            comando.CommandText = "SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = '" + tabela + "' AND COLUMN_NAME = '" + coluna + "'";
            return (string?)await comando.ExecuteScalarAsync(ct);
        }
        finally
        {
            await ligacao.CloseAsync();
        }
    }

    [Fact]
    public void RegistarServicos_Host_ResolveNumeradorETimeProvider()
    {
        var servicos = new ServiceCollection();

        Comandos.RegistarServicos(servicos, Sgbd.PostgreSql, "Host=ficticio;Database=x");

        using var fornecedor = servicos.BuildServiceProvider(validateScopes: true);
        using var ambito1 = fornecedor.CreateScope();
        using var ambito2 = fornecedor.CreateScope();
        Assert.Same(TimeProvider.System, ambito1.ServiceProvider.GetRequiredService<TimeProvider>());
        var numerador = ambito1.ServiceProvider.GetRequiredService<Numerador>();
        Assert.Same(numerador, ambito1.ServiceProvider.GetRequiredService<Numerador>());
        Assert.NotSame(numerador, ambito2.ServiceProvider.GetRequiredService<Numerador>());
    }

    [Fact]
    public async Task ConstruirHost_ValidacaoDeAmbitos_ResolveServicosDoApi()
    {
        var construtor = WebApplication.CreateBuilder();
        construtor.Host.UseDefaultServiceProvider(o =>
        {
            o.ValidateScopes = true;
            o.ValidateOnBuild = true;
        });

        await using var aplicacao = Comandos.ConstruirHost(construtor, Sgbd.PostgreSql, "Host=ficticio;Database=x");

        using var ambito = aplicacao.Services.CreateScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<SiGestaoDbContext>();
        Assert.Same(ambito.ServiceProvider.GetRequiredService<ComunidadeDbContext>(), contexto);
        Assert.NotNull(ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>());
        Assert.NotNull(ambito.ServiceProvider.GetRequiredService<AcessoActual>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProteccaoDados_PorPasta_TokenValeNoOutroHostSoComAMesmaPasta(bool mesmaPasta)
    {
        var raiz = Path.Combine(Path.GetTempPath(), "sigestao-dp-" + Guid.NewGuid().ToString("N"));
        var pastaA = Path.Combine(raiz, "chavesA");
        var pastaB = mesmaPasta ? pastaA : Path.Combine(raiz, "chavesB");
        try
        {
            await using var a = await HostComunidade.CriarAsync(
                new Dictionary<string, string?> { ["ProteccaoDados:Pasta"] = pastaA }, contentRootPath: Directory.CreateDirectory(Path.Combine(raiz, "a")).FullName);
            await using var b = await HostComunidade.CriarAsync(
                new Dictionary<string, string?> { ["ProteccaoDados:Pasta"] = pastaB }, contentRootPath: Directory.CreateDirectory(Path.Combine(raiz, "b")).FullName);
            var bilhete = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim("a", "b")], "x")), IdentityConstants.BearerScheme);

            var protegido = a.ProtectorBearer.Protect(bilhete);
            var desprotegido = b.ProtectorBearer.Unprotect(protegido);

            Assert.NotEmpty(Directory.GetFiles(pastaA, "key-*.xml"));
            if (mesmaPasta)
            {
                Assert.NotNull(desprotegido);
            }
            else
            {
                Assert.Null(desprotegido);
            }
        }
        finally
        {
            if (Directory.Exists(raiz))
            {
                Directory.Delete(raiz, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProteccaoDados_PorNomeDaAplicacao_TokenValeNoOutroHostSoComOMesmoNome(bool mesmoNome)
    {
        var raiz = Path.Combine(Path.GetTempPath(), "sigestao-dp-" + Guid.NewGuid().ToString("N"));
        var pasta = Path.Combine(raiz, "chaves");
        try
        {
            await using var a = await HostComunidade.CriarAsync(
                new Dictionary<string, string?> { ["ProteccaoDados:Pasta"] = pasta, ["ProteccaoDados:Aplicacao"] = "AplicacaoA" },
                contentRootPath: Directory.CreateDirectory(Path.Combine(raiz, "a")).FullName);
            await using var b = await HostComunidade.CriarAsync(
                new Dictionary<string, string?> { ["ProteccaoDados:Pasta"] = pasta, ["ProteccaoDados:Aplicacao"] = mesmoNome ? "AplicacaoA" : "AplicacaoB" },
                contentRootPath: Directory.CreateDirectory(Path.Combine(raiz, "b")).FullName);
            var bilhete = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim("a", "b")], "x")), IdentityConstants.BearerScheme);

            var desprotegido = b.ProtectorBearer.Unprotect(a.ProtectorBearer.Protect(bilhete));

            Assert.Equal(mesmoNome, desprotegido is not null);
        }
        finally
        {
            if (Directory.Exists(raiz))
            {
                Directory.Delete(raiz, recursive: true);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task HostComunidade_UtilizadorGravadoDepoisDeMigrar_EntraEObtemEu(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var codigo = await Comandos.ExecutarAsync(["migrar", $"--Sgbd={sgbd}", $"--ConnectionStrings:SiGestao={cadeia}"], TextReader.Null, saida, erro);
        Assert.True(codigo == 0, erro.ToString());
        await using var host = await HostComunidade.CriarAsync(sgbd: sgbd, cadeiaLigacao: cadeia);
        const string palavraPasse = "palavra-passe-de-teste";
        var email = $"{Guid.NewGuid():N}@exemplo.test";
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var criado = await gestor.CreateAsync(new Utilizador("Utilizador de teste", email), palavraPasse);
            Assert.True(criado.Succeeded, string.Join(';', criado.Errors.Select(e => e.Code)));
        }

        using var entrada = await host.Cliente.PostAsync(
            new Uri("/v1/seguranca/autenticacao/entrar", UriKind.Relative),
            JsonContent.Create(new PedidoEntrar(email, palavraPasse), SiGestaoJsonContext.Default.PedidoEntrar),
            ct);
        Assert.Equal(200, (int)entrada.StatusCode);
        using var tokens = System.Text.Json.JsonDocument.Parse(await entrada.Content.ReadAsStringAsync(ct));
        var acesso = tokens.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrEmpty(acesso));
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("refreshToken").GetString()));

        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/v1/seguranca/eu");
        pedido.Headers.Authorization = new("Bearer", acesso);
        using var eu = await host.Cliente.SendAsync(pedido, ct);

        Assert.Equal(200, (int)eu.StatusCode);
        using var corpo = System.Text.Json.JsonDocument.Parse(await eu.Content.ReadAsStringAsync(ct));
        Assert.Equal(email, corpo.RootElement.GetProperty("email").GetString());
    }

    [Theory]
    [InlineData("10.0.0.1", "10.0.0.1", "203.0.113.9")]
    [InlineData("10.0.0.1", "192.0.2.5", "192.0.2.5")]
    [InlineData(null, "127.0.0.1", "127.0.0.1")]
    public async Task ConstruirHost_ProxiesConfiaveis_IpDoForwardedFor(string? proxy, string origem, string esperado)
    {
        var configuracao = proxy is null ? null : new Dictionary<string, string?> { ["ProxiesConfiaveis:0"] = proxy };
        await using var host = await HostComunidade.CriarAsync(
            configuracao,
            mapearExtra: a => a.MapGet("/teste/ip", (HttpContext c) => c.Connection.RemoteIpAddress?.ToString()).AllowAnonymous());

        var contexto = await host.Servidor.SendAsync(c =>
        {
            c.Request.Method = "GET";
            c.Request.Path = "/teste/ip";
            c.Connection.RemoteIpAddress = IPAddress.Parse(origem);
            c.Request.Headers["X-Forwarded-For"] = "203.0.113.9";
        }, TestContext.Current.CancellationToken);

        using var leitor = new StreamReader(contexto.Response.Body);
        Assert.Equal(esperado, await leitor.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("10.0.0.1", "10.0.0.1", "203.0.113.9")]
    [InlineData("10.0.0.1", "192.0.2.5", "192.0.2.5")]
    [InlineData(null, "10.0.0.1", "10.0.0.1")]
    public async Task ConstruirHost_ProxiesConfiaveis_IpNaAuditoria(string? proxy, string origem, string esperado)
    {
        var configuracao = proxy is null ? null : new Dictionary<string, string?> { ["ProxiesConfiaveis:0"] = proxy };
        await using var host = await HostComunidade.CriarAsync(
            configuracao,
            mapearExtra: a => a.MapGet("/teste/auditoria", (HttpContext c) =>
            {
                var auditoria = c.RequestServices.GetRequiredService<ContextoAuditoria>();
                return $"{auditoria.Origem}|{auditoria.AutorId}|{auditoria.Ip}";
            }).AllowAnonymous());

        var contexto = await host.Servidor.SendAsync(c =>
        {
            c.Request.Method = "GET";
            c.Request.Path = "/teste/auditoria";
            c.Connection.RemoteIpAddress = IPAddress.Parse(origem);
            c.Request.Headers["X-Forwarded-For"] = "203.0.113.9";
        }, TestContext.Current.CancellationToken);

        using var leitor = new StreamReader(contexto.Response.Body);
        Assert.Equal($"Api||{esperado}", await leitor.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("127.1")]
    [InlineData("2130706433")]
    public async Task ConstruirHost_ProxyInvalido_Lanca(string proxy)
    {
        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            HostComunidade.CriarAsync(new Dictionary<string, string?> { ["ProxiesConfiaveis:0"] = proxy }));

        Assert.Contains("ProxiesConfiaveis:0", excepcao.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecutarAsync_SgbdInvalido_SaiComErro()
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["migrar", "--Sgbd=Oracle", "--ConnectionStrings:SiGestao=Server=x"], TextReader.Null, saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("PostgreSql", erro.ToString());
        Assert.Contains("SqlServer", erro.ToString());
    }

    [Fact]
    public async Task ExecutarAsync_ComandoDesconhecido_SaiComErro()
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(["migarr"], TextReader.Null, saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("migrar", erro.ToString());
        Assert.Contains("semear", erro.ToString());
        Assert.Contains("criar-administrador", erro.ToString());
    }

    [Fact]
    public async Task ExecutarAsync_SemCadeiaLigacao_SaiComErro()
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["migrar", "--Sgbd=PostgreSql", "--ConnectionStrings:SiGestao="], TextReader.Null, saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("ConnectionStrings:SiGestao", erro.ToString());
    }
}

using System.Net;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Tests;

public class SiGestaoExtensionsTests
{
    private static readonly IdentityErrorDescriber Base = new();

    // Um nome por método público do IdentityErrorDescriber do .NET 11 (lista explícita, sem reflexão).
    public static TheoryData<string> Metodos =>
    [
        nameof(IdentityErrorDescriber.DefaultError),
        nameof(IdentityErrorDescriber.ConcurrencyFailure),
        nameof(IdentityErrorDescriber.PasswordMismatch),
        nameof(IdentityErrorDescriber.InvalidToken),
        nameof(IdentityErrorDescriber.RecoveryCodeRedemptionFailed),
        nameof(IdentityErrorDescriber.LoginAlreadyAssociated),
        nameof(IdentityErrorDescriber.InvalidUserName),
        nameof(IdentityErrorDescriber.InvalidEmail),
        nameof(IdentityErrorDescriber.DuplicateUserName),
        nameof(IdentityErrorDescriber.DuplicateEmail),
        nameof(IdentityErrorDescriber.InvalidRoleName),
        nameof(IdentityErrorDescriber.DuplicateRoleName),
        nameof(IdentityErrorDescriber.UserAlreadyHasPassword),
        nameof(IdentityErrorDescriber.UserLockoutNotEnabled),
        nameof(IdentityErrorDescriber.UserAlreadyInRole),
        nameof(IdentityErrorDescriber.UserNotInRole),
        nameof(IdentityErrorDescriber.PasswordTooShort),
        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars),
        nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric),
        nameof(IdentityErrorDescriber.PasswordRequiresDigit),
        nameof(IdentityErrorDescriber.PasswordRequiresLower),
        nameof(IdentityErrorDescriber.PasswordRequiresUpper),
    ];

    private static IdentityError Chamar(IdentityErrorDescriber descritor, string metodo) => metodo switch
    {
        nameof(IdentityErrorDescriber.DefaultError) => descritor.DefaultError(),
        nameof(IdentityErrorDescriber.ConcurrencyFailure) => descritor.ConcurrencyFailure(),
        nameof(IdentityErrorDescriber.PasswordMismatch) => descritor.PasswordMismatch(),
        nameof(IdentityErrorDescriber.InvalidToken) => descritor.InvalidToken(),
        nameof(IdentityErrorDescriber.RecoveryCodeRedemptionFailed) => descritor.RecoveryCodeRedemptionFailed(),
        nameof(IdentityErrorDescriber.LoginAlreadyAssociated) => descritor.LoginAlreadyAssociated(),
        nameof(IdentityErrorDescriber.InvalidUserName) => descritor.InvalidUserName("ana"),
        nameof(IdentityErrorDescriber.InvalidEmail) => descritor.InvalidEmail("ana"),
        nameof(IdentityErrorDescriber.DuplicateUserName) => descritor.DuplicateUserName("ana"),
        nameof(IdentityErrorDescriber.DuplicateEmail) => descritor.DuplicateEmail("ana"),
        nameof(IdentityErrorDescriber.InvalidRoleName) => descritor.InvalidRoleName("papel"),
        nameof(IdentityErrorDescriber.DuplicateRoleName) => descritor.DuplicateRoleName("papel"),
        nameof(IdentityErrorDescriber.UserAlreadyHasPassword) => descritor.UserAlreadyHasPassword(),
        nameof(IdentityErrorDescriber.UserLockoutNotEnabled) => descritor.UserLockoutNotEnabled(),
        nameof(IdentityErrorDescriber.UserAlreadyInRole) => descritor.UserAlreadyInRole("papel"),
        nameof(IdentityErrorDescriber.UserNotInRole) => descritor.UserNotInRole("papel"),
        nameof(IdentityErrorDescriber.PasswordTooShort) => descritor.PasswordTooShort(12),
        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => descritor.PasswordRequiresUniqueChars(1),
        nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric) => descritor.PasswordRequiresNonAlphanumeric(),
        nameof(IdentityErrorDescriber.PasswordRequiresDigit) => descritor.PasswordRequiresDigit(),
        nameof(IdentityErrorDescriber.PasswordRequiresLower) => descritor.PasswordRequiresLower(),
        nameof(IdentityErrorDescriber.PasswordRequiresUpper) => descritor.PasswordRequiresUpper(),
        _ => throw new ArgumentOutOfRangeException(nameof(metodo), metodo, "Método desconhecido."),
    };

    [Fact]
    public void AddSiGestao_ContextoDaDistro_ResolveComoSiGestaoDbContextNoMesmoAmbito()
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        // O AddOpenApi do AddSiGestao precisa do ambiente, que num host real já está registado.
        servicos.AddSingleton<IHostEnvironment>(new HostingEnvironment { ApplicationName = "Testes", ContentRootPath = AppContext.BaseDirectory });
        servicos.AddScoped<EmpresaActual>();
        servicos.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        servicos.AddSiGestao<ContextoApiTeste>();

        using var fornecedor = servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var primeiro = fornecedor.CreateScope();
        using var segundo = fornecedor.CreateScope();

        var base1 = primeiro.ServiceProvider.GetRequiredService<SiGestaoDbContext>();
        var concreto1 = primeiro.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var base2 = segundo.ServiceProvider.GetRequiredService<SiGestaoDbContext>();
        Assert.Same(concreto1, base1);
        Assert.NotSame(base1, base2);
        Assert.NotNull(primeiro.ServiceProvider.GetRequiredService<UserManager<Utilizador>>());
        Assert.NotNull(primeiro.ServiceProvider.GetRequiredService<SignInManager<Utilizador>>());
    }

    [Fact]
    public void AddSiGestao_ContextoAuditoria_UmPorAmbito()
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSiGestao<ContextoApiTeste>();
        using var fornecedor = servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var primeiro = fornecedor.CreateScope();
        using var segundo = fornecedor.CreateScope();

        var contexto1 = primeiro.ServiceProvider.GetRequiredService<ContextoAuditoria>();
        var contexto2 = segundo.ServiceProvider.GetRequiredService<ContextoAuditoria>();

        Assert.Same(contexto1, primeiro.ServiceProvider.GetRequiredService<ContextoAuditoria>());
        Assert.NotSame(contexto1, contexto2);
        Assert.NotEqual(contexto1.Correlacao, contexto2.Correlacao);
    }

    [Theory]
    [InlineData(RegistoPermissoes.Sem)]
    [InlineData(RegistoPermissoes.Antes)]
    [InlineData(RegistoPermissoes.Depois)]
    public void AddSiGestao_ComOuSemAddPermissoes_RegistaOCatalogo(RegistoPermissoes registo)
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSingleton<IHostEnvironment>(new HostingEnvironment { ApplicationName = "Testes", ContentRootPath = AppContext.BaseDirectory });
        servicos.AddScoped<EmpresaActual>();
        servicos.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        var modulo = new Permissao("Teste.Ler", "Ler os dados de teste");
        if (registo == RegistoPermissoes.Antes)
        {
            servicos.AddPermissoes(modulo);
        }

        servicos.AddSiGestao<ContextoApiTeste>();
        if (registo == RegistoPermissoes.Depois)
        {
            servicos.AddPermissoes(modulo);
        }

        using var fornecedor = servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var catalogo = Assert.Single(fornecedor.GetServices<CatalogoPermissoes>());

        string[] base4 = ["Empresa.Alterar", "Perfis.Gerir", "Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse"];
        Assert.Equal(registo == RegistoPermissoes.Sem ? base4 : [.. base4, "Teste.Ler"], catalogo.Todas.Select(p => p.Codigo));
    }

    public enum RegistoPermissoes
    {
        Sem,
        Antes,
        Depois,
    }

    [Fact]
    public void ClienteExternos_TimeoutELimite_10SegundosE256KiB()
    {
        // Sem handler de prova: lê-se só a configuração do cliente nomeado que o AddSiGestao regista.
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSiGestao<ContextoApiTeste>();
        using var fornecedor = servicos.BuildServiceProvider();

        using var cliente = fornecedor.GetRequiredService<IHttpClientFactory>().CreateClient(Simansoft.SiGestao.Api.Externos.ValidadorTokensExternos.NomeCliente);

        Assert.Equal(TimeSpan.FromSeconds(10), cliente.Timeout);
        Assert.Equal(262_144, cliente.MaxResponseContentBufferSize);
    }

    [Theory]
    [MemberData(nameof(Metodos))]
    public void DescritorErros_CadaErro_MensagemEmPortuguesComCodigoOriginal(string metodo)
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSiGestao<ContextoApiTeste>();
        using var fornecedor = servicos.BuildServiceProvider();
        using var ambito = fornecedor.CreateScope();
        var descritor = ambito.ServiceProvider.GetRequiredService<IdentityErrorDescriber>();

        var erro = Chamar(descritor, metodo);
        var original = Chamar(Base, metodo);

        Assert.Equal(original.Code, erro.Code);
        Assert.False(string.IsNullOrWhiteSpace(erro.Description));
        Assert.NotEqual(original.Description, erro.Description);
    }

    [Theory]
    [InlineData("")]
    [InlineData("semponto")]
    [InlineData("a.B")]
    public async Task ExigePermissao_CodigoInvalido_LancaArgumentException(string codigo)
    {
        await using var aplicacao = WebApplication.CreateSlimBuilder().Build();
        var endpoint = aplicacao.MapGet("/x", () => "ok");

        Assert.Throws<ArgumentException>(() => endpoint.ExigePermissao(codigo));
    }

    [Fact]
    public async Task MapSiGestao_FormaEntradaInvalida_LancaInvalidOperationException()
    {
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Identidade:Passkeys:Origens:0"] = "https://app.exemplo.co.mz" });
        construtor.Services.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        construtor.Services.AddSiGestao<ContextoApiTeste>();
        await using var aplicacao = construtor.Build();
        aplicacao.UseSiGestao();

        var excepcao = Assert.Throws<InvalidOperationException>(() => aplicacao.MapSiGestao());

        Assert.Contains("Identidade:Passkeys", excepcao.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MapSiGestao_SemUseSiGestao_LancaInvalidOperationException()
    {
        await using var aplicacao = WebApplication.CreateSlimBuilder().Build();

        var excepcao = Assert.Throws<InvalidOperationException>(() => aplicacao.MapSiGestao());

        Assert.Equal("Chame UseSiGestao() antes de MapSiGestao().", excepcao.Message);
    }

    [Fact]
    public async Task MapSiGestao_GrupoSemUseSiGestao_LancaInvalidOperationException()
    {
        await using var aplicacao = WebApplication.CreateSlimBuilder().Build();

        var excepcao = Assert.Throws<InvalidOperationException>(() => aplicacao.MapGroup(string.Empty).MapSiGestao());

        Assert.Equal("Chame UseSiGestao() antes de MapSiGestao().", excepcao.Message);
    }

    [Fact]
    public async Task Exigencias_SemUseSiGestao_Responde403()
    {
        var ct = TestContext.Current.CancellationToken;
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Services.AddAuthentication(EsquemaTeste.Nome).AddScheme<AuthenticationSchemeOptions, EsquemaTeste>(EsquemaTeste.Nome, null);
        construtor.Services.AddAuthorization();
        await using var aplicacao = construtor.Build();
        aplicacao.MapGet("/fora", () => "ok").ExigePermissao("Teste.Ler");
        await aplicacao.StartAsync(ct);
        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/fora");
        pedido.Headers.Add(EsquemaTeste.Cabecalho, "1");

        using var resposta = await aplicacao.GetTestClient().SendAsync(pedido, ct);

        Assert.Equal(403, (int)resposta.StatusCode);
    }

    [Fact]
    public async Task Exigencias_AnonimasSemUseSiGestao_LancaInvalidOperationException()
    {
        var ct = TestContext.Current.CancellationToken;
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Services.AddAuthentication(EsquemaTeste.Nome).AddScheme<AuthenticationSchemeOptions, EsquemaTeste>(EsquemaTeste.Nome, null);
        construtor.Services.AddAuthorization();
        await using var aplicacao = construtor.Build();
        aplicacao.MapGroup("/publico").AllowAnonymous().MapGet("/fora", () => "ok").ExigePermissao("Teste.Ler");

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await aplicacao.StartAsync(ct);
            using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/publico/fora", UriKind.Relative), ct);
        });

        Assert.Contains("está marcado como anónimo", excepcao.Message);
    }

    [Fact]
    public async Task MapSiGestao_GrupoAnonimo_LancaInvalidOperationException()
    {
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.Services.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        construtor.Services.AddSiGestao<ContextoApiTeste>();
        await using var aplicacao = construtor.Build();
        aplicacao.UseSiGestao();
        aplicacao.MapGroup(string.Empty).AllowAnonymous().MapSiGestao();

        var excepcao = Assert.Throws<InvalidOperationException>(() =>
            ((IEndpointRouteBuilder)aplicacao).DataSources.SelectMany(d => d.Endpoints).ToList());

        Assert.Contains("está marcado como anónimo", excepcao.Message);
    }

    [Fact]
    public async Task MapSiGestao_PoliticaExplicitaSemToken_Responde401()
    {
        var ct = TestContext.Current.CancellationToken;
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Services.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        construtor.Services.AddSiGestao<ContextoApiTeste>();
        await using var aplicacao = construtor.Build();
        aplicacao.UseSiGestao();
        aplicacao.MapSiGestao().MapGet("/aberto", () => "ok").RequireAuthorization(p => p.RequireAssertion(_ => true));
        await aplicacao.StartAsync(ct);

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/v1/aberto", UriKind.Relative), ct);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Resposta401_SemToken_LevaWwwAuthenticateBearer()
    {
        var ct = TestContext.Current.CancellationToken;
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Services.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        construtor.Services.AddSiGestao<ContextoApiTeste>();
        await using var aplicacao = construtor.Build();
        aplicacao.UseSiGestao();
        aplicacao.MapSiGestao().MapGet("/aberto", () => "ok").RequireAuthorization(p => p.RequireAssertion(_ => true));
        await aplicacao.StartAsync(ct);

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/v1/aberto", UriKind.Relative), ct);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
        var desafio = Assert.Single(resposta.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", desafio.Scheme);
        Assert.Null(desafio.Parameter);
    }

    [Fact]
    public async Task Resposta401_EndpointComOSeuDesafio_MantemODesafio()
    {
        var ct = TestContext.Current.CancellationToken;
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Services.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        construtor.Services.AddSiGestao<ContextoApiTeste>();
        await using var aplicacao = construtor.Build();
        aplicacao.UseSiGestao();
        aplicacao.MapSiGestao().MapGet("/proprio", (Microsoft.AspNetCore.Http.HttpContext ctx) =>
        {
            ctx.Response.Headers.WWWAuthenticate = "Basic realm=\"x\"";
            return Microsoft.AspNetCore.Http.Results.StatusCode(401);
        }).AllowAnonymous();
        await aplicacao.StartAsync(ct);

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/v1/proprio", UriKind.Relative), ct);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
        var desafio = Assert.Single(resposta.Headers.WwwAuthenticate);
        Assert.Equal("Basic", desafio.Scheme);
        Assert.Equal("realm=\"x\"", desafio.Parameter);
    }

    [Fact]
    public async Task MapSiGestao_GrupoComUseSiGestao_NaoLanca()
    {
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.Services.AddAuthentication();
        construtor.Services.AddAuthorization();
        construtor.Services.AddRateLimiter(_ => { });
        await using var aplicacao = construtor.Build();
        aplicacao.UseSiGestao();

        var v1 = aplicacao.MapGroup(string.Empty).MapSiGestao();

        Assert.NotNull(v1);
    }
}

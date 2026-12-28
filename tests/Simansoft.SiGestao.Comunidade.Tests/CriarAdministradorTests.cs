using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Comunidade.Tests;

public class CriarAdministradorTests(ContentoresSgbd contentores)
{
    private const string SemBase = "--Sgbd=PostgreSql";
    private const string CadeiaSemBase = "--ConnectionStrings:SiGestao=Host=ficticio;Database=x";

    private static async Task<(int Codigo, string Saida, string Erro)> ExecutarAsync(string entrada, params string[] args)
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var codigo = await Comandos.ExecutarAsync(args, new StringReader(entrada), saida, erro);
        return (codigo, saida.ToString(), erro.ToString());
    }

    private static string[] ComBase(string sgbd, string cadeia, params string[] args) =>
        [.. args, $"--Sgbd={sgbd}", $"--ConnectionStrings:SiGestao={cadeia}"];

    private async Task<string> NovaBaseMigradaAsync(string sgbd, bool migrar, CancellationToken ct)
    {
        var cadeia = (await contentores.ObterAsync(sgbd, ct)).NovaBase();
        if (migrar)
        {
            var (codigo, _, erro) = await ExecutarAsync("", ComBase(sgbd, cadeia, "migrar"));
            Assert.True(codigo == 0, erro);
        }

        return cadeia;
    }

    private static async Task<HttpResponseMessage> EntrarAsync(HostComunidade host, string email, string palavraPasse) =>
        await host.Cliente.PostAsync(
            new Uri("/v1/seguranca/autenticacao/entrar", UriKind.Relative),
            JsonContent.Create(new PedidoEntrar(email, palavraPasse), SiGestaoJsonContext.Default.PedidoEntrar),
            TestContext.Current.CancellationToken);

    private static void NaoContem(string texto, params string[] palavrasPasse)
    {
        foreach (var palavraPasse in palavrasPasse)
        {
            Assert.DoesNotContain(palavraPasse, texto);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_CriarAdministradorBaseMigrada_EntraComoAdministrador(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var cadeia = await NovaBaseMigradaAsync(sgbd, migrar: true, ct);
        const string palavraPasse = "palavra-passe-do-admin";

        var (codigo, saida, erro) = await ExecutarAsync(
            palavraPasse + "\n", ComBase(sgbd, cadeia, "criar-administrador", "--email=admin@exemplo.test", "--nome=Administrador"));

        Assert.True(codigo == 0, erro);
        NaoContem(saida + erro, palavraPasse);
        var opcoes = (await contentores.ObterAsync(sgbd, ct)).Configurar(new DbContextOptionsBuilder<ComunidadeDbContext>(), cadeia);
        await using (var contexto = new ComunidadeDbContext(opcoes.Options, new EmpresaActual(), new ContextoAuditoria(TimeProvider.System)))
        {
            var utilizador = await contexto.Set<Utilizador>().SingleAsync(ct);
            Assert.True(utilizador.AdministradorInstalacao);
            Assert.True(utilizador.Activo);
            Assert.False(utilizador.MudarPalavraPasse);

            // Lidos antes de arrancar o host, para só haver registos do comando.
            var registos = await contexto.Set<RegistoAuditoria>().IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
            Assert.Contains(registos, r => r.Entidade == "Utilizador" && r.EntidadeId == utilizador.Id && r.Accao == "Criacao");
            Assert.All(registos, r =>
            {
                Assert.Equal("Comando", r.Origem);
                Assert.Null(r.AutorId);
                Assert.Null(r.Ip);
            });
            Assert.Single(registos.Select(r => r.Correlacao).Distinct());
        }

        await using var host = await HostComunidade.CriarAsync(sgbd: sgbd, cadeiaLigacao: cadeia);
        using var entrada = await EntrarAsync(host, "admin@exemplo.test", palavraPasse);
        Assert.Equal(200, (int)entrada.StatusCode);
        using var tokens = JsonDocument.Parse(await entrada.Content.ReadAsStringAsync(ct));
        var acesso = tokens.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrEmpty(acesso));
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("refreshToken").GetString()));
        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/v1/seguranca/eu");
        pedido.Headers.Authorization = new("Bearer", acesso);
        using var eu = await host.Cliente.SendAsync(pedido, ct);
        Assert.Equal(200, (int)eu.StatusCode);
        using var corpo = JsonDocument.Parse(await eu.Content.ReadAsStringAsync(ct));
        Assert.True(corpo.RootElement.GetProperty("administradorInstalacao").GetBoolean());
        Assert.False(corpo.RootElement.GetProperty("mudarPalavraPasse").GetBoolean());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_CriarAdministradorSegundaVez_RecusaENaoGrava(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var cadeia = await NovaBaseMigradaAsync(sgbd, migrar: true, ct);
        var (primeiro, _, erro1) = await ExecutarAsync(
            "palavra-passe-do-admin\n", ComBase(sgbd, cadeia, "criar-administrador", "--email=admin@exemplo.test", "--nome=Administrador"));
        Assert.True(primeiro == 0, erro1);

        var (codigo, saida, erro) = await ExecutarAsync(
            "outra-palavra-passe\n", ComBase(sgbd, cadeia, "criar-administrador", "--email=outro@exemplo.test", "--nome=Outro"));

        Assert.NotEqual(0, codigo);
        Assert.Contains("administrador da instalação", erro);
        NaoContem(saida + erro, "palavra-passe-do-admin", "outra-palavra-passe");
        var opcoes = (await contentores.ObterAsync(sgbd, ct)).Configurar(new DbContextOptionsBuilder<ComunidadeDbContext>(), cadeia);
        await using var contexto = new ComunidadeDbContext(opcoes.Options, new EmpresaActual(), new ContextoAuditoria(TimeProvider.System));
        Assert.Equal(1, await contexto.Set<Utilizador>().CountAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_CriarAdministradorMigracoesPendentes_Recusa(string sgbd)
    {
        var cadeia = await NovaBaseMigradaAsync(sgbd, migrar: false, TestContext.Current.CancellationToken);

        var (codigo, saida, erro) = await ExecutarAsync(
            "palavra-passe-do-admin\n", ComBase(sgbd, cadeia, "criar-administrador", "--email=admin@exemplo.test", "--nome=Administrador"));

        Assert.NotEqual(0, codigo);
        Assert.Contains("migrar", erro);
        NaoContem(saida + erro, "palavra-passe-do-admin");
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_CriarAdministradorPalavraPasseComoArgumento_NaoAUsa(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var cadeia = await NovaBaseMigradaAsync(sgbd, migrar: true, ct);

        var (codigo, saida, erro) = await ExecutarAsync(
            "palavra-passe-da-entrada\n",
            ComBase(sgbd, cadeia, "criar-administrador", "--email=admin@exemplo.test", "--nome=Administrador", "--palavra-passe=argumento-secreto-1", "argumento-secreto-2"));

        Assert.True(codigo == 0, erro);
        NaoContem(saida + erro, "argumento-secreto-1", "argumento-secreto-2", "palavra-passe-da-entrada");
        await using var host = await HostComunidade.CriarAsync(sgbd: sgbd, cadeiaLigacao: cadeia);
        foreach (var argumento in new[] { "argumento-secreto-1", "argumento-secreto-2" })
        {
            using var recusada = await EntrarAsync(host, "admin@exemplo.test", argumento);
            Assert.Equal(401, (int)recusada.StatusCode);
        }

        using var aceite = await EntrarAsync(host, "admin@exemplo.test", "palavra-passe-da-entrada");
        Assert.Equal(200, (int)aceite.StatusCode);
    }

    [Fact]
    public async Task ExecutarAsync_CriarAdministradorPalavraPasseCurta_Recusa()
    {
        var (codigo, saida, erro) = await ExecutarAsync(
            "onze-carac.\n", "criar-administrador", "--email=admin@exemplo.test", "--nome=Administrador", SemBase, CadeiaSemBase);

        Assert.NotEqual(0, codigo);
        Assert.Contains("12 caracteres", erro);
        NaoContem(saida + erro, "onze-carac.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    public async Task ExecutarAsync_CriarAdministradorEntradaVazia_Recusa(string entrada)
    {
        var (codigo, saida, erro) = await ExecutarAsync(
            entrada, "criar-administrador", "--email=admin@exemplo.test", "--nome=Administrador", "--palavra-passe=argumento-secreto-1", SemBase, CadeiaSemBase);

        Assert.NotEqual(0, codigo);
        Assert.Contains("entrada padrão", erro);
        NaoContem(saida + erro, "argumento-secreto-1");
    }

    [Theory]
    [InlineData("--nome=Administrador", "--email")]
    [InlineData("--email=", "--email")]
    [InlineData("--email=admin@exemplo.test", "--nome")]
    public async Task ExecutarAsync_CriarAdministradorSemEmailOuNome_Recusa(string opcao, string emFalta)
    {
        var (codigo, saida, erro) = await ExecutarAsync(
            "palavra-passe-do-admin\n", "criar-administrador", opcao, SemBase, CadeiaSemBase);

        Assert.NotEqual(0, codigo);
        Assert.Contains(emFalta, erro);
        NaoContem(saida + erro, "palavra-passe-do-admin");
    }

    [Theory]
    [InlineData("--email", "--palavra-passe=segredo-no-argumento", "--nome=Administrador", "--email")]
    [InlineData("--email", "-palavra-passe=segredo-no-argumento", "--nome=Administrador", "--email")]
    [InlineData("--email", "/palavra-passe=segredo-no-argumento", "--nome=Administrador", "--email")]
    [InlineData("--email=admin@exemplo.test", "--nome", "--palavra-passe=segredo-no-argumento", "--nome")]
    [InlineData("--email=admin@exemplo.test", "--nome", "-palavra-passe=segredo-no-argumento", "--nome")]
    public async Task ExecutarAsync_CriarAdministradorOpcaoSemValor_RecusaSemExporArgumentos(
        string primeiro, string segundo, string terceiro, string emFalta)
    {
        var (codigo, saida, erro) = await ExecutarAsync(
            "palavra-passe-do-admin\n", "criar-administrador", primeiro, segundo, terceiro, SemBase, CadeiaSemBase);

        Assert.NotEqual(0, codigo);
        Assert.Contains(emFalta, erro);
        NaoContem(saida + erro, "segredo-no-argumento");
        NaoContem(saida + erro, "palavra-passe-do-admin");
    }

    [Fact]
    public async Task ExecutarAsync_CriarAdministradorOpcaoCurtaComValor_RecusaSemExporArgumento()
    {
        var (codigo, saida, erro) = await ExecutarAsync(
            "palavra-passe-do-admin\n", "criar-administrador", "-palavra-passe=segredo-no-argumento", "--email=admin@exemplo.test", "--nome=Administrador", SemBase, CadeiaSemBase);

        Assert.NotEqual(0, codigo);
        Assert.Contains("--chave=valor", erro);
        NaoContem(saida + erro, "segredo-no-argumento", "palavra-passe-do-admin");
    }

    [Fact]
    public async Task ExecutarAsync_CriarAdministradorNomeNoFimSemValor_Recusa()
    {
        var (codigo, saida, erro) = await ExecutarAsync(
            "palavra-passe-do-admin\n", "criar-administrador", "--email=admin@exemplo.test", SemBase, CadeiaSemBase, "--nome");

        Assert.NotEqual(0, codigo);
        Assert.Contains("--nome", erro);
        NaoContem(saida + erro, "palavra-passe-do-admin");
    }

    [Fact]
    public async Task ExecutarAsync_CriarAdministradorEntradaComBom_IgnoraOBom()
    {
        // Com o BOM, seriam 12 caracteres e a validação passaria; sem ele, são 11 e é recusada antes da base.
        var (codigo, saida, erro) = await ExecutarAsync(
            "\uFEFFpalavrapass\n", "criar-administrador", "--email=admin@exemplo.test", "--nome=Administrador", SemBase, CadeiaSemBase);

        Assert.NotEqual(0, codigo);
        Assert.Contains("12 caracteres", erro);
        NaoContem(saida + erro, "palavrapass");
    }

    [Fact]
    public async Task ExecutarAsync_CriarAdministradorEmailInvalido_RecusaEmPortugues()
    {
        var (codigo, saida, erro) = await ExecutarAsync(
            "palavra-passe-do-admin\n", "criar-administrador", "--email= a@exemplo.test", "--nome=Administrador", SemBase, CadeiaSemBase);

        Assert.NotEqual(0, codigo);
        Assert.Contains("email", erro);
        Assert.DoesNotContain("Parameter", erro);
        NaoContem(saida + erro, "palavra-passe-do-admin");
    }
}

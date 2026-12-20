using System.Net.Http.Json;
using System.Text.Json;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class FormasEntradaTests(ContentoresSgbd contentores)
{
    public enum SemOutraForma
    {
        SoPalavraPasse,
        SoLoginRemovido,
        SoLoginDeFornecedorDesligado,
        SoChaveComPasskeysDesligadas,
    }

    private const string Rota = "/v1/seguranca/eu/metodos";
    private const string RotaPalavraPasse = "/v1/seguranca/eu/palavra-passe";
    private const string RotaSessaoRecente = "/v1/teste/sessao-recente";
    private const string MensagemSessao = "Entre de novo para continuar.";
    private const string UltimaForma = "A conta tem de ficar com pelo menos uma forma de entrar.";
    private const string PalavraPasseNova = "palavra-passe-nova-12";

    // Passkeys e Google ligados.
    private static readonly IReadOnlyDictionary<string, string?> ComPasskeysEGoogle = Filtrar("Identidade:Passkeys", "Identidade:Externos:Google");

    public static IEnumerable<TheoryDataRow<string, SemOutraForma>> CasosSemOutraForma =>
        Sgbds.Com(SemOutraForma.SoPalavraPasse, SemOutraForma.SoLoginRemovido, SemOutraForma.SoLoginDeFornecedorDesligado, SemOutraForma.SoChaveComPasskeysDesligadas);

    private static Dictionary<string, string?> Filtrar(params string[] prefixos) =>
        HostApi.ConfiguracaoFormasEntrada.Where(p => prefixos.Any(x => p.Key.StartsWith(x, StringComparison.Ordinal))).ToDictionary();

    private static JsonContent CorpoDefinir(string? actual, string? nova) =>
        JsonContent.Create(new PedidoMudarPalavraPasse(actual, nova!), SiGestaoJsonContext.Default.PedidoMudarPalavraPasse);

    private static JsonContent CorpoRetirar(string? actual) =>
        JsonContent.Create(new PedidoRetirarPalavraPasse(actual), SiGestaoJsonContext.Default.PedidoRetirarPalavraPasse);

    private Task<HostApi> CriarAsync(string sgbd, IReadOnlyDictionary<string, string?>? configuracao = null) =>
        HostApi.CriarAsync(contentores, sgbd, configuracao: configuracao ?? ComPasskeysEGoogle);

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Metodos_ComFormas_DevolvePalavraPasseChavesELoginsActivos(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var chave = await host.GravarChaveAcessoAsync(utilizador.Id);
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", removido: true);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("chavePublica", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("chaveFornecedor", texto, StringComparison.OrdinalIgnoreCase);
        var metodos = JsonSerializer.Deserialize(texto, SiGestaoJsonContext.Default.RespostaMetodosEu)!;
        Assert.True(metodos.PalavraPasse);
        var chaveLida = Assert.Single(metodos.ChavesAcesso);
        Assert.Equal(chave.Id, chaveLida.Id);
        Assert.Equal("Chave", chaveLida.Nome);
        Assert.Null(chaveLida.UltimaUtilizacaoEm);
        var loginLido = Assert.Single(metodos.LoginsExternos);
        Assert.Equal(login.Id, loginLido.Id);
        Assert.Equal("Google", loginLido.Fornecedor);
        Assert.Equal("ana@exemplo.test", loginLido.Email);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Metodos_FormasDesligadas_NaoAparecem(string sgbd)
    {
        await using var host = await CriarAsync(sgbd, new Dictionary<string, string?>());
        var utilizador = await host.CriarUtilizadorAsync();
        await host.GravarChaveAcessoAsync(utilizador.Id);
        await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        var metodos = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaMetodosEu)!;
        Assert.True(metodos.PalavraPasse);
        Assert.Empty(metodos.ChavesAcesso);
        Assert.Empty(metodos.LoginsExternos);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Metodos_PalavraPasseTemporaria_Responde403(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(403, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DefinirPalavraPasse_ContaSemPalavraPasse_DefineEDevolveTokens(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: CorpoDefinir(null, PalavraPasseNova));

        Assert.Equal(200, (int)resposta.StatusCode);
        using var tokens = await HostApi.LerAsync(resposta);
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("accessToken").GetString()));
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("refreshToken").GetString()));
        Assert.NotNull((await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
        using var entrar = await host.EntrarAsync(utilizador.Email, PalavraPasseNova);
        Assert.Equal(200, (int)entrar.StatusCode);
        Assert.DoesNotContain(host.Logs.Registos, r => $"{r.Mensagem} {r.Excepcao}".Contains(PalavraPasseNova, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DefinirPalavraPasse_NaoRefrescaOMomento(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var entrada = host.Relogio.Agora;
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);
        host.Relogio.Agora = entrada.AddMinutes(5);
        using var definir = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: CorpoDefinir(null, PalavraPasseNova));
        Assert.Equal(200, (int)definir.StatusCode);
        using var tokens = await HostApi.LerAsync(definir);
        host.Relogio.Agora = entrada.AddMinutes(11);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, RotaSessaoRecente, tokens.RootElement.GetProperty("accessToken").GetString()!);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSessao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DefinirPalavraPasse_SemSessaoRecente_Responde403ENaoDefine(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var entrada = host.Relogio.Agora;
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);
        host.Relogio.Agora = entrada.AddMinutes(11);

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: CorpoDefinir(null, PalavraPasseNova));

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSessao);
        Assert.Null((await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DefinirPalavraPasse_ComActual_Responde400(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: CorpoDefinir(HostApi.PalavraPasseErrada, PalavraPasseNova));

        await HostApi.ConferirProblemaAsync(resposta, 400, "Esta conta não tem palavra-passe: deixe a actual em branco.");
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Null(depois.HashPalavraPasse);
        Assert.Equal(0, depois.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DefinirPalavraPasse_NovaCurta_Responde400(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: CorpoDefinir(null, "12345678901"));

        Assert.Equal(400, (int)resposta.StatusCode);
        Assert.Null((await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DefinirPalavraPasse_NovaVazia_Responde400(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: CorpoDefinir(null, string.Empty));

        await HostApi.ConferirProblemaAsync(resposta, 400, "Indique a palavra-passe nova.");
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasse_DepoisDeOnzeMinutos_Muda(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var entrada = host.Relogio.Agora;
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        host.Relogio.Agora = entrada.AddMinutes(11);

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: CorpoDefinir(HostApi.PalavraPasseDeTeste, PalavraPasseNova));

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_ComOutraForma_RetiraEDevolveTokens(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, acesso, corpo: CorpoRetirar(HostApi.PalavraPasseDeTeste));

        Assert.Equal(200, (int)resposta.StatusCode);
        using var tokens = await HostApi.LerAsync(resposta);
        var acessoNovo = tokens.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("refreshToken").GetString()));
        Assert.Null((await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
        using var antigo = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        using var novo = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoNovo);
        using var entrar = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste);
        Assert.Equal(401, (int)antigo.StatusCode);
        Assert.Equal(200, (int)novo.StatusCode);
        Assert.Equal(401, (int)entrar.StatusCode);
        Assert.DoesNotContain(host.Logs.Registos, r => $"{r.Mensagem} {r.Excepcao}".Contains(HostApi.PalavraPasseDeTeste, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(CasosSemOutraForma))]
    public async Task RetirarPalavraPasse_SemOutraForma_Responde409ENaoRetira(string sgbd, SemOutraForma caso)
    {
        var configuracao = caso switch
        {
            SemOutraForma.SoLoginDeFornecedorDesligado => Filtrar("Identidade:Passkeys"),
            SemOutraForma.SoChaveComPasskeysDesligadas => Filtrar("Identidade:Externos:Google"),
            _ => null,
        };
        await using var host = await CriarAsync(sgbd, configuracao);
        var utilizador = await host.CriarUtilizadorAsync();
        switch (caso)
        {
            case SemOutraForma.SoLoginRemovido:
                await host.GravarLoginExternoAsync(utilizador.Id, "Google", removido: true);
                break;
            case SemOutraForma.SoLoginDeFornecedorDesligado:
                await host.GravarLoginExternoAsync(utilizador.Id, "Google");
                break;
            case SemOutraForma.SoChaveComPasskeysDesligadas:
                await host.GravarChaveAcessoAsync(utilizador.Id);
                break;
        }

        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, acesso, corpo: CorpoRetirar(HostApi.PalavraPasseDeTeste));

        await HostApi.ConferirProblemaAsync(resposta, 409, UltimaForma);
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(antes.HashPalavraPasse, depois.HashPalavraPasse);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_SemSessaoRecente_Responde403(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.GravarChaveAcessoAsync(utilizador.Id);
        var entrada = host.Relogio.Agora;
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        host.Relogio.Agora = entrada.AddMinutes(11);

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, acesso, corpo: CorpoRetirar(HostApi.PalavraPasseDeTeste));

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSessao);
        Assert.NotNull((await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_PalavraPasseTemporaria_Responde403(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.GravarChaveAcessoAsync(utilizador.Id);
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, acesso, corpo: CorpoRetirar(HostApi.PalavraPasseDeTeste));

        Assert.Equal(403, (int)resposta.StatusCode);
        Assert.NotNull((await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_ActualErrada_Responde400EContaFalha(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, acesso, corpo: CorpoRetirar(HostApi.PalavraPasseErrada));

        await HostApi.ConferirProblemaAsync(resposta, 400, "A palavra-passe actual está errada.");
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.NotNull(depois.HashPalavraPasse);
        Assert.Equal(1, depois.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_SemActual_Responde400(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, acesso, corpo: CorpoRetirar(null));

        await HostApi.ConferirProblemaAsync(resposta, 400, "Indique a palavra-passe actual.");
        Assert.NotNull((await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_ContaBloqueada_Responde400SemConferirAPalavraPasse(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.BloquearAsync(utilizador.Id);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, acesso, corpo: CorpoRetirar(HostApi.PalavraPasseDeTeste));

        await HostApi.ConferirProblemaAsync(resposta, 400, "A conta está temporariamente bloqueada por excesso de tentativas falhadas. Tente de novo mais tarde.");
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.NotNull(depois.HashPalavraPasse);
        Assert.Equal(antes.HashPalavraPasse, depois.HashPalavraPasse);
        Assert.Equal(antes.TentativasFalhadas, depois.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Metodos_SemToken_Responde401(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota);

        Assert.Equal(401, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_SemToken_Responde401(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, corpo: CorpoRetirar(HostApi.PalavraPasseDeTeste));

        Assert.Equal(401, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_ContaSemPalavraPasse_Responde409(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, RotaPalavraPasse, acesso, corpo: CorpoRetirar(HostApi.PalavraPasseDeTeste));

        await HostApi.ConferirProblemaAsync(resposta, 409, "A conta não tem palavra-passe.");
    }
}

using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Passkeys;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class ChavesAcessoTests(ContentoresSgbd contentores)
{
    public enum Operacao
    {
        Opcoes,
        Registar,
        Listar,
        Renomear,
        Apagar,
    }

    public enum EstadoMau
    {
        Reutilizado,
        Expirado,
        DeOutroUtilizador,
        Alterado,
    }

    public enum Repetida
    {
        DoProprio,
        DeOutroUtilizador,
    }

    public enum EstadoReescrito
    {
        EspacoNoFim,
        BitsFinaisNaoCanonicos,
    }

    public enum IdentificadorTrocado
    {
        DeOutroUtilizador,
        DoProprio,
    }

    public enum ChaveAlheia
    {
        DeOutroUtilizador,
        Inexistente,
    }

    private const string Rota = "/v1/seguranca/eu/chaves-acesso";
    private const string Origem = "https://app.exemplo.co.mz";
    private const string MensagemSessao = "Entre de novo para continuar.";
    private const string MensagemForma = "Esta forma de entrar não está configurada nesta instalação.";
    private const string MensagemEstado = "O pedido expirou ou já foi usado. Peça opções novas.";
    private const string MensagemRepetida = "Esta chave de acesso já está registada.";
    private const string MensagemLimite = "Já tem 20 chaves de acesso: apague uma antes de registar outra.";
    private const string MensagemNaoAceite = "A chave de acesso não foi aceite.";
    private const string MensagemInexistente = "A chave de acesso não existe.";
    private const string UltimaForma = "A conta tem de ficar com pelo menos uma forma de entrar.";

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosSemSessaoRecente => Sgbds.Com(Operacao.Opcoes, Operacao.Registar, Operacao.Apagar);

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosTodasAsOperacoes =>
        Sgbds.Com(Operacao.Opcoes, Operacao.Registar, Operacao.Listar, Operacao.Renomear, Operacao.Apagar);

    public static IEnumerable<TheoryDataRow<string, EstadoMau>> CasosEstadoMau =>
        Sgbds.Com(EstadoMau.Reutilizado, EstadoMau.Expirado, EstadoMau.DeOutroUtilizador, EstadoMau.Alterado);

    public static IEnumerable<TheoryDataRow<string, Repetida>> CasosRepetida => Sgbds.Com(Repetida.DoProprio, Repetida.DeOutroUtilizador);

    public static IEnumerable<TheoryDataRow<string, EstadoReescrito>> CasosEstadoReescrito => Sgbds.Com(EstadoReescrito.EspacoNoFim, EstadoReescrito.BitsFinaisNaoCanonicos);

    public static IEnumerable<TheoryDataRow<string, IdentificadorTrocado>> CasosIdentificadorTrocado => Sgbds.Com(IdentificadorTrocado.DeOutroUtilizador, IdentificadorTrocado.DoProprio);

    public static IEnumerable<TheoryDataRow<string, ChaveAlheia>> CasosChaveAlheia => Sgbds.Com(ChaveAlheia.DeOutroUtilizador, ChaveAlheia.Inexistente);

    public static IEnumerable<TheoryDataRow<string, string>> CasosNomeInvalido => Sgbds.Com(string.Empty, " Telemóvel", "Telemóvel ", new string('a', 101), "Tele\0móvel");

    private static AutenticadorPasskeyFalso NovoAutenticador() => new(Origem);

    private static string Forjar(HostApi host, Guid utilizadorId, TimeSpan validade) =>
        host.Servicos.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector(ChavesAcessoEndpoints.PropositoRegisto, utilizadorId.ToString("N")).ToTimeLimitedDataProtector()
            .Protect("estado-forjado", DateTimeOffset.UtcNow.Add(validade));

    private Task<HostApi> CriarAsync(string sgbd, IReadOnlyDictionary<string, string?>? configuracao = null) =>
        HostApi.CriarAsync(contentores, sgbd, configuracao: configuracao ?? HostApi.ConfiguracaoFormasEntrada);

    private static Task<HttpResponseMessage> EnviarAsync(HostApi host, Operacao operacao, string acesso, Guid chaveId) => operacao switch
    {
        Operacao.Opcoes => host.PedidoAsync(HttpMethod.Post, Rota + "/opcoes", acesso),
        Operacao.Registar => host.RegistarChaveAcessoAsync(acesso, "{}", "estado", "Chave"),
        Operacao.Listar => host.PedidoAsync(HttpMethod.Get, Rota, acesso),
        Operacao.Renomear => host.PedidoAsync(HttpMethod.Put, $"{Rota}/{chaveId}", acesso, corpo: HostApi.CorpoRenomearChaveAcesso("Novo nome")),
        _ => host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{chaveId}", acesso),
    };

    private static async Task<(Guid Id, string Acesso)> EntrarAsync(HostApi host)
    {
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        return (utilizador.Id, acesso);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Opcoes_SessaoRecente_DevolveOpcoesDaSeccao6(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync(nome: "Ana Chaves");
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        var (opcoes, estado) = await host.OpcoesChaveAcessoAsync(acesso);

        using var documento = JsonDocument.Parse(opcoes);
        var raiz = documento.RootElement;
        Assert.Equal("exemplo.co.mz", raiz.GetProperty("rp").GetProperty("id").GetString());
        var entidade = raiz.GetProperty("user");
        Assert.False(string.IsNullOrEmpty(entidade.GetProperty("id").GetString()));
        Assert.Equal(utilizador.Email, entidade.GetProperty("name").GetString());
        Assert.Equal("Ana Chaves", entidade.GetProperty("displayName").GetString());
        var selecao = raiz.GetProperty("authenticatorSelection");
        Assert.Equal("required", selecao.GetProperty("userVerification").GetString());
        Assert.Equal("required", selecao.GetProperty("residentKey").GetString());
        Assert.Equal("none", raiz.GetProperty("attestation").GetString());
        Assert.Equal([-257, -7], raiz.GetProperty("pubKeyCredParams").EnumerateArray().Select(p => p.GetProperty("alg").GetInt32()).Order());
        Assert.Equal(300000, raiz.GetProperty("timeout").GetInt32());
        Assert.False(string.IsNullOrEmpty(estado));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Opcoes_VinteChaves_Responde409(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        for (var i = 0; i < 20; i++)
        {
            await host.GravarChaveAcessoAsync(id);
        }

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota + "/opcoes", acesso);

        Assert.Equal(409, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registar_CredencialValida_Responde201EGrava(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        using var autenticador = NovoAutenticador();
        autenticador.Contador = 7;
        autenticador.ElegivelCopia = true;

        using var resposta = await host.RegistarChaveAcessoAsync(acesso, autenticador, "Telemóvel da Ana");

        Assert.Equal(201, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("chavePublica", texto, StringComparison.OrdinalIgnoreCase);
        var lida = JsonSerializer.Deserialize(texto, SiGestaoJsonContext.Default.RespostaChaveAcesso)!;
        Assert.Equal("Telemóvel da Ana", lida.Nome);
        Assert.Null(lida.UltimaUtilizacaoEm);
        var chave = Assert.Single(await host.LerChavesAcessoAsync(id));
        Assert.Equal(lida.Id, chave.Id);
        Assert.Equal("Telemóvel da Ana", chave.Nome);
        Assert.Equal(autenticador.CredencialId.ToArray(), chave.CredencialId);
        Assert.Equal(7, chave.Contador);
        Assert.Equal(new byte[16], chave.Aaguid);
        Assert.True(chave.UtilizadorVerificado);
        Assert.True(chave.ElegivelCopia);
        Assert.False(chave.ComCopia);
        Assert.Equal("internal", chave.Transportes);
        Assert.True(Math.Abs((chave.CriadaEm - host.Relogio.Agora.UtcDateTime).TotalSeconds) < 1);
        using var metodos = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu/metodos", acesso);
        using var corpo = await HostApi.LerAsync(metodos);
        Assert.Equal(lida.Id, corpo.RootElement.GetProperty("chavesAcesso").EnumerateArray().Single().GetProperty("id").GetGuid());
    }

    [Theory]
    [MemberData(nameof(CasosEstadoMau))]
    public async Task Registar_EstadoInvalido_Responde400(string sgbd, EstadoMau caso)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var (outroId, acessoOutro) = await EntrarAsync(host);
        using var autenticador = NovoAutenticador();
        var (opcoes, real) = await host.OpcoesChaveAcessoAsync(caso == EstadoMau.DeOutroUtilizador ? acessoOutro : acesso);
        var credencial = autenticador.CriarCredencial(opcoes);
        var estado = caso switch
        {
            EstadoMau.Expirado => Forjar(host, id, TimeSpan.FromMinutes(-1)),
            EstadoMau.Alterado => real[..(real.Length / 2)] + (real[real.Length / 2] == 'A' ? 'B' : 'A') + real[(real.Length / 2 + 1)..],
            _ => real,
        };
        if (caso == EstadoMau.Reutilizado)
        {
            using var primeira = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, "Chave");
            Assert.Equal(201, (int)primeira.StatusCode);
        }

        using var resposta = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, "Chave");

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemEstado);
        Assert.Equal(caso == EstadoMau.Reutilizado ? 1 : 0, (await host.LerChavesAcessoAsync(id)).Count);
        Assert.Empty(await host.LerChavesAcessoAsync(outroId));
    }

    [Theory]
    [MemberData(nameof(CasosRepetida))]
    public async Task Registar_CredencialRepetida_Responde409(string sgbd, Repetida caso)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var (outroId, acessoOutro) = await EntrarAsync(host);
        using var autenticador = NovoAutenticador();
        using (var primeira = await host.RegistarChaveAcessoAsync(acesso, autenticador, "Chave"))
        {
            Assert.Equal(201, (int)primeira.StatusCode);
        }

        using var resposta = await host.RegistarChaveAcessoAsync(caso == Repetida.DoProprio ? acesso : acessoOutro, autenticador, "Outra chave");

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemRepetida);
        Assert.Equal("Chave", Assert.Single(await host.LerChavesAcessoAsync(id)).Nome);
        Assert.Empty(await host.LerChavesAcessoAsync(outroId));
    }

    [Theory]
    [MemberData(nameof(CasosIdentificadorTrocado))]
    public async Task Registar_IdentificadorDiferenteDoAtestado_RecusaSemMudarAChaveExistente(string sgbd, IdentificadorTrocado caso)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var outro = await host.CriarUtilizadorAsync();
        var existente = await host.GravarChaveAcessoAsync(caso == IdentificadorTrocado.DoProprio ? id : outro.Id);
        using var autenticador = NovoAutenticador();
        var (opcoes, estado) = await host.OpcoesChaveAcessoAsync(acesso);
        var credencial = JsonNode.Parse(autenticador.CriarCredencial(opcoes))!.AsObject();
        var alheio = Base64Url.EncodeToString(existente.CredencialId);
        credencial["id"] = alheio;
        credencial["rawId"] = alheio;

        using var resposta = await host.RegistarChaveAcessoAsync(acesso, credencial.ToJsonString(), estado, "Chave nova");

        var codigo = (int)resposta.StatusCode;
        Assert.True(codigo is 400 or 409, $"Esperava 400 ou 409, veio {codigo}.");
        var donoId = caso == IdentificadorTrocado.DoProprio ? id : outro.Id;
        var intacta = Assert.Single(await host.LerChavesAcessoAsync(donoId));
        Assert.Equal(existente.Id, intacta.Id);
        Assert.Equal(existente.CredencialId, intacta.CredencialId);
        Assert.Equal(existente.ChavePublica, intacta.ChavePublica);
        Assert.Equal(existente.Contador, intacta.Contador);
        Assert.Equal(existente.ElegivelCopia, intacta.ElegivelCopia);
        Assert.Equal(existente.ComCopia, intacta.ComCopia);
        Assert.Equal(existente.UtilizadorVerificado, intacta.UtilizadorVerificado);
        Assert.Equal("Chave", intacta.Nome);
        if (caso == IdentificadorTrocado.DeOutroUtilizador)
        {
            Assert.Empty(await host.LerChavesAcessoAsync(id));
        }
    }

    [Theory]
    [MemberData(nameof(CasosEstadoReescrito))]
    public async Task Registar_EstadoUsadoComOutroTexto_Responde400(string sgbd, EstadoReescrito caso)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        using var autenticador = NovoAutenticador();
        var (opcoes, estado) = await host.OpcoesChaveAcessoAsync(acesso);
        var credencial = autenticador.CriarCredencial(opcoes);
        using (var primeira = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, "Chave"))
        {
            Assert.Equal(201, (int)primeira.StatusCode);
        }

        var reescrito = caso == EstadoReescrito.EspacoNoFim ? estado + " " : AlterarBitsFinais(estado);
        using var resposta = await host.RegistarChaveAcessoAsync(acesso, credencial, reescrito, "Outra");

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemEstado);
        Assert.Equal("Chave", Assert.Single(await host.LerChavesAcessoAsync(id)).Nome);
    }

    // Troca o último carácter por outro que só difere nos bits de enchimento. Se o descodificador do
    // Data Protection o aceitar com os mesmos bytes, é o registo de uso único que tem de o recusar; se o
    // recusar (descodificador estrito), o texto não canónico tem de ser recusado na mesma.
    private static string AlterarBitsFinais(string estado)
    {
        var original = WebEncoders.Base64UrlDecode(estado);
        string? naoCanonico = null;
        foreach (var c in "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_")
        {
            var candidato = estado[..^1] + c;
            if (c == estado[^1])
            {
                continue;
            }

            try
            {
                if (WebEncoders.Base64UrlDecode(candidato).AsSpan().SequenceEqual(original))
                {
                    return candidato;
                }
            }
            catch (FormatException)
            {
                naoCanonico ??= candidato;
            }
        }

        // Com comprimento múltiplo de 4 não há bits de enchimento: o caso não se aplica a este estado.
        Assert.SkipWhen(naoCanonico is null, "O estado gerado não tem bits de enchimento para alterar.");
        return naoCanonico;
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registar_VigesimaPrimeira_Responde409(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        for (var i = 0; i < 19; i++)
        {
            await host.GravarChaveAcessoAsync(id);
        }

        var (opcoes, estado) = await host.OpcoesChaveAcessoAsync(acesso);
        await host.GravarChaveAcessoAsync(id);
        using var autenticador = NovoAutenticador();

        using var resposta = await host.RegistarChaveAcessoAsync(acesso, autenticador.CriarCredencial(opcoes), estado, "Chave");

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemLimite);
        Assert.Equal(20, (await host.LerChavesAcessoAsync(id)).Count);
    }

    [Theory]
    [MemberData(nameof(CasosNomeInvalido))]
    public async Task Registar_NomeInvalido_Responde400SemGastarOEstado(string sgbd, string nome)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        using var autenticador = NovoAutenticador();
        var (opcoes, estado) = await host.OpcoesChaveAcessoAsync(acesso);
        var credencial = autenticador.CriarCredencial(opcoes);

        using var resposta = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, nome);

        Assert.Equal(400, (int)resposta.StatusCode);
        Assert.Empty(await host.LerChavesAcessoAsync(id));
        using var repetido = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, "Nome válido");
        Assert.Equal(201, (int)repetido.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registar_OrigemNaoConfigurada_Responde400EAvisa(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        using var autenticador = new AutenticadorPasskeyFalso("https://intruso.exemplo.co.mz");
        var antes = host.Logs.PorNivel.Count;

        using var resposta = await host.RegistarChaveAcessoAsync(acesso, autenticador, "Chave");

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemNaoAceite);
        Assert.Empty(await host.LerChavesAcessoAsync(id));
        var aviso = Assert.Single(host.Logs.AvisosDesde(antes));
        Assert.Contains("origem", aviso, StringComparison.OrdinalIgnoreCase);
        Assert.All(host.Logs.PorNivel.Skip(antes), r => Assert.DoesNotContain("intruso.exemplo", r.Mensagem, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(CasosSemSessaoRecente))]
    public async Task ChavesAcesso_SemSessaoRecente_Responde403(string sgbd, Operacao operacao)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var chave = await host.GravarChaveAcessoAsync(utilizador.Id);
        var entrada = host.Relogio.Agora;
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        host.Relogio.Agora = entrada.AddMinutes(11);

        using var resposta = await EnviarAsync(host, operacao, acesso, chave.Id);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSessao);
        Assert.Equal(chave.Id, Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id)).Id);
    }

    [Theory]
    [MemberData(nameof(CasosTodasAsOperacoes))]
    public async Task ChavesAcesso_PalavraPasseTemporaria_Responde403(string sgbd, Operacao operacao)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var chave = await host.GravarChaveAcessoAsync(utilizador.Id);
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await EnviarAsync(host, operacao, acesso, chave.Id);

        Assert.Equal(403, (int)resposta.StatusCode);
        var intacta = Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id));
        Assert.Equal("Chave", intacta.Nome);
    }

    [Theory]
    [MemberData(nameof(CasosTodasAsOperacoes))]
    public async Task ChavesAcesso_SemConfiguracao_Responde404(string sgbd, Operacao operacao)
    {
        await using var host = await CriarAsync(sgbd, new Dictionary<string, string?>());
        var (_, acesso) = await EntrarAsync(host);

        using var resposta = await EnviarAsync(host, operacao, acesso, Guid.NewGuid());

        await HostApi.ConferirProblemaAsync(resposta, 404, MensagemForma);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Listar_ComChaves_SoAsDoUtilizadorSemChavePublica(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var primeira = await host.GravarChaveAcessoAsync(utilizador.Id);
        host.Relogio.Agora = host.Relogio.Agora.AddMinutes(1);
        await host.GravarChaveAcessoAsync(outro.Id);
        var segunda = await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("chavePublica", texto, StringComparison.OrdinalIgnoreCase);
        var lidas = JsonSerializer.Deserialize(texto, SiGestaoJsonContext.Default.IReadOnlyListRespostaChaveAcesso)!;
        Assert.Equal([primeira.Id, segunda.Id], lidas.Select(c => c.Id));
        Assert.All(lidas, c => Assert.Equal("Chave", c.Nome));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Renomear_ChaveDoUtilizador_MudaNome(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var chave = await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{chave.Id}", acesso, corpo: HostApi.CorpoRenomearChaveAcesso("Chave do portátil"));

        Assert.Equal(200, (int)resposta.StatusCode);
        var lida = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaChaveAcesso)!;
        Assert.Equal(chave.Id, lida.Id);
        Assert.Equal("Chave do portátil", lida.Nome);
        Assert.Equal("Chave do portátil", Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id)).Nome);
    }

    [Theory]
    [MemberData(nameof(CasosChaveAlheia))]
    public async Task Renomear_ChaveDeOutroOuInexistente_Responde404(string sgbd, ChaveAlheia caso)
    {
        await using var host = await CriarAsync(sgbd);
        var (_, acesso) = await EntrarAsync(host);
        var outro = await host.CriarUtilizadorAsync();
        var alheia = await host.GravarChaveAcessoAsync(outro.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{(caso == ChaveAlheia.DeOutroUtilizador ? alheia.Id : Guid.NewGuid())}", acesso, corpo: HostApi.CorpoRenomearChaveAcesso("Roubada"));

        await HostApi.ConferirProblemaAsync(resposta, 404, MensagemInexistente);
        Assert.Equal("Chave", Assert.Single(await host.LerChavesAcessoAsync(outro.Id)).Nome);
    }

    [Theory]
    [MemberData(nameof(CasosNomeInvalido))]
    public async Task Renomear_NomeInvalido_Responde400(string sgbd, string nome)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var chave = await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{chave.Id}", acesso, corpo: HostApi.CorpoRenomearChaveAcesso(nome));

        Assert.Equal(400, (int)resposta.StatusCode);
        Assert.Equal("Chave", Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id)).Nome);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Apagar_ComOutraForma_ApagaEDevolveTokens(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var chave = await host.GravarChaveAcessoAsync(utilizador.Id);
        var entrada = host.Relogio.Agora;
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        host.Relogio.Agora = entrada.AddMinutes(5);

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{chave.Id}", acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var tokens = await HostApi.LerAsync(resposta);
        var acessoNovo = tokens.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("refreshToken").GetString()));
        Assert.Empty(await host.LerChavesAcessoAsync(utilizador.Id));
        using var antigo = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        using var novo = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoNovo);
        Assert.Equal(401, (int)antigo.StatusCode);
        Assert.Equal(200, (int)novo.StatusCode);
        host.Relogio.Agora = entrada.AddMinutes(11);
        using var recente = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/sessao-recente", acessoNovo);
        await HostApi.ConferirProblemaAsync(recente, 403, MensagemSessao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Apagar_UltimaForma_Responde409ENaoApaga(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var chave = await host.GravarChaveAcessoAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{chave.Id}", acesso);

        await HostApi.ConferirProblemaAsync(resposta, 409, UltimaForma);
        Assert.Equal(chave.Id, Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id)).Id);
        Assert.Equal(antes.CarimboSeguranca, (await host.LerUtilizadorAsync(utilizador.Id))!.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(CasosChaveAlheia))]
    public async Task Apagar_ChaveDeOutroOuInexistente_Responde404(string sgbd, ChaveAlheia caso)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var outro = await host.CriarUtilizadorAsync();
        var alheia = await host.GravarChaveAcessoAsync(outro.Id);
        var antes = (await host.LerUtilizadorAsync(id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{(caso == ChaveAlheia.DeOutroUtilizador ? alheia.Id : Guid.NewGuid())}", acesso);

        await HostApi.ConferirProblemaAsync(resposta, 404, MensagemInexistente);
        Assert.Equal(alheia.Id, Assert.Single(await host.LerChavesAcessoAsync(outro.Id)).Id);
        Assert.Equal(antes.CarimboSeguranca, (await host.LerUtilizadorAsync(id))!.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registar_31TentativasNaHora_Responde429(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var (_, acessoOutro) = await EntrarAsync(host);
        using var autenticador = NovoAutenticador();
        var (opcoes, estado) = await host.OpcoesChaveAcessoAsync(acesso);
        var credencial = autenticador.CriarCredencial(opcoes);
        for (var i = 0; i < 30; i++)
        {
            using var antes = await host.RegistarChaveAcessoAsync(acesso, "{}", Forjar(host, utilizador.Id, TimeSpan.FromMinutes(5)), "Chave");
            Assert.Equal(400, (int)antes.StatusCode);
        }

        using var resposta = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, "Chave");

        await HostApi.ConferirProblemaAsync(resposta, 429, "Demasiados pedidos. Tente de novo mais tarde.");
        Assert.NotNull(resposta.Headers.RetryAfter?.Delta);
        using var novasOpcoes = await host.PedidoAsync(HttpMethod.Post, Rota + "/opcoes", acesso);
        Assert.Equal(200, (int)novasOpcoes.StatusCode);
        using var outroAutenticador = NovoAutenticador();
        using var doOutro = await host.RegistarChaveAcessoAsync(acessoOutro, outroAutenticador, "Chave");
        Assert.Equal(201, (int)doOutro.StatusCode);
        var logs = string.Join(Environment.NewLine, host.Logs.Registos.Select(r => $"{r.Mensagem} {r.Excepcao}"));
        Assert.Contains(utilizador.Id.ToString("N"), logs, StringComparison.Ordinal);
        Assert.DoesNotContain(utilizador.Email!, logs, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registar_EstadoInvalido_NaoGastaOLimite(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (_, acesso) = await EntrarAsync(host);
        using var autenticador = NovoAutenticador();
        var (opcoes, estado) = await host.OpcoesChaveAcessoAsync(acesso);
        var credencial = autenticador.CriarCredencial(opcoes);
        var alterado = estado[..(estado.Length / 2)] + (estado[estado.Length / 2] == 'A' ? 'B' : 'A') + estado[(estado.Length / 2 + 1)..];
        for (var i = 0; i < 30; i++)
        {
            using var antes = await host.RegistarChaveAcessoAsync(acesso, credencial, alterado, "Chave");
            Assert.Equal(400, (int)antes.StatusCode);
        }

        using var resposta = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, "Chave");

        Assert.Equal(201, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registar_Logs_SemEstadoCredencialNemChavePublica(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var segredos = new List<string>();
        using var autenticador = NovoAutenticador();
        var (opcoes, estado) = await host.OpcoesChaveAcessoAsync(acesso);
        var credencial = autenticador.CriarCredencial(opcoes);
        segredos.Add(estado);
        using (var documento = JsonDocument.Parse(credencial))
        {
            var resposta = documento.RootElement.GetProperty("response");
            segredos.Add(resposta.GetProperty("attestationObject").GetString()!);
            segredos.Add(resposta.GetProperty("clientDataJSON").GetString()!);
        }

        using (var registada = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, "Chave"))
        {
            Assert.Equal(201, (int)registada.StatusCode);
        }

        using (var repetida = await host.RegistarChaveAcessoAsync(acesso, credencial, estado, "Chave"))
        {
            Assert.Equal(400, (int)repetida.StatusCode);
        }

        using var intruso = new AutenticadorPasskeyFalso("https://intruso.exemplo.co.mz");
        var (opcoesIntruso, estadoIntruso) = await host.OpcoesChaveAcessoAsync(acesso);
        var credencialIntruso = intruso.CriarCredencial(opcoesIntruso);
        segredos.Add(estadoIntruso);
        using (var recusada = await host.RegistarChaveAcessoAsync(acesso, credencialIntruso, estadoIntruso, "Intruso"))
        {
            Assert.Equal(400, (int)recusada.StatusCode);
        }

        var chave = Assert.Single(await host.LerChavesAcessoAsync(id));
        segredos.Add(Convert.ToBase64String(chave.ChavePublica));
        segredos.Add(Base64Url.EncodeToString(chave.ChavePublica));

        Assert.NotEmpty(host.Logs.Registos);
        foreach (var (mensagem, excepcao) in host.Logs.Registos)
        {
            var texto = $"{mensagem} {excepcao}";
            Assert.All(segredos, s => Assert.DoesNotContain(s, texto, StringComparison.Ordinal));
        }
    }
}

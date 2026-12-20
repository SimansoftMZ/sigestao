using System.Text;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Externos;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class LoginsExternosTests(ContentoresSgbd contentores)
{
    public enum Recusa
    {
        Assinatura,
        Emissor,
        Audiencia,
        Validade,
        NonceEmFalta,
        NonceReutilizado,
        NonceNaoEmitido,
    }

    public enum Origem
    {
        DoProprio,
        DeOutroUtilizador,
    }

    public enum Defeito
    {
        FornecedorVazio,
        TokenVazio,
        NonceVazio,
        CorpoSemCampos,
        FornecedorDesconhecido,
        FornecedorEmMinusculas,
        TokenGrande,
        NonceGrande,
    }

    public enum Operacao
    {
        Associar,
        Listar,
        Remover,
    }

    public enum Alheio
    {
        Inexistente,
        DeOutroUtilizador,
        Removido,
        FornecedorDesligado,
    }

    private const string Rota = "/v1/seguranca/eu/logins-externos";
    private const string MensagemCampos = "Indique o fornecedor, o token e o nonce.";
    private const string MensagemRecusado = "O token do fornecedor não foi aceite. Peça um nonce novo e tente de novo.";
    private const string MensagemJaAssociada = "Esta conta externa já está associada.";
    private const string MensagemConflito = "A conta foi alterada entretanto. Tente de novo.";
    private const string MensagemInexistente = "O login externo não existe.";
    private const string MensagemSessao = "Entre de novo para continuar.";
    private const string UltimaForma = "A conta tem de ficar com pelo menos uma forma de entrar.";

    public static IEnumerable<TheoryDataRow<string, Recusa>> CasosRecusa =>
        Sgbds.Com(Recusa.Assinatura, Recusa.Emissor, Recusa.Audiencia, Recusa.Validade, Recusa.NonceEmFalta, Recusa.NonceReutilizado, Recusa.NonceNaoEmitido);

    public static IEnumerable<TheoryDataRow<string, Origem>> CasosOrigem => Sgbds.Com(Origem.DoProprio, Origem.DeOutroUtilizador);

    public static IEnumerable<TheoryDataRow<string, Defeito>> CasosDefeito =>
        Sgbds.Com(
            Defeito.FornecedorVazio, Defeito.TokenVazio, Defeito.NonceVazio, Defeito.CorpoSemCampos,
            Defeito.FornecedorDesconhecido, Defeito.FornecedorEmMinusculas, Defeito.TokenGrande, Defeito.NonceGrande);

    public static IEnumerable<TheoryDataRow<string, string>> CasosFornecedorDesligado => Sgbds.Com("Apple", "Microsoft");

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosSemSessaoRecente => Sgbds.Com(Operacao.Associar, Operacao.Remover);

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosTodasAsOperacoes => Sgbds.Com(Operacao.Associar, Operacao.Listar, Operacao.Remover);

    public static IEnumerable<TheoryDataRow<string, Alheio>> CasosAlheio =>
        Sgbds.Com(Alheio.Inexistente, Alheio.DeOutroUtilizador, Alheio.Removido, Alheio.FornecedorDesligado);

    private static Dictionary<string, string?> SemFornecedor(string fornecedor) =>
        HostApi.ConfiguracaoFormasEntrada.Where(p => !p.Key.StartsWith($"Identidade:Externos:{fornecedor}:", StringComparison.Ordinal)).ToDictionary(p => p.Key, p => p.Value);

    private Task<HostApi> CriarAsync(string sgbd, IReadOnlyDictionary<string, string?>? configuracao = null, IInterceptor? interceptor = null) =>
        HostApi.CriarAsync(
            contentores,
            sgbd,
            interceptor is null ? null : s => s.AddSingleton<IInterceptor>(interceptor),
            configuracao: configuracao ?? HostApi.ConfiguracaoFormasEntrada);

    private static async Task<(Guid Id, string Acesso)> EntrarAsync(HostApi host)
    {
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        return (utilizador.Id, acesso);
    }

    private static string NovaChave() => Guid.NewGuid().ToString("N");

    private static string ChaveDe(LoginExterno login) => Encoding.UTF8.GetString(login.ChaveFornecedor);

    // Pede um nonce, emite o token do fornecedor com ele e envia a associação.
    private static async Task<HttpResponseMessage> AssociarAsync(HostApi host, string acesso, string fornecedor, string sub, string? email = "ana@exemplo.test")
    {
        var nonce = await host.NonceAsync();
        return await host.AssociarLoginExternoAsync(acesso, fornecedor, host.TokenOidc(fornecedor, nonce, sub, email), nonce);
    }

    private static Task<HttpResponseMessage> RemoverAsync(HostApi host, string acesso, Guid id) =>
        host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{id}", acesso);

    private static async Task<Guid> LerIdAsync(HttpResponseMessage resposta)
    {
        using var corpo = await HostApi.LerAsync(resposta);
        return corpo.RootElement.GetProperty("id").GetGuid();
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_TokenValido_Responde201EGrava(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var chave = NovaChave();

        using var resposta = await AssociarAsync(host, acesso, "Google", chave);

        Assert.Equal(201, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var corpo = JsonDocument.Parse(texto);
        Assert.Equal("Google", corpo.RootElement.GetProperty("fornecedor").GetString());
        Assert.Equal("ana@exemplo.test", corpo.RootElement.GetProperty("email").GetString());
        Assert.DoesNotContain(chave, texto, StringComparison.Ordinal);
        var login = Assert.Single(await host.LerLoginsExternosAsync(id));
        Assert.Equal(corpo.RootElement.GetProperty("id").GetGuid(), login.Id);
        Assert.Equal("Google", login.Fornecedor);
        Assert.Equal(Encoding.UTF8.GetBytes(chave), login.ChaveFornecedor);
        Assert.Equal("ana@exemplo.test", login.Email);
        Assert.Null(login.RemovidoEm);
        Assert.True(Math.Abs((login.CriadoEm - host.Relogio.GetUtcNow().UtcDateTime).TotalSeconds) < 1);
        using var lista = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);
        Assert.Equal(login.Id, Assert.Single(JsonSerializer.Deserialize(await lista.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.IReadOnlyListRespostaLoginExterno)!).Id);
        using var metodos = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu/metodos", acesso);
        using var metodosCorpo = await HostApi.LerAsync(metodos);
        Assert.Equal(login.Id, metodosCorpo.RootElement.GetProperty("loginsExternos").EnumerateArray().Single().GetProperty("id").GetGuid());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_SemEmail_GuardaEmailNulo(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);

        using var resposta = await AssociarAsync(host, acesso, "Google", NovaChave(), email: null);

        Assert.Equal(201, (int)resposta.StatusCode);
        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(id)).Email);
    }

    [Theory]
    [MemberData(nameof(CasosRecusa))]
    public async Task Associar_TokenRecusado_Responde400(string sgbd, Recusa caso)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var chave = NovaChave();
        var nonce = await host.NonceAsync();
        var token = caso switch
        {
            Recusa.Emissor => host.Emissor.EmitirToken(EmissorOidcFalso.EmissorApple, "google-web.apps.googleusercontent.com", chave, new Dictionary<string, object> { ["nonce"] = nonce }),
            Recusa.Audiencia => host.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "outra-audiencia", chave, new Dictionary<string, object> { ["nonce"] = nonce }),
            Recusa.Validade => host.TokenOidc("Google", nonce, chave, emitidoEm: DateTimeOffset.UtcNow.AddHours(-3)),
            Recusa.NonceEmFalta => host.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "google-web.apps.googleusercontent.com", chave),
            Recusa.NonceNaoEmitido => host.TokenOidc("Google", "nonce-que-nunca-foi-emitido", chave),
            _ => host.TokenOidc("Google", nonce, chave),
        };
        if (caso == Recusa.Assinatura)
        {
            using var outro = new EmissorOidcFalso();
            token = HostApi.TokenOidc(outro, "Google", nonce, chave);
        }

        if (caso == Recusa.NonceNaoEmitido)
        {
            nonce = "nonce-que-nunca-foi-emitido";
        }

        if (caso == Recusa.NonceReutilizado)
        {
            using var primeira = await host.AssociarLoginExternoAsync(acesso, "Google", token, nonce);
            Assert.Equal(201, (int)primeira.StatusCode);
            chave = NovaChave();
            token = host.TokenOidc("Google", nonce, chave);
        }

        using var resposta = await host.AssociarLoginExternoAsync(acesso, "Google", token, nonce);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemRecusado);
        Assert.Equal(caso == Recusa.NonceReutilizado ? 1 : 0, (await host.LerLoginsExternosAsync(id)).Count);
        Assert.Empty(await host.LerLoginsExternosAsync("Google", chave));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_ParDeOutroUtilizador_Responde409ENaoMuda(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var outro = await host.CriarUtilizadorAsync();
        var alheio = await host.GravarLoginExternoAsync(outro.Id, "Google");
        var antes = (await host.LerUtilizadorAsync(id))!;

        using var resposta = await AssociarAsync(host, acesso, "Google", ChaveDe(alheio));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemJaAssociada);
        var intacto = Assert.Single(await host.LerLoginsExternosAsync("Google", ChaveDe(alheio)));
        Assert.Equal(alheio.Id, intacto.Id);
        Assert.Equal(outro.Id, intacto.UtilizadorId);
        Assert.Null(intacto.RemovidoEm);
        Assert.Empty(await host.LerLoginsExternosAsync(id));
        Assert.Equal(antes.CarimboSeguranca, (await host.LerUtilizadorAsync(id))!.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_ParDoProprio_Responde409(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var existente = await host.GravarLoginExternoAsync(id, "Google");

        using var resposta = await AssociarAsync(host, acesso, "Google", ChaveDe(existente));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemJaAssociada);
        Assert.Equal(existente.Id, Assert.Single(await host.LerLoginsExternosAsync(id)).Id);
    }

    [Theory]
    [MemberData(nameof(CasosOrigem))]
    public async Task Associar_ParRemovido_ReactivaAMesmaLinha(string sgbd, Origem origem)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var outro = await host.CriarUtilizadorAsync();
        var removido = await host.GravarLoginExternoAsync(origem == Origem.DoProprio ? id : outro.Id, "Google", removido: true);

        using var resposta = await AssociarAsync(host, acesso, "Google", ChaveDe(removido), email: "nova@exemplo.test");

        Assert.Equal(201, (int)resposta.StatusCode);
        Assert.Equal(removido.Id, await LerIdAsync(resposta));
        var login = Assert.Single(await host.LerLoginsExternosAsync("Google", ChaveDe(removido)));
        Assert.Equal(removido.Id, login.Id);
        Assert.Equal(id, login.UtilizadorId);
        Assert.Null(login.RemovidoEm);
        Assert.Equal("ana@exemplo.test", login.Email);
        Assert.True(Math.Abs((login.CriadoEm - host.Relogio.GetUtcNow().UtcDateTime).TotalSeconds) < 1);
        Assert.Empty(await host.LerLoginsExternosAsync(outro.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_ParGravadoEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var (id, acesso) = await EntrarAsync(host);
        var rival = await host.CriarUtilizadorAsync();
        var chave = NovaChave();
        interceptor.Armar<LoginExterno>(EntityState.Added, async _ =>
        {
            // Entre a leitura e a gravação, outra conta grava o mesmo par.
            await using var ambito = host.Servicos.CreateAsyncScope();
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            contexto.Add(new LoginExterno(rival.Id, "Google", chave, null, host.Relogio.GetUtcNow().UtcDateTime));
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        using var resposta = await AssociarAsync(host, acesso, "Google", chave);

        Assert.Equal(409, (int)resposta.StatusCode);
        Assert.Equal(rival.Id, Assert.Single(await host.LerLoginsExternosAsync("Google", chave)).UtilizadorId);
        Assert.Empty(await host.LerLoginsExternosAsync(id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_ParGravadoEntreAsDuasLeituras_Responde409ENaoMuda(string sgbd)
    {
        var interceptor = new AntesDeConsultar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var (id, acesso) = await EntrarAsync(host);
        var rival = await host.CriarUtilizadorAsync();
        var chave = NovaChave();
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, chave);
        // A 1.ª consulta é a do UserManager (par livre); a 2.ª é a do store, depois de outro pedido gravar o mesmo par.
        interceptor.Armar("LoginExterno", 2, async () =>
        {
            await using var ambito = host.Servicos.CreateAsyncScope();
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            contexto.Add(new LoginExterno(rival.Id, "Google", chave, null, host.Relogio.GetUtcNow().UtcDateTime));
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        using var resposta = await host.AssociarLoginExternoAsync(acesso, "Google", token, nonce);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemJaAssociada);
        Assert.Equal(rival.Id, Assert.Single(await host.LerLoginsExternosAsync("Google", chave)).UtilizadorId);
        Assert.Empty(await host.LerLoginsExternosAsync(id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Remover_LoginAlteradoEntretanto_Responde409ENaoRemove(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var utilizador = await host.CriarUtilizadorAsync();
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        interceptor.Armar<LoginExterno>(EntityState.Modified, async _ =>
        {
            // Entre a leitura e a gravação, outro contexto muda o login (a linha do utilizador está bloqueada pela transacção).
            await using var ambito = host.Servicos.CreateAsyncScope();
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<LoginExterno>()
                .Where(l => l.Id == login.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.Versao, l => l.Versao + 1), TestContext.Current.CancellationToken);
        });

        using var resposta = await RemoverAsync(host, acesso, login.Id);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemConflito);
        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).RemovidoEm);
    }

    [Theory]
    [MemberData(nameof(CasosTodasAsOperacoes))]
    public async Task LoginsExternos_SemToken_Responde401(string sgbd, Operacao operacao)
    {
        await using var host = await CriarAsync(sgbd);
        var chave = NovaChave();

        using var resposta = operacao switch
        {
            Operacao.Associar => await host.PedidoAsync(HttpMethod.Post, Rota, corpo: HostApi.CorpoAssociarLoginExterno("Google", "token", "nonce")),
            Operacao.Listar => await host.PedidoAsync(HttpMethod.Get, Rota),
            _ => await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{Guid.NewGuid()}"),
        };

        Assert.Equal(401, (int)resposta.StatusCode);
        Assert.Empty(await host.LerLoginsExternosAsync("Google", chave));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_ReactivacaoSimultanea_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var (id, acesso) = await EntrarAsync(host);
        var dono = await host.CriarUtilizadorAsync();
        var rival = await host.CriarUtilizadorAsync();
        var removido = await host.GravarLoginExternoAsync(dono.Id, "Google", removido: true);
        interceptor.Armar<LoginExterno>(EntityState.Modified, async _ =>
        {
            // Entre a leitura e a gravação, outra conta reactiva o mesmo login.
            await using var ambito = host.Servicos.CreateAsyncScope();
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<LoginExterno>()
                .Where(l => l.Id == removido.Id)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(l => l.UtilizadorId, rival.Id).SetProperty(l => l.RemovidoEm, (DateTime?)null).SetProperty(l => l.Versao, l => l.Versao + 1),
                    TestContext.Current.CancellationToken);
        });

        using var resposta = await AssociarAsync(host, acesso, "Google", ChaveDe(removido));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemConflito);
        var login = Assert.Single(await host.LerLoginsExternosAsync("Google", ChaveDe(removido)));
        Assert.Equal(rival.Id, login.UtilizadorId);
        Assert.Null(login.RemovidoEm);
        Assert.Empty(await host.LerLoginsExternosAsync(id));
    }

    [Theory]
    [MemberData(nameof(CasosDefeito))]
    public async Task Associar_CamposEmFaltaOuFornecedorDesconhecido_Responde400(string sgbd, Defeito defeito)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var chave = NovaChave();
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, chave);

        // O token e o nonce reais ficam por gastar: se o validador corresse, o nonce gastava-se e a repetição final falhava.
        using var resposta = defeito switch
        {
            Defeito.FornecedorVazio => await host.AssociarLoginExternoAsync(acesso, string.Empty, token, nonce),
            Defeito.TokenVazio => await host.AssociarLoginExternoAsync(acesso, "Google", string.Empty, nonce),
            Defeito.NonceVazio => await host.AssociarLoginExternoAsync(acesso, "Google", token, string.Empty),
            Defeito.CorpoSemCampos => await host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: new StringContent("{}", Encoding.UTF8, "application/json")),
            Defeito.FornecedorDesconhecido => await host.AssociarLoginExternoAsync(acesso, "Github", token, nonce),
            Defeito.FornecedorEmMinusculas => await host.AssociarLoginExternoAsync(acesso, "google", token, nonce),
            Defeito.TokenGrande => await host.AssociarLoginExternoAsync(
                acesso, "Google", host.TokenOidc("Google", nonce, chave, afirmacoes: new Dictionary<string, object> { ["enchimento"] = new string('x', 17 * 1024) }), nonce),
            _ => await host.AssociarLoginExternoAsync(acesso, "Google", token, new string('n', 2048)),
        };

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemCampos);
        Assert.Empty(await host.LerLoginsExternosAsync(id));
        using var repetida = await host.AssociarLoginExternoAsync(acesso, "Google", token, nonce);
        Assert.Equal(201, (int)repetida.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_SubComSubstitutoIsolado_Responde400(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);

        // O validador aceita o sub, mas o Core recusa a chave que não é Unicode válido.
        using var resposta = await AssociarAsync(host, acesso, "Google", "\uD800");

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemRecusado);
        Assert.Empty(await host.LerLoginsExternosAsync(id));
    }

    [Theory]
    [MemberData(nameof(CasosFornecedorDesligado))]
    public async Task Associar_FornecedorSemConfiguracao_Responde404(string sgbd, string fornecedor)
    {
        await using var host = await CriarAsync(sgbd, SemFornecedor(fornecedor));
        var (id, acesso) = await EntrarAsync(host);

        using var resposta = await AssociarAsync(host, acesso, fornecedor, NovaChave());

        await HostApi.ConferirProblemaAsync(resposta, 404, ExigenciaFormaEntrada.Mensagem);
        Assert.Empty(await host.LerLoginsExternosAsync(id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Associar_Facebook_Responde400ComoTokenRecusado(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var nonce = await host.NonceAsync();

        using var resposta = await host.AssociarLoginExternoAsync(acesso, "Facebook", host.TokenOidc("Google", nonce, NovaChave()), nonce);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemRecusado);
        Assert.Empty(await host.LerLoginsExternosAsync(id));
    }

    [Theory]
    [MemberData(nameof(CasosSemSessaoRecente))]
    public async Task LoginsExternos_SemSessaoRecente_Responde403(string sgbd, Operacao operacao)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        var chaveNova = NovaChave();
        var entrada = host.Relogio.Agora;
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, chaveNova);
        host.Relogio.Agora = entrada.AddMinutes(11);

        using var resposta = operacao == Operacao.Associar
            ? await host.AssociarLoginExternoAsync(acesso, "Google", token, nonce)
            : await RemoverAsync(host, acesso, login.Id);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSessao);
        Assert.Equal(login.Id, Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).Id);
        Assert.Null((await host.LerLoginsExternosAsync(utilizador.Id))[0].RemovidoEm);
        Assert.Empty(await host.LerLoginsExternosAsync("Google", chaveNova));
    }

    [Theory]
    [MemberData(nameof(CasosTodasAsOperacoes))]
    public async Task LoginsExternos_PalavraPasseTemporaria_Responde403(string sgbd, Operacao operacao)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        var chaveNova = NovaChave();
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, chaveNova);

        using var resposta = operacao switch
        {
            Operacao.Associar => await host.AssociarLoginExternoAsync(acesso, "Google", token, nonce),
            Operacao.Listar => await host.PedidoAsync(HttpMethod.Get, Rota, acesso),
            _ => await RemoverAsync(host, acesso, login.Id),
        };

        Assert.Equal(403, (int)resposta.StatusCode);
        var intacto = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.Equal(login.Id, intacto.Id);
        Assert.Null(intacto.RemovidoEm);
        Assert.Empty(await host.LerLoginsExternosAsync("Google", chaveNova));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Listar_SoActivosDoUtilizadorEDeFornecedoresLigados(string sgbd)
    {
        await using var host = await CriarAsync(sgbd, SemFornecedor("Apple"));
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var google = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        host.Relogio.Agora = host.Relogio.Agora.AddMinutes(1);
        var microsoft = await host.GravarLoginExternoAsync(utilizador.Id, "Microsoft");
        await host.GravarLoginExternoAsync(utilizador.Id, "Apple");
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", removido: true);
        await host.GravarLoginExternoAsync(outro.Id, "Google");
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var lidos = JsonSerializer.Deserialize(texto, SiGestaoJsonContext.Default.IReadOnlyListRespostaLoginExterno)!;
        Assert.Equal([google.Id, microsoft.Id], lidos.Select(l => l.Id));
        Assert.Equal(["Google", "Microsoft"], lidos.Select(l => l.Fornecedor));
        Assert.DoesNotContain(ChaveDe(google), texto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Remover_ComOutraForma_PreencheRemovidoEmEDevolveTokens(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        var entrada = host.Relogio.Agora;
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;
        host.Relogio.Agora = entrada.AddMinutes(5);

        using var resposta = await RemoverAsync(host, acesso, login.Id);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var tokens = await HostApi.LerAsync(resposta);
        var acessoNovo = tokens.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("refreshToken").GetString()));
        var removido = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.Equal(login.Id, removido.Id);
        Assert.NotNull(removido.RemovidoEm);
        Assert.True(Math.Abs((removido.RemovidoEm.Value - host.Relogio.GetUtcNow().UtcDateTime).TotalSeconds) < 1);
        Assert.NotEqual(antes.CarimboSeguranca, (await host.LerUtilizadorAsync(utilizador.Id))!.CarimboSeguranca);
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
    public async Task Remover_UltimaForma_Responde409ENaoRemove(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.RetirarHashNaBaseAsync(utilizador.Id);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;

        using var resposta = await RemoverAsync(host, acesso, login.Id);

        await HostApi.ConferirProblemaAsync(resposta, 409, UltimaForma);
        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).RemovidoEm);
        Assert.Equal(antes.CarimboSeguranca, (await host.LerUtilizadorAsync(utilizador.Id))!.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(CasosAlheio))]
    public async Task Remover_InexistenteDeOutroRemovidoOuDesligado_Responde404(string sgbd, Alheio caso)
    {
        await using var host = await CriarAsync(sgbd, caso == Alheio.FornecedorDesligado ? SemFornecedor("Apple") : null);
        var (id, acesso) = await EntrarAsync(host);
        var outro = await host.CriarUtilizadorAsync();
        var alvo = caso switch
        {
            Alheio.DeOutroUtilizador => await host.GravarLoginExternoAsync(outro.Id, "Google"),
            Alheio.Removido => await host.GravarLoginExternoAsync(id, "Google", removido: true),
            Alheio.FornecedorDesligado => await host.GravarLoginExternoAsync(id, "Apple"),
            _ => null,
        };
        var antes = (await host.LerUtilizadorAsync(id))!;

        using var resposta = await RemoverAsync(host, acesso, alvo?.Id ?? Guid.NewGuid());

        await HostApi.ConferirProblemaAsync(resposta, 404, MensagemInexistente);
        if (alvo is not null)
        {
            var linha = Assert.Single(await host.LerLoginsExternosAsync(alvo.UtilizadorId));
            Assert.Equal(caso == Alheio.Removido, linha.RemovidoEm is not null);
        }

        Assert.Equal(antes.CarimboSeguranca, (await host.LerUtilizadorAsync(id))!.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task LoginsExternos_Logs_SemTokenNonceNemChave(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var (id, acesso) = await EntrarAsync(host);
        var chave = NovaChave();
        var segredos = new List<string> { chave, Convert.ToBase64String(Encoding.UTF8.GetBytes(chave)), Convert.ToHexString(Encoding.UTF8.GetBytes(chave)) };
        var corpos = new List<string>();

        async Task<HttpResponseMessage> AssociarComSegredosAsync(string sub, string audiencia)
        {
            var nonce = await host.NonceAsync();
            var token = audiencia == "boa"
                ? host.TokenOidc("Google", nonce, sub, "ana@exemplo.test")
                : host.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, audiencia, sub, new Dictionary<string, object> { ["nonce"] = nonce });
            segredos.Add(nonce);
            segredos.Add(token);
            var resposta = await host.AssociarLoginExternoAsync(acesso, "Google", token, nonce);
            corpos.Add(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            return resposta;
        }

        using var associada = await AssociarComSegredosAsync(chave, "boa");
        Assert.Equal(201, (int)associada.StatusCode);
        using var recusada = await AssociarComSegredosAsync(chave, "outra-audiencia");
        Assert.Equal(400, (int)recusada.StatusCode);
        using var repetida = await AssociarComSegredosAsync(chave, "boa");
        Assert.Equal(409, (int)repetida.StatusCode);
        using var lista = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);
        corpos.Add(await lista.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var removida = await RemoverAsync(host, acesso, Assert.Single(await host.LerLoginsExternosAsync(id)).Id);
        Assert.Equal(200, (int)removida.StatusCode);
        corpos.Add(await removida.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.NotEmpty(host.Logs.Registos);
        foreach (var (mensagem, excepcao) in host.Logs.Registos)
        {
            var texto = $"{mensagem} {excepcao}";
            Assert.All(segredos, s => Assert.DoesNotContain(s, texto, StringComparison.Ordinal));
        }

        foreach (var corpo in corpos)
        {
            Assert.All(segredos, s => Assert.DoesNotContain(s, corpo, StringComparison.Ordinal));
        }
    }
}

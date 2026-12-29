using System.Net;
using System.Text;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Externos;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class EntradaExternaTests(ContentoresSgbd contentores)
{
    public enum Associacao
    {
        GoogleGmail,
        GoogleHd,
        Apple,
        MicrosoftXmsEdov,
    }

    public enum NaoGarantido
    {
        GoogleOutroDominioSemHd,
        MicrosoftSemXmsEdov,
    }

    public enum NaoElegivel
    {
        PorConfirmar,
        Inactiva,
        SemConta,
    }

    public enum Recusa
    {
        Assinatura,
        Audiencia,
        Validade,
        NonceReutilizado,
        NonceNaoEmitido,
        Facebook,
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

    private const string Ip = "203.0.113.60";
    private const string MensagemCampos = "Indique o fornecedor, o token e o nonce.";
    private const string MensagemRecusado = "O token do fornecedor não foi aceite. Peça um nonce novo e tente de novo.";
    private const string MensagemNaoAssociada = "Esta conta externa não está associada. Entre de outra forma e associe-a, ou registe-se.";
    private const string MensagemConflito = "A conta foi alterada entretanto. Tente de novo.";

    public static IEnumerable<TheoryDataRow<string, string>> CasosFornecedor => Sgbds.Com("Google", "Apple", "Microsoft");

    public static IEnumerable<TheoryDataRow<string, string>> CasosFornecedorDesligado => Sgbds.Com("Apple", "Microsoft", "Facebook");

    public static IEnumerable<TheoryDataRow<string, Associacao>> CasosAssociacao =>
        Sgbds.Com(Associacao.GoogleGmail, Associacao.GoogleHd, Associacao.Apple, Associacao.MicrosoftXmsEdov);

    public static IEnumerable<TheoryDataRow<string, NaoGarantido>> CasosNaoGarantido =>
        Sgbds.Com(NaoGarantido.GoogleOutroDominioSemHd, NaoGarantido.MicrosoftSemXmsEdov);

    public static IEnumerable<TheoryDataRow<string, NaoElegivel>> CasosNaoElegivel =>
        Sgbds.Com(NaoElegivel.PorConfirmar, NaoElegivel.Inactiva, NaoElegivel.SemConta);

    public static IEnumerable<TheoryDataRow<string, Recusa>> CasosRecusa =>
        Sgbds.Com(Recusa.Assinatura, Recusa.Audiencia, Recusa.Validade, Recusa.NonceReutilizado, Recusa.NonceNaoEmitido, Recusa.Facebook);

    public static IEnumerable<TheoryDataRow<string, Defeito>> CasosDefeito =>
        Sgbds.Com(
            Defeito.FornecedorVazio, Defeito.TokenVazio, Defeito.NonceVazio, Defeito.CorpoSemCampos,
            Defeito.FornecedorDesconhecido, Defeito.FornecedorEmMinusculas, Defeito.TokenGrande, Defeito.NonceGrande);

    // Conta de um fornecedor: a chave que fica gravada, o sub do token e as afirmações próprias do fornecedor (a Microsoft leva o oid; a chave é «{tid}:{oid}»).
    private sealed record Conta(string Fornecedor, string Chave, string Sub, Dictionary<string, object> Afirmacoes);

    private static Conta NovaConta(string fornecedor, params (string Nome, object Valor)[] afirmacoes)
    {
        var extras = afirmacoes.ToDictionary(a => a.Nome, a => a.Valor);
        if (fornecedor != "Microsoft")
        {
            var sub = Guid.NewGuid().ToString("N");
            return new Conta(fornecedor, sub, sub, extras);
        }

        var oid = Guid.NewGuid().ToString("D");
        extras["oid"] = oid;
        return new Conta(fornecedor, $"{HostApi.InquilinoMicrosoftDeTeste}:{oid}", Guid.NewGuid().ToString("N"), extras);
    }

    private static string Gmail() => $"{Guid.NewGuid():N}@gmail.com";

    private static string Empresa() => $"{Guid.NewGuid():N}@empresa.test";

    private Task<HostApi> CriarAsync(string sgbd, IReadOnlyDictionary<string, string?>? configuracao = null, IInterceptor? interceptor = null, bool email = false) =>
        HostApi.CriarAsync(
            contentores,
            sgbd,
            interceptor is null ? null : s => s.AddSingleton<IInterceptor>(interceptor),
            email: email,
            configuracao: configuracao ?? HostApi.ConfiguracaoFormasEntrada);

    private static Dictionary<string, string?> SemFornecedor(string fornecedor) =>
        HostApi.ConfiguracaoFormasEntrada.Where(p => !p.Key.StartsWith($"Identidade:Externos:{fornecedor}:", StringComparison.Ordinal)).ToDictionary(p => p.Key, p => p.Value);

    // Utilizador com o email dado (confirmado ou não).
    private static async Task<Utilizador> UtilizadorAsync(HostApi host, string? email = null, bool confirmado = false)
    {
        var utilizador = await host.CriarUtilizadorAsync(email: email);
        if (confirmado)
        {
            await host.ConfirmarEmailAsync(utilizador.Id);
        }

        return utilizador;
    }

    // Pede um nonce, emite o token do fornecedor com ele e envia a entrada.
    private static async Task<HttpResponseMessage> EntrarAsync(HostApi host, Conta conta, string? email = null, string? ip = null)
    {
        var nonce = await host.NonceAsync();
        return await host.EntrarExternoAsync(conta.Fornecedor, host.TokenOidc(conta.Fornecedor, nonce, conta.Sub, email, conta.Afirmacoes), nonce, ip);
    }

    // Põe falhas directamente no contador do IP de teste, sem passar por pedidos.
    private static void PorFalhas(HostApi host, int vezes)
    {
        var contador = host.Servicos.GetRequiredService<LimitesPedidos>().FalhasEntrada;
        for (var i = 0; i < vezes; i++)
        {
            contador.Reservar(ChaveIp.De(IPAddress.Parse(Ip)), out _)!.Contar();
        }
    }

    // Com 19 falhas postas, uma falha que contou é a 20.ª e o pedido seguinte responde 429; uma que não contou deixa-o passar (401).
    private static async Task<bool> ContouAsync(HostApi host)
    {
        using var seguinte = await host.EntrarExternoAsync("Google", "token-invalido", "nonce-invalido", Ip);
        Assert.True(seguinte.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests, $"Estado inesperado: {(int)seguinte.StatusCode}");
        return seguinte.StatusCode == HttpStatusCode.TooManyRequests;
    }

    private static async Task<string> LerAcessoAsync(HttpResponseMessage resposta)
    {
        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("refreshToken").GetString()));
        return corpo.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task ConferirEntraAsync(HostApi host, HttpResponseMessage resposta)
    {
        var acesso = await LerAcessoAsync(resposta);
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        Assert.Equal(200, (int)eu.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosFornecedor))]
    public async Task EntrarExterno_LoginAssociado_DevolveTokensEActualizaUltimaUtilizacao(string sgbd, string fornecedor)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await UtilizadorAsync(host);
        var conta = NovaConta(fornecedor);
        var login = await host.GravarLoginExternoAsync(utilizador.Id, fornecedor, chave: conta.Chave);
        Assert.Null(login.UltimaUtilizacaoEm);
        host.Relogio.Agora = host.Relogio.Agora.AddMinutes(5);

        using var resposta = await EntrarAsync(host, conta);

        await ConferirEntraAsync(host, resposta);
        var gravado = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.Equal(login.Id, gravado.Id);
        Assert.NotNull(gravado.UltimaUtilizacaoEm);
        Assert.True(Math.Abs((gravado.UltimaUtilizacaoEm.Value - host.Relogio.GetUtcNow().UtcDateTime).TotalSeconds) < 1);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_UtilizadorInactivo_Responde401EConta(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await UtilizadorAsync(host);
        var conta = NovaConta("Google");
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", chave: conta.Chave);
        await host.DesactivarAsync(utilizador.Id);
        PorFalhas(host, 19);

        using var resposta = await EntrarAsync(host, conta, ip: Ip);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemNaoAssociada);
        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).UltimaUtilizacaoEm);
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_LoginRemovido_Responde401SemAssociar(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var utilizador = await UtilizadorAsync(host, email, confirmado: true);
        var conta = NovaConta("Google", ("email_verified", true));
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", removido: true, chave: conta.Chave);
        PorFalhas(host, 19);

        // O token é garantido e o email é o da conta confirmada, mas o par existe removido: ninguém o ganha por aqui.
        using var resposta = await EntrarAsync(host, conta, email, Ip);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemNaoAssociada);
        var linha = Assert.Single(await host.LerLoginsExternosAsync("Google", conta.Chave));
        Assert.Equal(utilizador.Id, linha.UtilizadorId);
        Assert.NotNull(linha.RemovidoEm);
        Assert.Null(linha.UltimaUtilizacaoEm);
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(CasosAssociacao))]
    public async Task EntrarExterno_AssociacaoAutomatica_AssociaAvisaEEntra(string sgbd, Associacao caso)
    {
        await using var host = await CriarAsync(sgbd, email: true);
        var email = caso == Associacao.GoogleGmail ? Gmail() : Empresa();
        var utilizador = await UtilizadorAsync(host, email, confirmado: true);
        (string, (string, object)[]) escolha = caso switch
        {
            Associacao.GoogleGmail => ("Google", [("email_verified", true)]),
            Associacao.GoogleHd => ("Google", [("email_verified", true), ("hd", "empresa.test")]),
            Associacao.Apple => ("Apple", [("email_verified", "true")]),
            _ => ("Microsoft", [("xms_edov", true)]),
        };
        var (fornecedor, afirmacoes) = escolha;
        var conta = NovaConta(fornecedor, afirmacoes);

        using var resposta = await EntrarAsync(host, conta, email);

        await ConferirEntraAsync(host, resposta);
        var login = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.Equal(fornecedor, login.Fornecedor);
        Assert.Equal(conta.Chave, Encoding.UTF8.GetString(login.ChaveFornecedor));
        Assert.Equal(email, login.Email);
        Assert.Null(login.RemovidoEm);
        var ct = TestContext.Current.CancellationToken;
        var aviso = await host.Email!.EsperarAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
        Assert.Equal("forma-entrada-associada", aviso.Tipo);
        Assert.Equal(email, aviso.Destinatario, ignoreCase: true);
        Assert.Single(host.Email.Mensagens);
    }

    [Theory]
    [MemberData(nameof(CasosNaoGarantido))]
    public async Task EntrarExterno_EmailNaoGarantido_Responde401SemAssociar(string sgbd, NaoGarantido caso)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Empresa();
        var utilizador = await UtilizadorAsync(host, email, confirmado: true);
        var conta = caso == NaoGarantido.GoogleOutroDominioSemHd ? NovaConta("Google", ("email_verified", true)) : NovaConta("Microsoft");
        PorFalhas(host, 19);

        using var resposta = await EntrarAsync(host, conta, email, Ip);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemNaoAssociada);
        Assert.Empty(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.Empty(await host.LerLoginsExternosAsync(conta.Fornecedor, conta.Chave));
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(CasosNaoElegivel))]
    public async Task EntrarExterno_ContaNaoElegivel_Responde401SemAssociar(string sgbd, NaoElegivel caso)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        Utilizador? utilizador = null;
        if (caso != NaoElegivel.SemConta)
        {
            utilizador = await UtilizadorAsync(host, email, confirmado: caso == NaoElegivel.Inactiva);
        }

        if (caso == NaoElegivel.Inactiva)
        {
            await host.DesactivarAsync(utilizador!.Id);
        }

        var conta = NovaConta("Google", ("email_verified", true));
        PorFalhas(host, 19);

        using var resposta = await EntrarAsync(host, conta, email, Ip);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemNaoAssociada);
        Assert.Empty(await host.LerLoginsExternosAsync("Google", conta.Chave));
        if (utilizador is not null)
        {
            Assert.Empty(await host.LerLoginsExternosAsync(utilizador.Id));
        }

        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(CasosRecusa))]
    public async Task EntrarExterno_TokenRecusado_Responde401EConta(string sgbd, Recusa caso)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await UtilizadorAsync(host);
        var conta = NovaConta("Google");
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", chave: conta.Chave);
        PorFalhas(host, 19);
        var nonce = await host.NonceAsync();
        var token = caso switch
        {
            Recusa.Audiencia => host.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "outra-audiencia", conta.Sub, new Dictionary<string, object> { ["nonce"] = nonce }),
            Recusa.Validade => host.TokenOidc("Google", nonce, conta.Sub, emitidoEm: DateTimeOffset.UtcNow.AddHours(-3)),
            Recusa.NonceNaoEmitido => host.TokenOidc("Google", "nonce-que-nunca-foi-emitido", conta.Sub),
            _ => host.TokenOidc("Google", nonce, conta.Sub),
        };
        var fornecedor = caso == Recusa.Facebook ? "Facebook" : "Google";
        if (caso == Recusa.Assinatura)
        {
            using var outro = new EmissorOidcFalso();
            token = HostApi.TokenOidc(outro, "Google", nonce, conta.Sub);
        }

        if (caso == Recusa.NonceNaoEmitido)
        {
            nonce = "nonce-que-nunca-foi-emitido";
        }

        if (caso == Recusa.NonceReutilizado)
        {
            using var primeira = await host.EntrarExternoAsync("Google", token, nonce, Ip);
            Assert.Equal(200, (int)primeira.StatusCode);
            token = host.TokenOidc("Google", nonce, conta.Sub);
        }

        using var resposta = await host.EntrarExternoAsync(fornecedor, token, nonce, Ip);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemRecusado);
        var login = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.Equal(caso == Recusa.NonceReutilizado, login.UltimaUtilizacaoEm is not null);
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(CasosDefeito))]
    public async Task EntrarExterno_CamposEmFalta_Responde400SemContar(string sgbd, Defeito defeito)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await UtilizadorAsync(host);
        var conta = NovaConta("Google");
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", chave: conta.Chave);
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, conta.Sub);
        PorFalhas(host, 19);

        // O token e o nonce reais ficam por gastar: se o validador corresse, o nonce gastava-se e a repetição final falhava.
        using var resposta = defeito switch
        {
            Defeito.FornecedorVazio => await host.EntrarExternoAsync(string.Empty, token, nonce, Ip),
            Defeito.TokenVazio => await host.EntrarExternoAsync("Google", string.Empty, nonce, Ip),
            Defeito.NonceVazio => await host.EntrarExternoAsync("Google", token, string.Empty, Ip),
            Defeito.CorpoSemCampos => await host.Cliente.SendAsync(
                new HttpRequestMessage(HttpMethod.Post, "/v1/seguranca/autenticacao/externo")
                {
                    Content = new StringContent("{}", Encoding.UTF8, "application/json"),
                    Headers = { { IpTeste.Cabecalho, Ip } },
                },
                TestContext.Current.CancellationToken),
            Defeito.FornecedorDesconhecido => await host.EntrarExternoAsync("Github", token, nonce, Ip),
            Defeito.FornecedorEmMinusculas => await host.EntrarExternoAsync("google", token, nonce, Ip),
            Defeito.TokenGrande => await host.EntrarExternoAsync(
                "Google", host.TokenOidc("Google", nonce, conta.Sub, afirmacoes: new Dictionary<string, object> { ["enchimento"] = new string('x', 17 * 1024) }), nonce, Ip),
            _ => await host.EntrarExternoAsync("Google", token, new string('n', 2048), Ip),
        };

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemCampos);
        // Sem contar: com 19 falhas postas, a repetição ainda passa o limite e entra.
        using var repetida = await host.EntrarExternoAsync("Google", token, nonce, Ip);
        await ConferirEntraAsync(host, repetida);
    }

    [Theory]
    [MemberData(nameof(CasosFornecedorDesligado))]
    public async Task EntrarExterno_FornecedorSemConfiguracao_Responde404(string sgbd, string fornecedor)
    {
        await using var host = await CriarAsync(sgbd, SemFornecedor(fornecedor));
        var utilizador = await UtilizadorAsync(host);
        var conta = NovaConta(fornecedor);
        await host.GravarLoginExternoAsync(utilizador.Id, fornecedor, chave: conta.Chave);
        PorFalhas(host, 19);

        using var resposta = await EntrarAsync(host, conta, ip: Ip);

        await HostApi.ConferirProblemaAsync(resposta, 404, ExigenciaFormaEntrada.Mensagem);
        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).UltimaUtilizacaoEm);
        Assert.False(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_ContaBloqueada_EntraSemMexerNoBloqueio(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await UtilizadorAsync(host);
        var conta = NovaConta("Google");
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", chave: conta.Chave);
        await host.BloquearAsync(utilizador.Id);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;

        using var resposta = await EntrarAsync(host, conta);

        await ConferirEntraAsync(host, resposta);
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.NotNull(depois.BloqueadoAte);
        Assert.Equal(antes.BloqueadoAte, depois.BloqueadoAte);
        Assert.Equal(5, depois.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_ParGravadoEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var email = Gmail();
        var utilizador = await UtilizadorAsync(host, email, confirmado: true);
        var rival = await UtilizadorAsync(host);
        var conta = NovaConta("Google", ("email_verified", true));
        PorFalhas(host, 19);
        interceptor.Armar<LoginExterno>(EntityState.Added, async _ =>
        {
            // Entre a leitura e a gravação, outra conta grava o mesmo par.
            await using var ambito = host.Servicos.CreateAsyncScope();
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            contexto.Add(new LoginExterno(rival.Id, "Google", conta.Chave, null, host.Relogio.GetUtcNow().UtcDateTime));
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        using var resposta = await EntrarAsync(host, conta, email, Ip);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemConflito);
        Assert.Equal(rival.Id, Assert.Single(await host.LerLoginsExternosAsync("Google", conta.Chave)).UtilizadorId);
        Assert.Empty(await host.LerLoginsExternosAsync(utilizador.Id));
        // Com um nonce novo, o par gravado é o do rival: entra por ele (o tracker não ficou com a linha falhada).
        using var seguinte = await EntrarAsync(host, conta, email, Ip);
        await ConferirEntraAsync(host, seguinte);
        Assert.False(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_ParGravadoEntreAsLeituras_Responde409(string sgbd)
    {
        var interceptor = new AntesDeConsultar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var email = Gmail();
        var utilizador = await UtilizadorAsync(host, email, confirmado: true);
        var rival = await UtilizadorAsync(host);
        var conta = NovaConta("Google", ("email_verified", true));
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, conta.Sub, email, conta.Afirmacoes);
        PorFalhas(host, 19);
        // A 1.ª consulta a LoginExterno é a do caso 2, a 2.ª a do UserManager (par livre); a 3.ª é a do store, depois de outro pedido gravar o par.
        interceptor.Armar("LoginExterno", 3, async () =>
        {
            await using var ambito = host.Servicos.CreateAsyncScope();
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            contexto.Add(new LoginExterno(rival.Id, "Google", conta.Chave, null, host.Relogio.GetUtcNow().UtcDateTime));
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        using var resposta = await host.EntrarExternoAsync("Google", token, nonce, Ip);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemConflito);
        Assert.Equal(rival.Id, Assert.Single(await host.LerLoginsExternosAsync("Google", conta.Chave)).UtilizadorId);
        Assert.Empty(await host.LerLoginsExternosAsync(utilizador.Id));
        using var seguinte = await EntrarAsync(host, conta, email, Ip);
        await ConferirEntraAsync(host, seguinte);
        Assert.False(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_ParGravadoERemovidoEntreAsLeituras_Responde409SemReactivar(string sgbd)
    {
        var interceptor = new AntesDeConsultar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var email = Gmail();
        var utilizador = await UtilizadorAsync(host, email, confirmado: true);
        var rival = await UtilizadorAsync(host);
        var conta = NovaConta("Google", ("email_verified", true));
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, conta.Sub, email, conta.Afirmacoes);
        PorFalhas(host, 19);
        // A 3.ª consulta a LoginExterno é a do store: antes dela, outro pedido grava o par e remove-o.
        interceptor.Armar("LoginExterno", 3, () => host.GravarLoginExternoAsync(rival.Id, "Google", removido: true, chave: conta.Chave));

        using var resposta = await host.EntrarExternoAsync("Google", token, nonce, Ip);

        await ConferirRemovidoSemReactivarAsync(host, resposta, conta, email, utilizador.Id, rival.Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_ParGravadoERemovidoAntesDeGravar_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var email = Gmail();
        var utilizador = await UtilizadorAsync(host, email, confirmado: true);
        var rival = await UtilizadorAsync(host);
        var conta = NovaConta("Google", ("email_verified", true));
        PorFalhas(host, 19);
        // Entre a leitura do store e a gravação, outro pedido grava o par e remove-o.
        interceptor.Armar<LoginExterno>(EntityState.Added, _ => host.GravarLoginExternoAsync(rival.Id, "Google", removido: true, chave: conta.Chave));

        using var resposta = await EntrarAsync(host, conta, email, Ip);

        await ConferirRemovidoSemReactivarAsync(host, resposta, conta, email, utilizador.Id, rival.Id);
    }

    // 409 sem contar; o par fica do rival e removido, sem alteração auditada, e a entrada seguinte já não o ganha.
    private static async Task ConferirRemovidoSemReactivarAsync(HostApi host, HttpResponseMessage resposta, Conta conta, string email, Guid utilizadorId, Guid rivalId)
    {
        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemConflito);
        var linha = Assert.Single(await host.LerLoginsExternosAsync("Google", conta.Chave));
        Assert.Equal(rivalId, linha.UtilizadorId);
        Assert.NotNull(linha.RemovidoEm);
        Assert.Equal("Criacao", Assert.Single(await host.LerRegistosAsync(r => r.EntidadeId == linha.Id)).Accao);
        Assert.Empty(await host.LerLoginsExternosAsync(utilizadorId));
        // Com 19 falhas postas, se o 409 tivesse contado, a resposta seria 429.
        using var seguinte = await EntrarAsync(host, conta, email, Ip);
        await HostApi.ConferirProblemaAsync(seguinte, 401, MensagemNaoAssociada);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_LoginRemovidoEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var utilizador = await UtilizadorAsync(host);
        var conta = NovaConta("Google");
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Google", chave: conta.Chave);
        PorFalhas(host, 19);
        interceptor.Armar<LoginExterno>(EntityState.Modified, async _ =>
        {
            // Entre a leitura e a gravação, outro contexto remove o login (e soma a versão).
            var removidoEm = host.Relogio.GetUtcNow().UtcDateTime;
            await host.AlterarNaBaseAsync<LoginExterno>(login.Id, l => l.Entity.Remover(removidoEm));
        });

        using var resposta = await EntrarAsync(host, conta, ip: Ip);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemConflito);
        var gravado = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.NotNull(gravado.RemovidoEm);
        Assert.Null(gravado.UltimaUtilizacaoEm);
        // Com um nonce novo, o login está removido: responde como o estado gravado.
        using var seguinte = await EntrarAsync(host, conta, ip: Ip);
        await HostApi.ConferirProblemaAsync(seguinte, 401, MensagemNaoAssociada);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_CriterioCinco_DePontaAPonta(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var utilizador = await UtilizadorAsync(host, email, confirmado: true);
        var conta = NovaConta("Google", ("email_verified", true));
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, conta.Sub, email, conta.Afirmacoes);

        using var primeira = await host.EntrarExternoAsync("Google", token, nonce);
        using var repetida = await host.EntrarExternoAsync("Google", token, nonce);

        await ConferirEntraAsync(host, primeira);
        await HostApi.ConferirProblemaAsync(repetida, 401, MensagemRecusado);
        Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        var outroEmail = Empresa();
        var outro = await UtilizadorAsync(host, outroEmail, confirmado: true);
        var contaOutra = NovaConta("Google", ("email_verified", true));

        using var semHd = await EntrarAsync(host, contaOutra, outroEmail);

        await HostApi.ConferirProblemaAsync(semHd, 401, MensagemNaoAssociada);
        Assert.Empty(await host.LerLoginsExternosAsync(outro.Id));
        Assert.Empty(await host.LerLoginsExternosAsync("Google", contaOutra.Chave));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_Logs_SemTokenNonceNemChave(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        await UtilizadorAsync(host, email, confirmado: true);
        var conta = NovaConta("Google", ("email_verified", true));
        var segredos = new List<string> { conta.Chave, Convert.ToBase64String(Encoding.UTF8.GetBytes(conta.Chave)), Convert.ToHexString(Encoding.UTF8.GetBytes(conta.Chave)) };
        var corpos = new List<string>();

        async Task<HttpResponseMessage> EntrarComSegredosAsync(string audiencia)
        {
            var nonce = await host.NonceAsync();
            var token = audiencia == "boa"
                ? host.TokenOidc("Google", nonce, conta.Sub, email, conta.Afirmacoes)
                : host.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, audiencia, conta.Sub, new Dictionary<string, object> { ["nonce"] = nonce });
            segredos.Add(nonce);
            segredos.Add(token);
            var resposta = await host.EntrarExternoAsync("Google", token, nonce);
            corpos.Add(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            return resposta;
        }

        using var associada = await EntrarComSegredosAsync("boa");
        Assert.Equal(200, (int)associada.StatusCode);
        using var recusada = await EntrarComSegredosAsync("outra-audiencia");
        Assert.Equal(401, (int)recusada.StatusCode);
        using var segunda = await EntrarComSegredosAsync("boa");
        Assert.Equal(200, (int)segunda.StatusCode);

        Assert.NotEmpty(host.Logs.Registos);
        foreach (var (mensagem, excepcao) in host.Logs.Registos)
        {
            var texto = $"{mensagem} {excepcao}";
            Assert.All(segredos, s => Assert.DoesNotContain(s, texto, StringComparison.Ordinal));
        }

        // Os corpos de 401 não levam o token, o nonce nem a chave (os de 200 levam os tokens do siGestão, que são outros).
        Assert.All(corpos, c => Assert.All(segredos, s => Assert.DoesNotContain(s, c, StringComparison.Ordinal)));
    }
}

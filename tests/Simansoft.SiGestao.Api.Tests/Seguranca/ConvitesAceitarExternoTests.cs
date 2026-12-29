using System.Text;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Api.Tests.Externos;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public partial class ConvitesTests
{
    public enum DivergenciaEmail
    {
        OutroEmail,
        SemEmail,
        GoogleSemHdNoutroDominio,
    }

    public enum CorridaExterna
    {
        ParInserido,
        ParReactivado,
    }

    public enum ExternoMau
    {
        FornecedorVazio,
        TokenVazio,
        NonceVazio,
        FornecedorDesconhecido,
        ChaveAcesso,
        TokenAlterado,
        NonceReutilizado,
        NonceNaoEmitido,
        Facebook,
    }

    private const string MensagemCamposExterno = "Indique o fornecedor, o token e o nonce.";
    private const string MensagemRecusadoExterno = "O token do fornecedor não foi aceite. Peça um nonce novo e tente de novo.";
    private const string MensagemJaAssociadaExterno = "Esta conta externa já está associada.";
    private const string MensagemPalavraPasseOuFornecedor = "Indique a palavra-passe ou o fornecedor, não os dois.";
    private const string MensagemIndiqueNome = "Indique o nome.";

    public static IEnumerable<TheoryDataRow<string, string>> CasosFornecedorExterno => Sgbds.Com("Google", "Apple", "Microsoft");

    public static IEnumerable<TheoryDataRow<string, string>> CasosFornecedorExternoDesligado => Sgbds.Com("Google", "Apple", "Microsoft", "Facebook");

    public static IEnumerable<TheoryDataRow<string, DivergenciaEmail>> CasosDivergenciaEmail =>
        Sgbds.Com(DivergenciaEmail.OutroEmail, DivergenciaEmail.SemEmail, DivergenciaEmail.GoogleSemHdNoutroDominio);

    public static IEnumerable<TheoryDataRow<string, CorridaExterna>> CasosCorridaExterna => Sgbds.Com(CorridaExterna.ParInserido, CorridaExterna.ParReactivado);

    public static IEnumerable<TheoryDataRow<string, ExternoMau>> CasosExternoMau =>
        Sgbds.Com(
            ExternoMau.FornecedorVazio, ExternoMau.TokenVazio, ExternoMau.NonceVazio, ExternoMau.FornecedorDesconhecido, ExternoMau.ChaveAcesso,
            ExternoMau.TokenAlterado, ExternoMau.NonceReutilizado, ExternoMau.NonceNaoEmitido, ExternoMau.Facebook);

    private sealed record ContaExterna(string Fornecedor, string Chave, string Sub, Dictionary<string, object> Afirmacoes);

    // Todos os `sub` são novos: a base é partilhada. A Microsoft leva a chave «{tid}:{oid}».
    private static ContaExterna NovaContaExterna(string fornecedor)
    {
        if (fornecedor != "Microsoft")
        {
            var sub = Guid.NewGuid().ToString("N");
            return new ContaExterna(fornecedor, sub, sub, []);
        }

        var oid = Guid.NewGuid().ToString("D");
        return new ContaExterna(fornecedor, $"{HostApi.InquilinoMicrosoftDeTeste}:{oid}", Guid.NewGuid().ToString("N"), new Dictionary<string, object> { ["oid"] = oid });
    }

    private Task<HostApi> CriarExternoAsync(string sgbd, string? semFornecedor = null, IInterceptor? interceptor = null, bool repeticao = false)
    {
        var configuracao = HostApi.ConfiguracaoFormasEntrada
            .Where(p => semFornecedor is null || !p.Key.StartsWith($"Identidade:Externos:{semFornecedor}:", StringComparison.Ordinal))
            .ToDictionary(p => p.Key, p => p.Value);
        return HostApi.CriarAsync(contentores, sgbd, interceptor is null ? null : s => s.AddSingleton(interceptor), repeticao: repeticao, email: true, configuracao: configuracao);
    }

    // Pede um nonce novo e emite o token do fornecedor com ele.
    private static async Task<PedidoAssociarLoginExterno> ExternoAsync(HostApi host, ContaExterna conta, string? emailDoToken)
    {
        var nonce = await host.NonceAsync();
        return new PedidoAssociarLoginExterno(conta.Fornecedor, host.TokenOidc(conta.Fornecedor, nonce, conta.Sub, emailDoToken, conta.Afirmacoes), nonce);
    }

    private static string AlterarMeio(string token)
    {
        var i = token.Length / 2;
        return token[..i] + (token[i] == 'A' ? 'B' : 'A') + token[(i + 1)..];
    }

    private static async Task ConferirConviteIntactoAsync(HostApi host, AcessosTests.Cenario c, Convite antes)
    {
        var depois = await LerConviteGuardadoAsync(host, c.Empresa, antes.Id);
        Assert.Equal((EstadoConvite.Pendente, antes.Versao), (depois.Estado, depois.Versao));
    }

    [Theory]
    [MemberData(nameof(CasosFornecedorExterno))]
    public async Task Aceitar_ExternoEmailSemConta_CriaContaSemPalavraPasseComLogin(string sgbd, string fornecedor)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var conta = NovaContaExterna(fornecedor);
        var externo = await ExternoAsync(host, conta, email);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        var acessoToken = corpo.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("refreshToken").GetString()));
        var criada = (await LerContaAsync(host, email))!;
        Assert.Null(criada.HashPalavraPasse);
        Assert.True(criada.EmailConfirmado);
        var login = Assert.Single(await host.LerLoginsExternosAsync(criada.Id));
        Assert.Equal(fornecedor, login.Fornecedor);
        Assert.Equal(conta.Chave, Encoding.UTF8.GetString(login.ChaveFornecedor));
        Assert.Null(login.RemovidoEm);
        Assert.Equal(c.PerfilConsulta.Id, (await host.LerAcessoAsync(c.Empresa, criada.Id)).PerfilId);
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoToken);
        Assert.Equal(200, (int)eu.StatusCode);
        // Com um nonce novo, o par gravado entra pelo caso 2.
        var seguinte = await ExternoAsync(host, conta, email);
        using var entrada = await host.EntrarExternoAsync(fornecedor, seguinte.Token, seguinte.Nonce);
        Assert.Equal(200, (int)entrada.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosDivergenciaEmail))]
    public async Task Aceitar_ExternoEmailDoTokenDiferente_ContaFicaComEmailDoConvite(string sgbd, DivergenciaEmail caso)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (_, token) = await ConvidarComTokenAsync(host, c, email);
        var conta = NovaContaExterna("Google");
        var emailDoToken = caso switch
        {
            DivergenciaEmail.OutroEmail => $"{Guid.NewGuid():N}@gmail.com",
            DivergenciaEmail.SemEmail => null,
            _ => $"{Guid.NewGuid():N}@empresa.test",
        };
        var externo = await ExternoAsync(host, conta, emailDoToken);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        Assert.Equal(200, (int)resposta.StatusCode);
        var criada = (await LerContaAsync(host, email))!;
        Assert.Equal(email, criada.Email);
        Assert.True(criada.EmailConfirmado);
        var login = Assert.Single(await host.LerLoginsExternosAsync(criada.Id));
        if (caso == DivergenciaEmail.GoogleSemHdNoutroDominio)
        {
            // O email sem garantia pode guardar-se ou não; nunca o do convite.
            Assert.True(login.Email is null || login.Email == emailDoToken);
        }
        else
        {
            Assert.Equal(emailDoToken, login.Email);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoParRemovido_ReactivaParaContaNova(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var conta = NovaContaExterna("Google");
        var outro = await host.CriarUtilizadorAsync();
        var removido = await host.GravarLoginExternoAsync(outro.Id, "Google", removido: true, chave: conta.Sub);
        var externo = await ExternoAsync(host, conta, email);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        Assert.Equal(200, (int)resposta.StatusCode);
        var criada = (await LerContaAsync(host, email))!;
        var linha = Assert.Single(await host.LerLoginsExternosAsync("Google", conta.Chave));
        Assert.Equal(removido.Id, linha.Id);
        Assert.Equal(criada.Id, linha.UtilizadorId);
        Assert.Null(linha.RemovidoEm);
        // #156: o dono anterior perde o rasto do login.
        Assert.Empty(await host.LerLoginsExternosAsync(outro.Id));
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoParActivoDeOutroUtilizador_Responde409(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        var conta = NovaContaExterna("Google");
        var dono = await host.CriarUtilizadorAsync();
        var existente = await host.GravarLoginExternoAsync(dono.Id, "Google", chave: conta.Sub);
        var externo = await ExternoAsync(host, conta, email);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemJaAssociadaExterno);
        Assert.Null(await LerContaAsync(host, email));
        await ConferirConviteIntactoAsync(host, c, guardado);
        var linha = Assert.Single(await host.LerLoginsExternosAsync("Google", conta.Chave));
        Assert.Equal((existente.Id, dono.Id), (linha.Id, linha.UtilizadorId));
        Assert.Null(linha.RemovidoEm);
    }

    [Theory]
    [MemberData(nameof(CasosCorridaExterna))]
    public async Task Aceitar_ExternoParGravadoEntretanto_Responde409(string sgbd, CorridaExterna caso)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarExternoAsync(sgbd, interceptor: interceptor);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        var conta = NovaContaExterna("Google");
        var rival = await host.CriarUtilizadorAsync();
        if (caso == CorridaExterna.ParInserido)
        {
            // Entre a verificação e a gravação, outro pedido grava o mesmo par, activo.
            interceptor.Armar<LoginExterno>(EntityState.Added, _ => host.GravarLoginExternoAsync(rival.Id, "Google", chave: conta.Sub));
        }
        else
        {
            var dono = await host.CriarUtilizadorAsync();
            var removido = await host.GravarLoginExternoAsync(dono.Id, "Google", removido: true, chave: conta.Sub);
            interceptor.Armar<LoginExterno>(EntityState.Modified, async _ =>
            {
                // Entre a leitura e a gravação, outra conta reactiva o mesmo login.
                await host.AlterarNaBaseAsync<LoginExterno>(removido.Id, l => l.Entity.Reactivar(rival.Id, host.Relogio.GetUtcNow().UtcDateTime));
            });
        }

        var externo = await ExternoAsync(host, conta, email);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemCorrida);
        Assert.Null(await LerContaAsync(host, email));
        await ConferirConviteIntactoAsync(host, c, guardado);
        var linha = Assert.Single(await host.LerLoginsExternosAsync("Google", conta.Chave));
        Assert.Equal(rival.Id, linha.UtilizadorId);
        Assert.Null(linha.RemovidoEm);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoContaConfirmada_IgnoraBloco(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        var (convite, token) = await ConvidarComTokenAsync(host, c, existente.Email);
        await host.ConfirmarEmailAsync(existente.Id);
        var antes = (await host.LerUtilizadorAsync(existente.Id))!;
        var conta = NovaContaExterna("Google");
        var externo = await ExternoAsync(host, conta, existente.Email);

        using var resposta = await AceitarLinkAsync(host, token, "Outro Nome", null, externo);

        Assert.Equal(200, (int)resposta.StatusCode);
        Assert.Equal(string.Empty, await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(c.PerfilConsulta.Id, (await host.LerAcessoAsync(c.Empresa, existente.Id)).PerfilId);
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);
        Assert.Empty(await host.LerLoginsExternosAsync("Google", conta.Chave));
        Assert.Empty(await host.LerLoginsExternosAsync(existente.Id));
        var depois = (await host.LerUtilizadorAsync(existente.Id))!;
        Assert.Equal((antes.Versao, antes.Nome, antes.HashPalavraPasse), (depois.Versao, depois.Nome, depois.HashPalavraPasse));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoInvalidoComContaConfirmada_Responde400(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        var (convite, token) = await ConvidarComTokenAsync(host, c, existente.Email);
        await host.ConfirmarEmailAsync(existente.Id);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        var externo = await ExternoAsync(host, NovaContaExterna("Google"), existente.Email);

        using var resposta = await AceitarLinkAsync(host, token, null, null, externo with { Token = AlterarMeio(externo.Token) });

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemRecusadoExterno);
        Assert.DoesNotContain(await host.LerAcessosAsync(c.Empresa), a => a.UtilizadorId == existente.Id);
        await ConferirConviteIntactoAsync(host, c, guardado);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoComPalavraPasse_Responde400(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        var externo = await ExternoAsync(host, NovaContaExterna("Google"), email);

        using var resposta = await AceitarLinkAsync(host, token, "Ana Nova", PalavraPasseNova, externo);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemPalavraPasseOuFornecedor);
        Assert.Null(await LerContaAsync(host, email));
        await ConferirConviteIntactoAsync(host, c, guardado);
        // Recusado antes de validar: o nonce não se gastou, e o mesmo pedido sem palavra-passe passa.
        using var repetida = await AceitarLinkAsync(host, token, "Ana Nova", null, externo);
        Assert.Equal(200, (int)repetida.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoSemNome_Responde400(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        var conta = NovaContaExterna("Google");
        var externo = await ExternoAsync(host, conta, email);

        using var resposta = await AceitarLinkAsync(host, token, null, null, externo);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemIndiqueNome);
        Assert.Null(await LerContaAsync(host, email));
        Assert.Empty(await host.LerLoginsExternosAsync("Google", conta.Chave));
        await ConferirConviteIntactoAsync(host, c, guardado);
    }

    [Theory]
    [MemberData(nameof(CasosExternoMau))]
    public async Task Aceitar_ExternoInvalido_Responde400(string sgbd, ExternoMau caso)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        var conta = NovaContaExterna("Google");
        var valido = await ExternoAsync(host, conta, email);
        var (externo, esperada) = caso switch
        {
            ExternoMau.FornecedorVazio => (valido with { Fornecedor = string.Empty }, MensagemCamposExterno),
            ExternoMau.TokenVazio => (valido with { Token = string.Empty }, MensagemCamposExterno),
            ExternoMau.NonceVazio => (valido with { Nonce = string.Empty }, MensagemCamposExterno),
            ExternoMau.FornecedorDesconhecido => (valido with { Fornecedor = "Github" }, MensagemCamposExterno),
            ExternoMau.ChaveAcesso => (valido with { Fornecedor = "ChaveAcesso" }, MensagemCamposExterno),
            ExternoMau.TokenAlterado => (valido with { Token = AlterarMeio(valido.Token) }, MensagemRecusadoExterno),
            ExternoMau.NonceReutilizado => (valido, MensagemRecusadoExterno),
            ExternoMau.NonceNaoEmitido => (valido with { Nonce = "nonce-nunca-emitido", Token = host.TokenOidc("Google", "nonce-nunca-emitido", conta.Sub, email) }, MensagemRecusadoExterno),
            _ => (valido with { Fornecedor = "Facebook" }, MensagemRecusadoExterno),
        };
        if (caso == ExternoMau.NonceReutilizado)
        {
            // Gasta o nonce com o token válido pela entrada; o resultado da entrada não interessa.
            using var gasto = await host.EntrarExternoAsync("Google", valido.Token, valido.Nonce);
        }

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        await HostApi.ConferirProblemaAsync(resposta, 400, esperada);
        Assert.Null(await LerContaAsync(host, email));
        Assert.Empty(await host.LerLoginsExternosAsync("Google", conta.Chave));
        await ConferirConviteIntactoAsync(host, c, guardado);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoFacebook_CriaContaComLogin(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var conta = NovaContaExterna("Facebook");
        var externo = await ExternoAsync(host, conta, null);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        Assert.Equal(200, (int)resposta.StatusCode);
        // O email do convite é o da conta, confirmado pelo link; o Facebook não garante nenhum.
        var criada = (await LerContaAsync(host, email))!;
        Assert.Null(criada.HashPalavraPasse);
        Assert.True(criada.EmailConfirmado);
        var login = Assert.Single(await host.LerLoginsExternosAsync(criada.Id));
        Assert.Equal("Facebook", login.Fornecedor);
        Assert.Equal(conta.Chave, Encoding.UTF8.GetString(login.ChaveFornecedor));
        Assert.Null(login.RemovidoEm);
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);
    }

    public static IEnumerable<TheoryDataRow<string, string, ModoGraph>> CasosFornecedorEmFalha =>
        from caso in new (string Fornecedor, ModoGraph Falha)[]
        {
            ("Facebook", ModoGraph.Erro500), ("Facebook", ModoGraph.Rede), ("Facebook", ModoGraph.Timeout), ("Facebook", ModoGraph.ErroGraph4), ("Google", ModoGraph.MetadadosRede),
        }
        from linha in Sgbds.Com(caso.Falha)
        select new TheoryDataRow<string, string, ModoGraph>(linha.Data.Item1, caso.Fornecedor, linha.Data.Item2) { Traits = linha.Traits };

    [Theory]
    [MemberData(nameof(CasosFornecedorEmFalha))]
    public async Task Aceitar_ExternoComFornecedorEmFalha_Responde503SemGastarConviteNemNonce(string sgbd, string fornecedor, ModoGraph falha)
    {
        // O handler de prova falha o fornecedor no modo dado e, com o modo desligado, segue para o emissor falso do host.
        HostApi? anfitriao = null;
        HandlerGraphFalhado? graph = null;
        var configuracao = HostApi.ConfiguracaoFormasEntrada.ToDictionary(p => p.Key, p => p.Value);
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            s => s.AddHttpClient(ValidadorTokensExternos.NomeCliente)
                .ConfigurePrimaryHttpMessageHandler(() => graph = new HandlerGraphFalhado(anfitriao!.Emissor.CriarHandler()) { Modo = falha }),
            email: true,
            configuracao: configuracao);
        anfitriao = host;
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var conta = NovaContaExterna(fornecedor);
        var externo = await ExternoAsync(host, conta, null);

        using var falhada = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        await HostApi.ConferirProblemaAsync(falhada, 503, "O fornecedor não respondeu. Tente de novo dentro de momentos.");
        Assert.Null(await LerContaAsync(host, email));
        Assert.Equal(EstadoConvite.Pendente, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);

        // O fornecedor volta: o mesmo bloco (mesmo nonce) ainda serve.
        graph!.Modo = null;
        using var segunda = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        Assert.Equal(200, (int)segunda.StatusCode);
        Assert.NotNull(await LerContaAsync(host, email));
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);
    }

    [Theory]
    [MemberData(nameof(CasosFornecedorExternoDesligado))]
    public async Task Aceitar_ExternoFornecedorDesligado_Responde404(string sgbd, string fornecedor)
    {
        await using var host = await CriarExternoAsync(sgbd, semFornecedor: fornecedor);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        var externo = await ExternoAsync(host, NovaContaExterna(fornecedor), email);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        await HostApi.ConferirProblemaAsync(resposta, 404, ExigenciaFormaEntrada.Mensagem);
        Assert.Null(await LerContaAsync(host, email));
        await ConferirConviteIntactoAsync(host, c, guardado);
    }

    public static IEnumerable<TheoryDataRow<string, NaoAceitavel>> CasosConviteQueJaNaoServe =>
        Sgbds.Com(NaoAceitavel.Cancelado, NaoAceitavel.Aceite, NaoAceitavel.Expirado);

    // O nonce só está gasto se o fornecedor o recusar com a mensagem de token recusado.
    private static async Task ConferirNonceIntactoAsync(HostApi host, ContaExterna conta, PedidoAssociarLoginExterno externo)
    {
        using var entrada = await host.EntrarExternoAsync(conta.Fornecedor, externo.Token, externo.Nonce);
        Assert.DoesNotContain(MensagemRecusadoExterno, await entrada.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoLinkMau_NaoGastaONonce(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (_, token) = await ConvidarComTokenAsync(host, c, email);
        var externo = await ExternoAsync(host, NovaContaExterna("Google"), email);

        using var recusado = await AceitarLinkAsync(host, AlterarMeio(token), palavraPasse: null, externo: externo);

        await HostApi.ConferirProblemaAsync(recusado, 400, MensagemTokenInvalido);
        using var repetido = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);
        Assert.Equal(200, (int)repetido.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosConviteQueJaNaoServe))]
    public async Task Aceitar_ExternoConviteQueJaNaoServe_Responde409ENaoGastaONonce(string sgbd, NaoAceitavel caso)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        var (convite, token) = await ConvidarComTokenAsync(host, c, existente.Email);
        await host.ConfirmarEmailAsync(existente.Id);
        string esperada;
        switch (caso)
        {
            case NaoAceitavel.Cancelado:
                using (var cancelada = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{convite.Id}", c.TokenAdministrador, c.Empresa.ToString()))
                {
                    Assert.Equal(204, (int)cancelada.StatusCode);
                }

                esperada = MensagemNaoPendente;
                break;
            case NaoAceitavel.Aceite:
                await AceitarAsync(host, c.Empresa, convite.Id, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Versao, existente.Id);
                esperada = MensagemNaoPendente;
                break;
            default:
                await AvancarAsync(host, c, TimeSpan.FromDays(8));
                esperada = MensagemExpirado;
                break;
        }

        // Depois de mexer no relógio, para o nonce e o token não expirarem com ele.
        var conta = NovaContaExterna("Google");
        var externo = await ExternoAsync(host, conta, existente.Email);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        await HostApi.ConferirProblemaAsync(resposta, 409, esperada);
        await ConferirNonceIntactoAsync(host, conta, externo);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoContaPorConfirmar_Responde409ENaoGastaONonce(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        var (_, token) = await ConvidarComTokenAsync(host, c, existente.Email);
        var conta = NovaContaExterna("Google");
        var externo = await ExternoAsync(host, conta, existente.Email);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemPorConfirmar);
        await ConferirNonceIntactoAsync(host, conta, externo);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoRepeticaoDepoisDoCommitFalhado_UmaContaEUmLogin(string sgbd)
    {
        var falha = new FalhaNoCommit();
        await using var host = await CriarExternoAsync(sgbd, interceptor: falha, repeticao: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var conta = NovaContaExterna("Google");
        var externo = await ExternoAsync(host, conta, email);
        Exception transitoria = sgbd == ContentoresSgbd.PostgreSql
            ? new Npgsql.NpgsqlException("Falha simulada pelo teste.", new TimeoutException())
            : new TimeoutException("Falha simulada pelo teste.");
        falha.Armar(transitoria);

        using var resposta = await AceitarLinkAsync(host, token, palavraPasse: null, externo: externo);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("accessToken").GetString()));
        Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
        var criada = (await LerContaAsync(host, email))!;
        Assert.Single(await host.LerLoginsExternosAsync(criada.Id));
        Assert.Single(await host.LerLoginsExternosAsync("Google", conta.Chave));
        Assert.Single(await host.LerAcessosAsync(c.Empresa), a => a.UtilizadorId == criada.Id);
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ExternoLogs_SemTokenNonceChaveNemEmail(string sgbd)
    {
        await using var host = await CriarExternoAsync(sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (_, token) = await ConvidarComTokenAsync(host, c, email);
        var conta = NovaContaExterna("Google");
        var emailDoToken = $"{Guid.NewGuid():N}@gmail.com";
        var primeiro = await ExternoAsync(host, conta, emailDoToken);
        var segundo = await ExternoAsync(host, conta, emailDoToken);
        var terceiro = await ExternoAsync(host, conta, emailDoToken);
        using var alterado = await AceitarLinkAsync(host, token, palavraPasse: null, externo: primeiro with { Token = AlterarMeio(primeiro.Token) });
        using var ok = await AceitarLinkAsync(host, token, palavraPasse: null, externo: segundo);
        using var repetido = await AceitarLinkAsync(host, token, palavraPasse: null, externo: terceiro);
        Assert.Equal([400, 200, 409], new[] { alterado, ok, repetido }.Select(r => (int)r.StatusCode));

        string[] proibidos =
        [
            token, Uri.EscapeDataString(token), primeiro.Token, segundo.Token, terceiro.Token, primeiro.Nonce, segundo.Nonce, terceiro.Nonce, conta.Chave,
            Convert.ToBase64String(Encoding.UTF8.GetBytes(conta.Chave)), Convert.ToHexString(Encoding.UTF8.GetBytes(conta.Chave)),
            email, email.ToUpperInvariant(), emailDoToken, emailDoToken.ToUpperInvariant(),
        ];
        Assert.NotEmpty(host.Logs.Registos);
        Assert.All(host.Logs.Registos, r =>
        {
            var texto = $"{r.Mensagem} {r.Excepcao}";
            Assert.All(proibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
        });
    }
}

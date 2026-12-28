using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public partial class ConvitesTests
{
    public enum NaoAceitavel
    {
        Cancelado,
        Aceite,
        Expirado,
        PerfilApagado,
    }

    public enum ConvidanteSem
    {
        AcessoRetirado,
        PerfilJaNaoCabe,
    }

    public enum Substituicao
    {
        Antes,
        Durante,
    }

    public enum CorridaAceitar
    {
        Email,
        Acesso,
    }

    public enum PedidoMau
    {
        SemToken,
        TokenAlterado,
        OutroProposito,
        SemNome,
        NomeEmBranco,
        NomeLongo,
        PalavraPasseCurta,
    }

    private const string RotaAceitar = "/v1/seguranca/convites/aceitar";
    private const string PalavraPasseNova = "palavra-passe-nova-123";
    private const string MensagemNaoPendente = "O convite não está pendente.";
    private const string MensagemExpirado = "O convite expirou.";
    private const string MensagemPerfilApagado = "O perfil do convite foi apagado.";
    private const string MensagemPorConfirmar = "Esta conta tem o email por confirmar: entre, confirme o email (POST /v1/seguranca/eu/email/confirmar) e volte a abrir o link.";
    private const string MensagemConvidante = "Quem enviou o convite já não o pode dar.";
    private const string MensagemAlterado = "O convite foi alterado entretanto; abra o link mais recente.";
    private const string MensagemCorrida = "A conta mudou entretanto; abra o link de novo.";
    private const string MensagemTokenInvalido = "O link do convite é inválido ou expirou.";
    private const string MensagemNomeInvalido = "O nome deve ter entre 1 e 200 caracteres.";

    public static IEnumerable<TheoryDataRow<string, NaoAceitavel>> CasosNaoAceitavel =>
        Sgbds.Com(NaoAceitavel.Cancelado, NaoAceitavel.Aceite, NaoAceitavel.Expirado, NaoAceitavel.PerfilApagado);

    public static IEnumerable<TheoryDataRow<string, ConvidanteSem>> CasosConvidanteSem => Sgbds.Com(ConvidanteSem.AcessoRetirado, ConvidanteSem.PerfilJaNaoCabe);

    public static IEnumerable<TheoryDataRow<string, Substituicao>> CasosSubstituicao => Sgbds.Com(Substituicao.Antes, Substituicao.Durante);

    public static IEnumerable<TheoryDataRow<string, CorridaAceitar>> CasosCorridaAceitar => Sgbds.Com(CorridaAceitar.Email, CorridaAceitar.Acesso);

    public static IEnumerable<TheoryDataRow<string, PedidoMau>> CasosPedidoMau =>
        Sgbds.Com(PedidoMau.SemToken, PedidoMau.TokenAlterado, PedidoMau.OutroProposito, PedidoMau.SemNome, PedidoMau.NomeEmBranco, PedidoMau.NomeLongo, PedidoMau.PalavraPasseCurta);

    private static Task<HttpResponseMessage> AceitarLinkAsync(HostApi host, string? token, string? nome = "Ana Nova", string? palavraPasse = PalavraPasseNova, PedidoAssociarLoginExterno? externo = null) =>
        host.Cliente.PostAsync(
            new Uri(RotaAceitar, UriKind.Relative),
            JsonContent.Create(new PedidoAceitarConvite(token!, nome, palavraPasse, externo), SiGestaoJsonContext.Default.PedidoAceitarConvite),
            TestContext.Current.CancellationToken);

    // Convida pela API (a conta não pode estar confirmada) e devolve o convite e o token tirado do email.
    private static async Task<(RespostaConvite Convite, string Token)> ConvidarComTokenAsync(
        HostApi host, AcessosTests.Cenario c, string email, string? tokenAutor = null, Guid? perfilId = null)
    {
        using var resposta = await ConvidarAsync(host, c.Empresa, tokenAutor ?? c.TokenAdministrador, email, perfilId ?? c.PerfilConsulta.Id);
        Assert.Equal(201, (int)resposta.StatusCode);
        return (await LerConviteAsync(resposta), LerToken(await EsperarAsync(host)));
    }

    private static async Task<Utilizador?> LerContaAsync(HostApi host, string email)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var normalizado = email.ToUpperInvariant();
        return await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>().AsNoTracking()
            .FirstOrDefaultAsync(u => u.EmailNormalizado == normalizado, TestContext.Current.CancellationToken);
    }

    private static async Task GravarContaRivalAsync(HostApi host, string email)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        contexto.Add(new Utilizador("Rival", email));
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<Convite> LerConviteGuardadoAsync(HostApi host, Guid empresa, Guid id) =>
        (await host.LerConvitesAsync(empresa)).Single(x => x.Id == id);

    private static async Task ApagarPerfilNaBaseAsync(HostApi host, Guid empresa, Guid conviteId, Guid perfilId)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var ambito = host.Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        // Com o convite seguido, apagar o perfil põe-lhe o PerfilId a nulo.
        await contexto.Set<Convite>().AsTracking().SingleAsync(x => x.Id == conviteId, ct);
        contexto.Remove(await contexto.Set<Perfil>().Include(p => p.Permissoes).AsTracking().SingleAsync(p => p.Id == perfilId, ct));
        await contexto.SaveChangesAsync(ct);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_EmailSemConta_CriaContaConfirmadaEDevolveTokens(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);

        using var resposta = await AceitarLinkAsync(host, token);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        var acessoToken = corpo.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("refreshToken").GetString()));
        var conta = await LerContaAsync(host, email);
        Assert.NotNull(conta);
        Assert.True(conta.EmailConfirmado);
        Assert.False(conta.MudarPalavraPasse);
        Assert.Equal("Ana Nova", conta.Nome);
        Assert.Equal(c.PerfilConsulta.Id, (await host.LerAcessoAsync(c.Empresa, conta.Id)).PerfilId);
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoToken);
        Assert.Equal(200, (int)eu.StatusCode);
        var resposta200 = JsonSerializer.Deserialize(await eu.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEu)!;
        Assert.Equal(conta.Id, resposta200.Id);
        using var entrar = await host.EntrarAsync(email, PalavraPasseNova);
        Assert.Equal(200, (int)entrar.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_EmailSemConta_TokenTemMomentoEntrada(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var (_, token) = await ConvidarComTokenAsync(host, c, NovoEmail());
        using var aceite = await AceitarLinkAsync(host, token);
        Assert.Equal(200, (int)aceite.StatusCode);
        using var corpo = await HostApi.LerAsync(aceite);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/sessao-recente", corpo.RootElement.GetProperty("accessToken").GetString()!);

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ContaConfirmada_DaAcessoSemTokens(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        var (convite, token) = await ConvidarComTokenAsync(host, c, existente.Email);
        await host.ConfirmarEmailAsync(existente.Id);
        var antes = (await host.LerUtilizadorAsync(existente.Id))!;

        using var resposta = await AceitarLinkAsync(host, token, "Outro Nome", "outra-palavra-passe-123");

        Assert.Equal(200, (int)resposta.StatusCode);
        Assert.Equal(string.Empty, await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(c.PerfilConsulta.Id, (await host.LerAcessoAsync(c.Empresa, existente.Id)).PerfilId);
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);
        var depois = (await host.LerUtilizadorAsync(existente.Id))!;
        Assert.Equal((antes.Versao, antes.Nome, antes.HashPalavraPasse), (depois.Versao, depois.Nome, depois.HashPalavraPasse));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ContaPorConfirmar_Responde409EFicaPendente(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        var (convite, token) = await ConvidarComTokenAsync(host, c, existente.Email);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);

        using var resposta = await AceitarLinkAsync(host, token);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemPorConfirmar);
        Assert.DoesNotContain(await host.LerAcessosAsync(c.Empresa), a => a.UtilizadorId == existente.Id);
        var depois = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        Assert.Equal((EstadoConvite.Pendente, guardado.Versao), (depois.Estado, depois.Versao));
        Assert.False((await host.LerUtilizadorAsync(existente.Id))!.EmailConfirmado);
    }

    [Theory]
    [MemberData(nameof(CasosNaoAceitavel))]
    public async Task Aceitar_ConviteNaoAceitavel_Responde409(string sgbd, NaoAceitavel caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        var temporario = await host.CriarPerfilAsync(c.Empresa, "Temporario");
        var (convite, token) = await ConvidarComTokenAsync(host, c, existente.Email, perfilId: caso == NaoAceitavel.PerfilApagado ? temporario.Id : null);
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
            case NaoAceitavel.Expirado:
                c = await AvancarAsync(host, c, TimeSpan.FromDays(8));
                esperada = MensagemExpirado;
                break;
            default:
                await ApagarPerfilNaBaseAsync(host, c.Empresa, convite.Id, temporario.Id);
                esperada = MensagemPerfilApagado;
                break;
        }

        var convitesAntes = Instantaneo(await host.LerConvitesAsync(c.Empresa));
        var acessosAntes = await host.InstantaneoDosAcessosAsync(c.Empresa);

        using var resposta = await AceitarLinkAsync(host, token);

        await HostApi.ConferirProblemaAsync(resposta, 409, esperada);
        Assert.Equal(convitesAntes, Instantaneo(await host.LerConvitesAsync(c.Empresa)));
        Assert.Equal(acessosAntes, await host.InstantaneoDosAcessosAsync(c.Empresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_ContaComAcessoDado_Responde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        var (_, token) = await ConvidarComTokenAsync(host, c, existente.Email);
        using var dado = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/acessos", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(existente.Email, c.PerfilConsulta.Id));
        Assert.True(dado.IsSuccessStatusCode);
        var acessosAntes = await host.InstantaneoDosAcessosAsync(c.Empresa);

        using var resposta = await AceitarLinkAsync(host, token);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemNaoPendente);
        Assert.Equal(acessosAntes, await host.InstantaneoDosAcessosAsync(c.Empresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_QuemRetirouOProprioAcesso_NaoSobeAAdministrador(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var u = await host.CriarUtilizadorAsync();
        var administrador = await host.PerfilAdministradorAsync(c.Empresa);
        var (_, token) = await ConvidarComTokenAsync(host, c, u.Email, perfilId: administrador.Id);
        using var dado = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/acessos", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(u.Email, c.PerfilIt.Id));
        Assert.True(dado.IsSuccessStatusCode);
        await host.ConfirmarEmailAsync(u.Id);
        var (tokenU, _) = await host.ObterTokensAsync(u);
        var acessoU = await host.LerAcessoAsync(c.Empresa, u.Id);
        using var retirado = await host.PedidoAsync(HttpMethod.Delete, $"/v1/seguranca/acessos/{acessoU.Id}", tokenU, c.Empresa.ToString());
        Assert.Equal(204, (int)retirado.StatusCode);

        using var resposta = await AceitarLinkAsync(host, token);

        Assert.Equal(409, (int)resposta.StatusCode);
        Assert.DoesNotContain(await host.LerAcessosAsync(c.Empresa), a => a.UtilizadorId == u.Id);
    }

    [Theory]
    [MemberData(nameof(CasosConvidanteSem))]
    public async Task Aceitar_ConvidanteSemDireito_Responde409(string sgbd, ConvidanteSem caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (_, token) = await ConvidarComTokenAsync(host, c, email, c.TokenIt, c.PerfilIt.Id);
        var acessoIt = await host.LerAcessoAsync(c.Empresa, c.It.Id);
        using var alterado = caso == ConvidanteSem.AcessoRetirado
            ? await host.PedidoAsync(HttpMethod.Delete, $"/v1/seguranca/acessos/{acessoIt.Id}", c.TokenAdministrador, c.Empresa.ToString())
            : await host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/acessos/{acessoIt.Id}", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoMudarAcesso(c.PerfilConsulta.Id, acessoIt.Versao));
        Assert.True(alterado.IsSuccessStatusCode);
        var convitesAntes = Instantaneo(await host.LerConvitesAsync(c.Empresa));
        var acessosAntes = await host.InstantaneoDosAcessosAsync(c.Empresa);

        using var resposta = await AceitarLinkAsync(host, token);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemConvidante);
        Assert.Equal(convitesAntes, Instantaneo(await host.LerConvitesAsync(c.Empresa)));
        Assert.Equal(acessosAntes, await host.InstantaneoDosAcessosAsync(c.Empresa));
        Assert.Null(await LerContaAsync(host, email));
    }

    [Theory]
    [MemberData(nameof(CasosSubstituicao))]
    public async Task Aceitar_ConviteSubstituido_Responde409(string sgbd, Substituicao caso)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(interceptor), email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (antigo, token) = await ConvidarComTokenAsync(host, c, email);
        if (caso == Substituicao.Antes)
        {
            await ConvidarComTokenAsync(host, c, email);
        }
        else
        {
            interceptor.Armar<Utilizador>(EntityState.Added, async _ =>
            {
                using var nova = await ConvidarAsync(host, c, email);
                Assert.Equal(201, (int)nova.StatusCode);
            });
        }

        using var resposta = await AceitarLinkAsync(host, token);

        await HostApi.ConferirProblemaAsync(resposta, 409, caso == Substituicao.Antes ? MensagemNaoPendente : MensagemAlterado);
        Assert.Null(await LerContaAsync(host, email));
        var convites = await host.LerConvitesAsync(c.Empresa);
        Assert.Equal(EstadoConvite.Cancelado, convites.Single(x => x.Id == antigo.Id).Estado);
        Assert.Single(convites, x => x.Estado == EstadoConvite.Pendente);
        if (caso == Substituicao.Durante)
        {
            await EsperarAsync(host);
        }
    }

    [Theory]
    [MemberData(nameof(CasosCorridaAceitar))]
    public async Task Aceitar_CorridaNoIndice_Responde409(string sgbd, CorridaAceitar caso)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(interceptor), email: true);
        var c = await AcessosTests.PrepararAsync(host);
        string email;
        Utilizador? existente = null;
        if (caso == CorridaAceitar.Email)
        {
            email = NovoEmail();
        }
        else
        {
            existente = await host.CriarUtilizadorAsync();
            email = existente.Email;
        }

        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var guardado = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        if (existente is null)
        {
            interceptor.Armar<Utilizador>(EntityState.Added, _ => GravarContaRivalAsync(host, email));
        }
        else
        {
            await host.ConfirmarEmailAsync(existente.Id);
            interceptor.Armar<Acesso>(EntityState.Added, _ => GravarAcessoRivalAsync(host, c.Empresa, existente.Id, c.PerfilConsulta.Id));
        }

        using var resposta = await AceitarLinkAsync(host, token);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemCorrida);
        var depois = await LerConviteGuardadoAsync(host, c.Empresa, convite.Id);
        Assert.Equal((EstadoConvite.Pendente, guardado.Versao), (depois.Estado, depois.Versao));
        if (existente is null)
        {
            Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
        }
        else
        {
            Assert.Single(await host.LerAcessosAsync(c.Empresa), a => a.UtilizadorId == existente.Id);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_RepeticaoDepoisDoCommitFalhado_UmaContaEUmAcesso(string sgbd)
    {
        var falha = new FalhaNoCommit();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(falha), repeticao: true, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        Exception transitoria = sgbd == ContentoresSgbd.PostgreSql
            ? new Npgsql.NpgsqlException("Falha simulada pelo teste.", new TimeoutException())
            : new TimeoutException("Falha simulada pelo teste.");
        falha.Armar(transitoria);

        // Posto só agora: o convite grava-se sem IP.
        host.Cliente.DefaultRequestHeaders.Add(IpTeste.Cabecalho, "203.0.113.22");

        using var resposta = await AceitarLinkAsync(host, token);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("accessToken").GetString()));
        Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
        var conta = (await LerContaAsync(host, email))!;
        Assert.Single(await host.LerAcessosAsync(c.Empresa), a => a.UtilizadorId == conta.Id);
        Assert.Equal(EstadoConvite.Aceite, (await LerConviteGuardadoAsync(host, c.Empresa, convite.Id)).Estado);

        // A falha rebentou mesmo, logo houve repetição; um CopiarDe por tentativa lançaria na segunda.
        Assert.False(falha.Armada);
        var doConvite = Assert.Single(await host.LerRegistosAsync(r => r.EntidadeId == convite.Id && r.Accao == "Alteracao"));
        var registos = await host.LerRegistosAsync(r => r.Correlacao == doConvite.Correlacao);
        Assert.Single(registos, r => r.Entidade == "Utilizador" && r.Accao == "Criacao");
        Assert.Single(registos, r => r.Entidade == "Acesso" && r.Accao == "Criacao");
        Assert.Single(registos, r => r.Entidade == "Convite" && r.Accao == "Alteracao");
        Assert.All(registos, r =>
        {
            Assert.Equal("Api", r.Origem);
            Assert.Equal("203.0.113.22", r.Ip);
            Assert.Null(r.AutorId);
        });
    }

    [Theory]
    [MemberData(nameof(CasosPedidoMau))]
    public async Task Aceitar_PedidoInvalido_Responde400(string sgbd, PedidoMau caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (convite, token) = await ConvidarComTokenAsync(host, c, email);
        var convitesAntes = Instantaneo(await host.LerConvitesAsync(c.Empresa));
        var outroProtector = host.Servicos.GetRequiredService<IDataProtectionProvider>().CreateProtector("outro-proposito").ToTimeLimitedDataProtector();
        var (tokenEnviado, nome, palavraPasse, detalhe) = caso switch
        {
            PedidoMau.SemToken => (string.Empty, "Ana Nova", PalavraPasseNova, "Indique o token."),
            PedidoMau.TokenAlterado => (token[..10] + (token[10] == 'A' ? 'B' : 'A') + token[11..], "Ana Nova", PalavraPasseNova, MensagemTokenInvalido),
            PedidoMau.OutroProposito => (outroProtector.Protect(convite.Id.ToString("N"), DateTimeOffset.UtcNow.AddDays(1)), "Ana Nova", PalavraPasseNova, MensagemTokenInvalido),
            PedidoMau.SemNome => (token, null, PalavraPasseNova, "Indique o nome e a palavra-passe."),
            PedidoMau.NomeEmBranco => (token, "   ", PalavraPasseNova, MensagemNomeInvalido),
            PedidoMau.NomeLongo => (token, new string('a', 201), PalavraPasseNova, MensagemNomeInvalido),
            _ => (token, "Ana Nova", "curta", string.Empty),
        };

        using var resposta = await AceitarLinkAsync(host, tokenEnviado, nome, palavraPasse);

        if (caso == PedidoMau.PalavraPasseCurta)
        {
            Assert.Equal(400, (int)resposta.StatusCode);
        }
        else
        {
            await HostApi.ConferirProblemaAsync(resposta, 400, detalhe);
        }

        Assert.Null(await LerContaAsync(host, email));
        Assert.Equal(convitesAntes, Instantaneo(await host.LerConvitesAsync(c.Empresa)));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_SemEnvio_Responde503(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);

        using var resposta = await AceitarLinkAsync(host, "qualquer-token");

        Assert.Equal(503, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Aceitar_Logs_SemTokenEmailNemPalavraPasse(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var (_, token) = await ConvidarComTokenAsync(host, c, email);
        using var alterado = await AceitarLinkAsync(host, token[..10] + (token[10] == 'A' ? 'B' : 'A') + token[11..]);
        using var ok = await AceitarLinkAsync(host, token);
        using var repetido = await AceitarLinkAsync(host, token);
        Assert.Equal([400, 200, 409], new[] { alterado, ok, repetido }.Select(r => (int)r.StatusCode));

        string[] proibidos = [token, Uri.EscapeDataString(token), email, email.ToUpperInvariant(), PalavraPasseNova];
        Assert.All(host.Logs.Registos, r =>
        {
            var texto = $"{r.Mensagem} {r.Excepcao}";
            Assert.All(proibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
        });
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public partial class ConvitesTests(ContentoresSgbd contentores)
{
    public enum SemAcesso
    {
        SemConta,
        PorConfirmar,
    }

    public enum ComAcesso
    {
        Confirmada,
        PorConfirmar,
    }

    public enum Escalada
    {
        PerfilNaoCabe,
        SubstituidoNaoCabe,
    }

    public enum Invalido
    {
        EmailNulo,
        EmailComEspacos,
        PerfilInexistente,
    }

    public enum Rival
    {
        Convites,
        Acessos,
    }

    public enum Estado
    {
        Pendente,
        Expirado,
    }

    public enum Verbo
    {
        Cancelar,
        Reenviar,
    }

    public enum Recusa
    {
        Inexistente,
        OutraEmpresa,
        JaCancelado,
        NaoCabe,
    }

    private const string Rota = "/v1/seguranca/convites";
    private const string MensagemJaTemAcesso = "O utilizador já tem acesso a esta empresa.";
    private const string MensagemLimite = "Demasiados pedidos. Tente de novo mais tarde.";
    private const string MensagemNaoCabe = "O perfil não cabe nas suas permissões.";
    private static readonly TimeSpan Validade = TimeSpan.FromDays(7);

    public static IEnumerable<TheoryDataRow<string, SemAcesso>> CasosSemAcesso => Sgbds.Com(SemAcesso.SemConta, SemAcesso.PorConfirmar);

    public static IEnumerable<TheoryDataRow<string, ComAcesso>> CasosComAcesso => Sgbds.Com(ComAcesso.Confirmada, ComAcesso.PorConfirmar);

    public static IEnumerable<TheoryDataRow<string, Escalada>> CasosEscalada => Sgbds.Com(Escalada.PerfilNaoCabe, Escalada.SubstituidoNaoCabe);

    public static IEnumerable<TheoryDataRow<string, Invalido>> CasosInvalidos => Sgbds.Com(Invalido.EmailNulo, Invalido.EmailComEspacos, Invalido.PerfilInexistente);

    public static IEnumerable<TheoryDataRow<string, Rival>> CasosRival => Sgbds.Com(Rival.Convites, Rival.Acessos);

    public static IEnumerable<TheoryDataRow<string, Estado>> CasosEstado => Sgbds.Com(Estado.Pendente, Estado.Expirado);

    public static IEnumerable<TheoryDataRow<string, Verbo, Recusa>> CasosRecusa =>
        Sgbds.Todos.SelectMany(t => new[] { Verbo.Cancelar, Verbo.Reenviar }.SelectMany(v =>
            Enum.GetValues<Recusa>().Select(r => new TheoryDataRow<string, Verbo, Recusa>(t.Data, v, r) { Traits = t.Traits })));

    [GeneratedRegex(@"https://app\.exemplo\.test/convites/aceitar\?token=(\S+)")]
    private static partial Regex PadraoLink();

    private static string NovoEmail() => $"ana-{Guid.NewGuid():N}@exemplo.test";

    private static Task<HttpResponseMessage> ConvidarAsync(HostApi host, Guid empresa, string token, string? email, Guid perfilId) =>
        host.PedidoAsync(HttpMethod.Post, Rota, token, empresa.ToString(), HostApi.CorpoConvidar(email, perfilId));

    private static Task<HttpResponseMessage> ConvidarAsync(HostApi host, AcessosTests.Cenario c, string? email) =>
        ConvidarAsync(host, c.Empresa, c.TokenAdministrador, email, c.PerfilConsulta.Id);

    /// <summary>Avança o relógio e renova o token do Administrador, que expiraria com o avanço.</summary>
    private static async Task<AcessosTests.Cenario> AvancarAsync(HostApi host, AcessosTests.Cenario c, TimeSpan tempo)
    {
        host.Relogio.Agora += tempo;
        var (token, _) = await host.ObterTokensAsync(c.Administrador);
        return c with { TokenAdministrador = token };
    }

    private static async Task<RespostaConvite> LerConviteAsync(HttpResponseMessage resposta) =>
        JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaConvite)!;

    private static async Task<MensagemEmail> EsperarAsync(HostApi host)
    {
        var ct = TestContext.Current.CancellationToken;
        return await host.Email!.EsperarAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    private static async Task EsperarTotalAsync(HostApi host, int esperadas)
    {
        // A fila é assíncrona: dá-lhe tempo para entregar o que lá estiver.
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(esperadas, host.Email!.Mensagens.Count);
    }

    // Token do link como está no texto, já desfeito.
    private static string LerToken(MensagemEmail mensagem)
    {
        var correspondencia = PadraoLink().Match(mensagem.Texto);
        Assert.True(correspondencia.Success, "A mensagem não tem o link do convite.");
        return Uri.UnescapeDataString(correspondencia.Groups[1].Value);
    }

    // Valida o token com o propósito do convite e devolve o Id do convite.
    private static Guid IdDoToken(HostApi host, string token)
    {
        var protetor = host.Servicos.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector(ConvitesEndpoints.PropositoToken)
            .ToTimeLimitedDataProtector();
        return Guid.ParseExact(protetor.Unprotect(token, out _), "N");
    }

    private static List<string> Instantaneo(IEnumerable<Convite> convites) =>
        [.. convites.Select(c => $"{c.Id}|{c.Estado}|{c.Versao}|{c.ExpiraEm:O}|{c.PerfilId}")];

    // Convida pelo GestorConvites, sem gastar o limite do envio.
    private static async Task<Convite> SemearAsync(HostApi host, Guid empresa, Guid autorId, string email, Guid perfilId)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var ambito = host.Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
        var (convite, _) = await GestorConvites.ConvidarAsync(contexto, autorId, email, perfilId, host.Relogio, ct);
        await transaccao.CommitAsync(ct);
        return convite!;
    }

    private static async Task AceitarAsync(HostApi host, Guid empresa, Guid conviteId, int versao, Guid utilizadorId)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var ambito = host.Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
        await GestorConvites.AceitarAsync(contexto, conviteId, versao, utilizadorId, host.Relogio, ct);
        await transaccao.CommitAsync(ct);
    }

    // Grava, por outro contexto, um acesso rival do utilizador à empresa.
    private static async Task GravarAcessoRivalAsync(HostApi host, Guid empresa, Guid utilizadorId, Guid perfilId)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var rival = (Acesso)Activator.CreateInstance(typeof(Acesso), nonPublic: true)!;
        contexto.Add(rival);
        var entrada = contexto.Entry(rival);
        entrada.Property(a => a.UtilizadorId).CurrentValue = utilizadorId;
        entrada.Property(a => a.PerfilId).CurrentValue = perfilId;
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [MemberData(nameof(CasosSemAcesso))]
    public async Task Convidar_EmailSemConta_Cria201EEnviaLink(string sgbd, SemAcesso conta)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = conta == SemAcesso.SemConta ? NovoEmail() : (await host.CriarUtilizadorAsync()).Email;
        var acessosAntes = await host.InstantaneoDosAcessosAsync(c.Empresa);

        using var resposta = await ConvidarAsync(host, c, email);

        Assert.Equal(201, (int)resposta.StatusCode);
        var convite = await LerConviteAsync(resposta);
        Assert.Equal("Pendente", convite.Estado);
        Assert.Equal(email, convite.Email);
        Assert.Equal(c.PerfilConsulta.Id, convite.PerfilId);
        Assert.Equal(c.PerfilConsulta.Nome, convite.Perfil);
        Assert.Equal(c.Administrador.Id, convite.ConvidadoPorId);
        Assert.Equal(c.Administrador.Nome, convite.ConvidadoPor);
        Assert.Equal((host.Relogio.Agora + Validade).UtcDateTime, convite.ExpiraEm, TimeSpan.FromSeconds(1));
        var guardado = Assert.Single(await host.LerConvitesAsync(c.Empresa));
        Assert.Equal(convite.Id, guardado.Id);
        var mensagem = await EsperarAsync(host);
        Assert.Equal("convite", mensagem.Tipo);
        Assert.Equal(email, mensagem.Destinatario);
        Assert.Contains("https://app.exemplo.test/convites/aceitar?token=", mensagem.Texto, StringComparison.Ordinal);
        Assert.Equal(convite.Id, IdDoToken(host, LerToken(mensagem)));
        Assert.Contains((await host.LerEmpresaAsync(c.Empresa)).Nome, mensagem.Texto, StringComparison.Ordinal);
        Assert.Contains(c.PerfilConsulta.Nome, mensagem.Texto, StringComparison.Ordinal);
        Assert.Contains(c.Administrador.Nome, mensagem.Texto, StringComparison.Ordinal);
        Assert.Equal(acessosAntes, await host.InstantaneoDosAcessosAsync(c.Empresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convidar_ContaConfirmada_DaAcessoEAvisa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var conta = await host.CriarUtilizadorAsync();
        await host.ConfirmarEmailAsync(conta.Id);

        using var resposta = await ConvidarAsync(host, c, conta.Email);

        Assert.Equal(200, (int)resposta.StatusCode);
        var acesso = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaAcesso)!;
        Assert.Equal(conta.Id, acesso.UtilizadorId);
        Assert.Equal(c.PerfilConsulta.Id, acesso.PerfilId);
        Assert.Equal(c.PerfilConsulta.Id, (await host.LerAcessoAsync(c.Empresa, conta.Id)).PerfilId);
        Assert.Empty(await host.LerConvitesAsync(c.Empresa));
        var mensagem = await EsperarAsync(host);
        Assert.Equal("acesso-recebido", mensagem.Tipo);
        Assert.Equal(conta.Email, mensagem.Destinatario);
        Assert.Contains((await host.LerEmpresaAsync(c.Empresa)).Nome, mensagem.Texto, StringComparison.Ordinal);
        Assert.Contains(c.PerfilConsulta.Nome, mensagem.Texto, StringComparison.Ordinal);
        await EsperarTotalAsync(host, 1);
    }

    [Theory]
    [MemberData(nameof(CasosComAcesso))]
    public async Task Convidar_ContaComAcesso_Responde409(string sgbd, ComAcesso conta)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await host.CriarUtilizadorAsync();
        if (conta == ComAcesso.Confirmada)
        {
            await host.ConfirmarEmailAsync(existente.Id);
        }

        await host.DarAcessoComPerfilAsync(c.Empresa, c.Administrador.Id, existente.Id, c.PerfilConsulta.Id);
        var acessosAntes = await host.InstantaneoDosAcessosAsync(c.Empresa);

        using var resposta = await ConvidarAsync(host, c, existente.Email);

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemJaTemAcesso);
        Assert.Empty(await host.LerConvitesAsync(c.Empresa));
        Assert.Equal(acessosAntes, await host.InstantaneoDosAcessosAsync(c.Empresa));
        await EsperarTotalAsync(host, 0);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convidar_PendenteExistente_Substitui(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();

        using var primeira = await ConvidarAsync(host, c, email);
        var primeiro = await LerConviteAsync(primeira);
        var tokenPrimeiro = LerToken(await EsperarAsync(host));
        using var segunda = await ConvidarAsync(host, c, email);
        var segundo = await LerConviteAsync(segunda);
        var tokenSegundo = LerToken(await EsperarAsync(host));

        Assert.Equal(201, (int)primeira.StatusCode);
        Assert.Equal(201, (int)segunda.StatusCode);
        Assert.NotEqual(primeiro.Id, segundo.Id);
        var convites = await host.LerConvitesAsync(c.Empresa);
        Assert.Equal(EstadoConvite.Cancelado, convites.Single(x => x.Id == primeiro.Id).Estado);
        Assert.Equal(EstadoConvite.Pendente, convites.Single(x => x.Id == segundo.Id).Estado);
        Assert.NotEqual(tokenPrimeiro, tokenSegundo);
        Assert.Equal(primeiro.Id, IdDoToken(host, tokenPrimeiro));
        Assert.Equal(segundo.Id, IdDoToken(host, tokenSegundo));
    }

    [Theory]
    [MemberData(nameof(CasosEscalada))]
    public async Task Convidar_SemEscalada_Responde403(string sgbd, Escalada caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var administrador = await host.PerfilAdministradorAsync(c.Empresa);
        var email = NovoEmail();
        var mensagens = 0;
        if (caso == Escalada.SubstituidoNaoCabe)
        {
            using var inicial = await ConvidarAsync(host, c.Empresa, c.TokenAdministrador, email, administrador.Id);
            Assert.Equal(201, (int)inicial.StatusCode);
            await EsperarAsync(host);
            mensagens = 1;
        }

        var antes = Instantaneo(await host.LerConvitesAsync(c.Empresa));

        // O autor é o «IT»: o perfil Administrador (novo ou o do convite substituído) não cabe nas suas permissões.
        using var resposta = await ConvidarAsync(host, c.Empresa, c.TokenIt, email, caso == Escalada.PerfilNaoCabe ? administrador.Id : c.PerfilConsulta.Id);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemNaoCabe);
        Assert.Equal(antes, Instantaneo(await host.LerConvitesAsync(c.Empresa)));
        await EsperarTotalAsync(host, mensagens);
    }

    [Theory]
    [MemberData(nameof(CasosInvalidos))]
    public async Task Convidar_PedidoInvalido_Recusa(string sgbd, Invalido caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var (email, perfilId, estado) = caso switch
        {
            Invalido.EmailNulo => ((string?)null, c.PerfilConsulta.Id, 400),
            Invalido.EmailComEspacos => (" ana@exemplo.test ", c.PerfilConsulta.Id, 400),
            _ => (NovoEmail(), Guid.NewGuid(), 404),
        };

        using var resposta = await ConvidarAsync(host, c.Empresa, c.TokenAdministrador, email, perfilId);

        Assert.Equal(estado, (int)resposta.StatusCode);
        if (caso == Invalido.EmailNulo)
        {
            await HostApi.ConferirProblemaAsync(resposta, 400, "Indique o email e o perfil.");
        }

        Assert.Empty(await host.LerConvitesAsync(c.Empresa));
        await EsperarTotalAsync(host, 0);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convidar_QuartoNaHora_Responde429ENadaMuda(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        var variantes = new[] { email, email.ToUpperInvariant(), "A" + email[1..] };
        RespostaConvite terceiro = null!;
        foreach (var variante in variantes)
        {
            using var ok = await ConvidarAsync(host, c, variante);
            Assert.Equal(201, (int)ok.StatusCode);
            terceiro = await LerConviteAsync(ok);
            await EsperarAsync(host);
        }

        var antes = Instantaneo(await host.LerConvitesAsync(c.Empresa));
        using var quarto = await ConvidarAsync(host, c, email);

        await HostApi.ConferirProblemaAsync(quarto, 429, MensagemLimite);
        Assert.True(quarto.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        var convites = await host.LerConvitesAsync(c.Empresa);
        Assert.Equal(antes, Instantaneo(convites));
        Assert.Equal(terceiro.Id, Assert.Single(convites, x => x.Estado == EstadoConvite.Pendente).Id);
        await EsperarTotalAsync(host, 3);

        c = await AvancarAsync(host, c, TimeSpan.FromHours(1).Add(TimeSpan.FromSeconds(1)));
        using var depois = await ConvidarAsync(host, c, email);
        Assert.Equal(201, (int)depois.StatusCode);
        await EsperarAsync(host);
        await EsperarTotalAsync(host, 4);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convidar_LimiteEsgotadoContaConfirmada_DaAcessoSemAviso(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var conta = await host.CriarUtilizadorAsync();
        await host.ConfirmarEmailAsync(conta.Id);
        var limites = host.Servicos.GetRequiredService<LimitesPedidos>();
        for (var i = 0; i < 3; i++)
        {
            Assert.True(limites.TentarEnvioAutenticado($"{c.Empresa:N}:{conta.Email.ToUpperInvariant()}", out _));
        }

        using var resposta = await ConvidarAsync(host, c, conta.Email);

        Assert.Equal(200, (int)resposta.StatusCode);
        Assert.Equal(c.PerfilConsulta.Id, (await host.LerAcessoAsync(c.Empresa, conta.Id)).PerfilId);
        await EsperarTotalAsync(host, 0);
        Assert.Contains(host.Logs.Registos, r => r.Mensagem.Contains("acesso-recebido", StringComparison.Ordinal));
        Assert.All(host.Logs.Registos, r => Assert.DoesNotContain(conta.Email, $"{r.Mensagem} {r.Excepcao}", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convidar_OutraEmpresaGastouLimite_NaoImpede(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var empresaB = await host.CriarEmpresaAsync(c.Administrador.Id);
        var perfilB = await host.CriarPerfilAsync(empresaB, "Consulta");
        var email = NovoEmail();
        for (var i = 0; i < 3; i++)
        {
            using var ok = await ConvidarAsync(host, empresaB, c.TokenAdministrador, email, perfilB.Id);
            Assert.Equal(201, (int)ok.StatusCode);
        }

        using var resposta = await ConvidarAsync(host, c, email);

        Assert.Equal(201, (int)resposta.StatusCode);
        var nomeA = (await host.LerEmpresaAsync(c.Empresa)).Nome;
        await EsperarTotalAsync(host, 4);
        Assert.Single(host.Email!.Mensagens, m => m.Texto.Contains(nomeA, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convidar_EmpresaComHtml_ChegaCodificado(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var administrador = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(administrador.Id, "<b>X</b>");
        var perfil = await host.CriarPerfilAsync(empresa, "Consulta");
        var (token, _) = await host.ObterTokensAsync(administrador);

        using var resposta = await ConvidarAsync(host, empresa, token, NovoEmail(), perfil.Id);

        Assert.Equal(201, (int)resposta.StatusCode);
        var mensagem = await EsperarAsync(host);
        Assert.Contains("&lt;b&gt;X&lt;/b&gt;", mensagem.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>X", mensagem.Html, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convidar_SimultaneoComDarAcesso_NuncaAcessoEPendente(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        for (var ronda = 0; ronda < 10; ronda++)
        {
            var conta = await host.CriarUtilizadorAsync();

            var convidar = ConvidarAsync(host, c, conta.Email);
            var dar = host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/acessos", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(conta.Email, c.PerfilConsulta.Id));
            var respostas = await Task.WhenAll(convidar, dar);

            Assert.All(respostas, r => Assert.True((int)r.StatusCode < 500, $"Estado {(int)r.StatusCode}."));
            var temAcesso = (await host.LerAcessosAsync(c.Empresa)).Any(a => a.UtilizadorId == conta.Id);
            var normalizado = conta.Email.ToUpperInvariant();
            var pendente = (await host.LerConvitesAsync(c.Empresa)).Any(x => x.EmailNormalizado == normalizado && x.Estado == EstadoConvite.Pendente);
            Assert.False(temAcesso && pendente, $"Ronda {ronda}: acesso e convite pendente em simultâneo.");
            foreach (var r in respostas)
            {
                r.Dispose();
            }
        }
    }

    [Theory]
    [MemberData(nameof(CasosRival))]
    public async Task Convidar_AcessoRivalGravado_Responde409(string sgbd, Rival via)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(interceptor), email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var conta = await host.CriarUtilizadorAsync();
        await host.ConfirmarEmailAsync(conta.Id);
        interceptor.Armar<Acesso>(EntityState.Added, _ => GravarAcessoRivalAsync(host, c.Empresa, conta.Id, c.PerfilConsulta.Id));

        using var resposta = via == Rival.Convites
            ? await ConvidarAsync(host, c, conta.Email)
            : await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/acessos", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(conta.Email, c.PerfilConsulta.Id));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemJaTemAcesso);
        Assert.Single(await host.LerAcessosAsync(c.Empresa), a => a.UtilizadorId == conta.Id);
        Assert.Empty(await host.LerConvitesAsync(c.Empresa));
        await EsperarTotalAsync(host, 0);
    }

    // #108: a transacção desfaz-se no commit e a estratégia repete; a repetição começa com o contexto limpo.
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convidar_RepeticaoDepoisDoCommitFalhado_UmSoPendente(string sgbd)
    {
        var falha = new FalhaNoCommit();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(falha), repeticao: true, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        using var inicial = await ConvidarAsync(host, c, email);
        var p = await LerConviteAsync(inicial);
        await EsperarAsync(host);
        Exception transitoria = sgbd == ContentoresSgbd.PostgreSql
            ? new Npgsql.NpgsqlException("Falha simulada pelo teste.", new TimeoutException())
            : new TimeoutException("Falha simulada pelo teste.");
        falha.Armar(transitoria);

        using var resposta = await ConvidarAsync(host, c, email);

        Assert.Equal(201, (int)resposta.StatusCode);
        var convites = await host.LerConvitesAsync(c.Empresa);
        Assert.Equal(EstadoConvite.Cancelado, convites.Single(x => x.Id == p.Id).Estado);
        var pendente = Assert.Single(convites, x => x.Estado == EstadoConvite.Pendente);
        Assert.Equal((await LerConviteAsync(resposta)).Id, pendente.Id);
        var mensagem = await EsperarAsync(host);
        Assert.Equal(pendente.Id, IdDoToken(host, LerToken(mensagem)));
        await EsperarTotalAsync(host, 2);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Listar_EstadosCalculados(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var empresaB = await host.CriarEmpresaAsync(c.Administrador.Id);
        var perfilB = await host.CriarPerfilAsync(empresaB, "Consulta");
        var emails = new[] { NovoEmail(), NovoEmail(), NovoEmail(), NovoEmail(), NovoEmail() };

        using var paraCancelar = await ConvidarAsync(host, c, emails[0]);
        var cancelado = await LerConviteAsync(paraCancelar);
        using var cancelada = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{cancelado.Id}", c.TokenAdministrador, c.Empresa.ToString());
        Assert.Equal(204, (int)cancelada.StatusCode);

        var convidado = await host.CriarUtilizadorAsync();
        using var paraAceitar = await ConvidarAsync(host, c, convidado.Email);
        var aceite = await LerConviteAsync(paraAceitar);
        await host.ConfirmarEmailAsync(convidado.Id);
        await AceitarAsync(host, c.Empresa, aceite.Id, aceite.Versao, convidado.Id);

        using var paraExpirar = await ConvidarAsync(host, c, emails[2]);
        c = await AvancarAsync(host, c, TimeSpan.FromDays(8));
        using var pendente = await ConvidarAsync(host, c, emails[3]);
        using var deOutra = await ConvidarAsync(host, empresaB, c.TokenAdministrador, emails[4], perfilB.Id);
        Assert.All(new[] { paraCancelar, paraAceitar, paraExpirar, pendente, deOutra }, r => Assert.Equal(201, (int)r.StatusCode));

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, c.TokenAdministrador, c.Empresa.ToString());

        Assert.Equal(200, (int)resposta.StatusCode);
        var lista = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.IReadOnlyListRespostaConvite)!;
        Assert.Equal(4, lista.Count);
        Assert.Equal(
            new Dictionary<string, string>
            {
                [emails[0]] = "Cancelado",
                [convidado.Email] = "Aceite",
                [emails[2]] = "Expirado",
                [emails[3]] = "Pendente",
            },
            lista.ToDictionary(x => x.Email, x => x.Estado));
        Assert.All(lista, x =>
        {
            Assert.Equal(c.PerfilConsulta.Nome, x.Perfil);
            Assert.Equal(c.PerfilConsulta.Id, x.PerfilId);
            Assert.Equal(c.Administrador.Id, x.ConvidadoPorId);
            Assert.Equal(c.Administrador.Nome, x.ConvidadoPor);
        });
        Assert.Equal("Pendente", lista[0].Estado);
        Assert.Equal(lista.OrderByDescending(x => x.ExpiraEm).Select(x => x.ExpiraEm), lista.Select(x => x.ExpiraEm));
    }

    [Theory]
    [MemberData(nameof(CasosEstado))]
    public async Task Cancelar_PendenteOuExpirado_Responde204(string sgbd, Estado estado)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        using var criada = await ConvidarAsync(host, c, NovoEmail());
        var convite = await LerConviteAsync(criada);
        await EsperarAsync(host);
        if (estado == Estado.Expirado)
        {
            c = await AvancarAsync(host, c, TimeSpan.FromDays(8));
        }

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{convite.Id}", c.TokenAdministrador, c.Empresa.ToString());

        Assert.Equal(204, (int)resposta.StatusCode);
        Assert.Equal(EstadoConvite.Cancelado, Assert.Single(await host.LerConvitesAsync(c.Empresa)).Estado);
        await EsperarTotalAsync(host, 1);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Reenviar_Expirado_RenovaEEnviaLinkNovo(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        using var criada = await ConvidarAsync(host, c, NovoEmail());
        var convite = await LerConviteAsync(criada);
        var tokenAntigo = LerToken(await EsperarAsync(host));
        c = await AvancarAsync(host, c, TimeSpan.FromDays(8));

        using var resposta = await host.PedidoAsync(HttpMethod.Post, $"{Rota}/{convite.Id}/reenviar", c.TokenAdministrador, c.Empresa.ToString());

        Assert.Equal(200, (int)resposta.StatusCode);
        var renovado = await LerConviteAsync(resposta);
        Assert.Equal(convite.Id, renovado.Id);
        Assert.Equal("Pendente", renovado.Estado);
        Assert.Equal((host.Relogio.Agora + Validade).UtcDateTime, renovado.ExpiraEm, TimeSpan.FromSeconds(1));
        var mensagem = await EsperarAsync(host);
        Assert.Equal("convite", mensagem.Tipo);
        var tokenNovo = LerToken(mensagem);
        Assert.NotEqual(tokenAntigo, tokenNovo);
        Assert.Equal(convite.Id, IdDoToken(host, tokenNovo));
    }

    [Theory]
    [MemberData(nameof(CasosRecusa))]
    public async Task CancelarEReenviar_Recusas(string sgbd, Verbo verbo, Recusa recusa)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var administrador = await host.PerfilAdministradorAsync(c.Empresa);
        var empresaB = await host.CriarEmpresaAsync(c.Administrador.Id);
        var perfilB = await host.CriarPerfilAsync(empresaB, "Consulta");
        var conviteId = Guid.NewGuid();
        var token = c.TokenAdministrador;
        switch (recusa)
        {
            case Recusa.OutraEmpresa:
                conviteId = (await SemearAsync(host, empresaB, c.Administrador.Id, NovoEmail(), perfilB.Id)).Id;
                break;
            case Recusa.JaCancelado:
                conviteId = (await SemearAsync(host, c.Empresa, c.Administrador.Id, NovoEmail(), c.PerfilConsulta.Id)).Id;
                using (var cancelada = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{conviteId}", token, c.Empresa.ToString()))
                {
                    Assert.Equal(204, (int)cancelada.StatusCode);
                }

                break;
            case Recusa.NaoCabe:
                conviteId = (await SemearAsync(host, c.Empresa, c.Administrador.Id, NovoEmail(), administrador.Id)).Id;
                token = c.TokenIt;
                break;
        }

        var antes = Instantaneo(await host.LerConvitesAsync(c.Empresa));
        var antesB = Instantaneo(await host.LerConvitesAsync(empresaB));
        var (estado, detalhe) = recusa switch
        {
            Recusa.Inexistente or Recusa.OutraEmpresa => (404, "O convite não existe."),
            Recusa.JaCancelado => (409, "O convite não está pendente."),
            _ => (403, MensagemNaoCabe),
        };

        using var resposta = verbo == Verbo.Cancelar
            ? await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{conviteId}", token, c.Empresa.ToString())
            : await host.PedidoAsync(HttpMethod.Post, $"{Rota}/{conviteId}/reenviar", token, c.Empresa.ToString());

        await HostApi.ConferirProblemaAsync(resposta, estado, detalhe);
        Assert.Equal(antes, Instantaneo(await host.LerConvitesAsync(c.Empresa)));
        Assert.Equal(antesB, Instantaneo(await host.LerConvitesAsync(empresaB)));
        await EsperarTotalAsync(host, 0);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Reenviar_QuartoNaHora_Responde429ENadaMuda(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var convite = await SemearAsync(host, c.Empresa, c.Administrador.Id, NovoEmail(), c.PerfilConsulta.Id);
        for (var i = 0; i < 3; i++)
        {
            using var ok = await host.PedidoAsync(HttpMethod.Post, $"{Rota}/{convite.Id}/reenviar", c.TokenAdministrador, c.Empresa.ToString());
            Assert.Equal(200, (int)ok.StatusCode);
            await EsperarAsync(host);
        }

        var antes = Instantaneo(await host.LerConvitesAsync(c.Empresa));
        using var quarto = await host.PedidoAsync(HttpMethod.Post, $"{Rota}/{convite.Id}/reenviar", c.TokenAdministrador, c.Empresa.ToString());

        await HostApi.ConferirProblemaAsync(quarto, 429, MensagemLimite);
        Assert.True(quarto.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal(antes, Instantaneo(await host.LerConvitesAsync(c.Empresa)));
        await EsperarTotalAsync(host, 3);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convites_SemEnvio(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var existente = await SemearAsync(host, c.Empresa, c.Administrador.Id, NovoEmail(), c.PerfilConsulta.Id);
        var paraCancelar = await SemearAsync(host, c.Empresa, c.Administrador.Id, NovoEmail(), c.PerfilConsulta.Id);

        using var convidar = await ConvidarAsync(host, c, NovoEmail());
        using var reenviar = await host.PedidoAsync(HttpMethod.Post, $"{Rota}/{existente.Id}/reenviar", c.TokenAdministrador, c.Empresa.ToString());
        using var listar = await host.PedidoAsync(HttpMethod.Get, Rota, c.TokenAdministrador, c.Empresa.ToString());
        using var cancelar = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{paraCancelar.Id}", c.TokenAdministrador, c.Empresa.ToString());

        Assert.Equal(503, (int)convidar.StatusCode);
        Assert.Equal(503, (int)reenviar.StatusCode);
        Assert.Equal(200, (int)listar.StatusCode);
        Assert.Equal(204, (int)cancelar.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convites_SemPermissao_Responde403(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var (tokenConsulta, _) = await host.ObterTokensAsync(c.Consulta);
        var convite = await SemearAsync(host, c.Empresa, c.Administrador.Id, NovoEmail(), c.PerfilConsulta.Id);
        var antes = Instantaneo(await host.LerConvitesAsync(c.Empresa));
        var empresa = c.Empresa.ToString();

        var pedidos = new[]
        {
            await host.PedidoAsync(HttpMethod.Post, Rota, tokenConsulta, empresa, HostApi.CorpoConvidar(NovoEmail(), c.PerfilConsulta.Id)),
            await host.PedidoAsync(HttpMethod.Get, Rota, tokenConsulta, empresa),
            await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{convite.Id}", tokenConsulta, empresa),
            await host.PedidoAsync(HttpMethod.Post, $"{Rota}/{convite.Id}/reenviar", tokenConsulta, empresa),
        };

        foreach (var resposta in pedidos)
        {
            await HostApi.ConferirProblemaAsync(resposta, 403, "O seu perfil nesta empresa não tem a permissão «Acessos.Gerir».");
            resposta.Dispose();
        }

        Assert.Equal(antes, Instantaneo(await host.LerConvitesAsync(c.Empresa)));
        await EsperarTotalAsync(host, 0);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Convites_Logs_SemTokenNemEmail(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = NovoEmail();
        using var primeiro = await ConvidarAsync(host, c, email);
        var convite = await LerConviteAsync(primeiro);
        using var reenviado = await host.PedidoAsync(HttpMethod.Post, $"{Rota}/{convite.Id}/reenviar", c.TokenAdministrador, c.Empresa.ToString());
        using var segundo = await ConvidarAsync(host, c, email);
        using var recusado = await ConvidarAsync(host, c, email);
        Assert.Equal([201, 200, 201, 429], new[] { primeiro, reenviado, segundo, recusado }.Select(r => (int)r.StatusCode));
        await EsperarTotalAsync(host, 3);

        var proibidos = new List<string> { email, email.ToUpperInvariant() };
        foreach (var mensagem in host.Email!.Mensagens)
        {
            var token = LerToken(mensagem);
            proibidos.AddRange([token, Uri.EscapeDataString(token), PadraoLink().Match(mensagem.Texto).Value]);
        }

        Assert.All(host.Logs.Registos, r =>
        {
            var texto = $"{r.Mensagem} {r.Excepcao}";
            Assert.All(proibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
        });
    }
}

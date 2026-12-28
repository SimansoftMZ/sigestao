using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing;
using Simansoft.SiGestao.Testing.Contentores;

using static Simansoft.SiGestao.Core.Tests.Identidade.GestorAcessosTests;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class GestorConvitesTests(ContentoresSgbd contentores)
{
    public enum Destino
    {
        SemConta,
        PorConfirmar,
    }

    public enum ComAcesso
    {
        Confirmada,
        PorConfirmar,
    }

    public enum Validade
    {
        PorExpirar,
        Expirado,
    }

    public enum Passo
    {
        Cancelar,
        Reenviar,
    }

    public enum CasoNaoCabe
    {
        NovoAdministrador,
        SubstituidoDeAdministrador,
    }

    public enum Invalido
    {
        EmailInvalido,
        Perfil,
        PerfilDeOutraEmpresa,
    }

    public enum Recusa
    {
        Aceite,
        Cancelado,
        NaoCabe,
        Inexistente,
        DeOutraEmpresa,
    }

    public enum NaoAceitavel
    {
        Cancelado,
        Aceite,
        Expirado,
        PerfilApagado,
    }

    public enum Utilizadores
    {
        Inexistente,
        OutroEmail,
    }

    public enum SemDireito
    {
        SemAcesso,
        PerfilJaNaoCabe,
    }

    public enum Metodo
    {
        Convidar,
        Cancelar,
        Reenviar,
        Aceitar,
    }

    internal const string MensagemNaoPendente = "O convite não está pendente.";
    internal const string MensagemExpirado = "O convite expirou.";
    internal const string MensagemPerfilApagado = "O perfil do convite foi apagado.";
    internal const string MensagemEmailPorConfirmar = "A conta tem o email por confirmar.";
    internal const string MensagemConviteAlterado = "O convite foi alterado entretanto; leia-o de novo.";
    internal const string ConviteInexistente = "O convite não existe na empresa activa.";
    internal const string EmailInvalido = "O email é obrigatório, com até 256 caracteres e sem espaços no início nem no fim.";

    private const string EmailNovo = "novo@exemplo.test";

    private static readonly Passo[] Passos = [Passo.Cancelar, Passo.Reenviar];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static IEnumerable<TheoryDataRow<string, Destino>> CasosDestino => Sgbds.Com(Destino.SemConta, Destino.PorConfirmar);

    public static IEnumerable<TheoryDataRow<string, ComAcesso>> CasosComAcesso => Sgbds.Com(ComAcesso.Confirmada, ComAcesso.PorConfirmar);

    public static IEnumerable<TheoryDataRow<string, Validade>> CasosValidade => Sgbds.Com(Validade.PorExpirar, Validade.Expirado);

    public static IEnumerable<TheoryDataRow<string, CasoNaoCabe>> CasosNaoCabe => Sgbds.Com(CasoNaoCabe.NovoAdministrador, CasoNaoCabe.SubstituidoDeAdministrador);

    public static IEnumerable<TheoryDataRow<string, Invalido>> CasosInvalido => Sgbds.Com(Invalido.EmailInvalido, Invalido.Perfil, Invalido.PerfilDeOutraEmpresa);

    public static IEnumerable<TheoryDataRow<string, NaoAceitavel>> CasosNaoAceitavel =>
        Sgbds.Com(NaoAceitavel.Cancelado, NaoAceitavel.Aceite, NaoAceitavel.Expirado, NaoAceitavel.PerfilApagado);

    public static IEnumerable<TheoryDataRow<string, Utilizadores>> CasosUtilizador => Sgbds.Com(Utilizadores.Inexistente, Utilizadores.OutroEmail);

    public static IEnumerable<TheoryDataRow<string, SemDireito>> CasosSemDireito => Sgbds.Com(SemDireito.SemAcesso, SemDireito.PerfilJaNaoCabe);

    public static IEnumerable<TheoryDataRow<string, Metodo>> CasosMetodo => Sgbds.Com(Metodo.Convidar, Metodo.Cancelar, Metodo.Reenviar, Metodo.Aceitar);

    public static IEnumerable<TheoryDataRow<string, Passo, Validade>> CasosPassoEValidade =>
        Sgbds.Todos.SelectMany(t => Passos.SelectMany(p => new[] { Validade.PorExpirar, Validade.Expirado }
            .Select(v => new TheoryDataRow<string, Passo, Validade>(t.Data, p, v) { Traits = t.Traits })));

    public static IEnumerable<TheoryDataRow<string, Passo, Recusa>> CasosPassoERecusa =>
        Sgbds.Todos.SelectMany(t => Passos.SelectMany(p => new[] { Recusa.Aceite, Recusa.Cancelado, Recusa.NaoCabe, Recusa.Inexistente, Recusa.DeOutraEmpresa }
            .Select(r => new TheoryDataRow<string, Passo, Recusa>(t.Data, p, r) { Traits = t.Traits })));

    private static RelogioFixo Antes(int dias) => new(Relogio.GetUtcNow().AddDays(-dias));

    private static Task<Convite> GravarPendenteAsync(BaseTeste bd, Cenario cen, string email, Validade validade = Validade.PorExpirar) =>
        GravarConviteAsync(bd, bd.A, email, cen.PerfilConsulta, cen.Admin.Id, relogio: validade == Validade.Expirado ? Antes(8) : null);

    private static (EstadoConvite Estado, int Versao) Estado(List<Convite> convites, Guid id)
    {
        var convite = Assert.Single(convites, c => c.Id == id);
        return (convite.Estado, convite.Versao);
    }

    private static Task ChamarAsync(ContextoTeste contexto, Metodo metodo, Cenario cen, Convite convite, Utilizador conta) =>
        metodo switch
        {
            Metodo.Convidar => GestorConvites.ConvidarAsync(contexto, cen.Admin.Id, EmailNovo, cen.PerfilConsulta, Relogio, Ct),
            Metodo.Cancelar => GestorConvites.CancelarAsync(contexto, cen.Admin.Id, convite.Id, Ct),
            Metodo.Reenviar => GestorConvites.ReenviarAsync(contexto, cen.Admin.Id, convite.Id, Relogio, Ct),
            _ => GestorConvites.AceitarAsync(contexto, convite.Id, 1, conta.Id, Relogio, Ct),
        };

    private static Task<Convite> PassoAsync(ContextoTeste contexto, Passo passo, Guid autorId, Guid conviteId, TimeProvider relogio) =>
        passo == Passo.Cancelar
            ? GestorConvites.CancelarAsync(contexto, autorId, conviteId, Ct)
            : GestorConvites.ReenviarAsync(contexto, autorId, conviteId, relogio, Ct);

    private async Task<(Cenario Cen, Convite Convite, Utilizador Conta, BaseTeste Bd)> PrepararOperacaoAsync(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta", emailConfirmado: true);
        var convite = await GravarPendenteAsync(bd, cen, conta.Email);
        return (cen, convite, conta, bd);
    }

    [Theory]
    [MemberData(nameof(CasosDestino))]
    public async Task ConvidarAsync_EmailSemContaOuPorConfirmar_CriaConvitePendente(string sgbd, Destino caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var email = caso == Destino.SemConta ? EmailNovo : (await GravarUtilizadorAsync(bd, "Conta")).Email;

        var (convite, acesso) = await ExecutarAsync(bd, bd.A, c => GestorConvites.ConvidarAsync(c, cen.Admin.Id, email, cen.PerfilConsulta, Relogio, Ct));

        Assert.Null(acesso);
        Assert.NotNull(convite);
        var gravado = Assert.Single(await LerAsync<Convite>(bd));
        Assert.Equal(convite.Id, gravado.Id);
        Assert.Equal(email, gravado.Email);
        Assert.Equal(email.ToUpperInvariant(), gravado.EmailNormalizado);
        Assert.Equal(cen.PerfilConsulta, gravado.PerfilId);
        Assert.Equal((EstadoConvite.Pendente, cen.Admin.Id, 1, bd.A), (gravado.Estado, gravado.ConvidadoPorId, gravado.Versao, gravado.EmpresaId));
        Assert.Equal(Relogio.GetUtcNow().UtcDateTime + Convite.Validade, gravado.ExpiraEm);
        Assert.Equal(cen.AcessoAdmin.Id, Assert.Single(await LerAsync<Acesso>(bd)).Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ConvidarAsync_ContaConfirmadaSemAcesso_DaOAcessoSemConvite(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta", emailConfirmado: true);

        var (convite, acesso) = await ExecutarAsync(bd, bd.A, c => GestorConvites.ConvidarAsync(c, cen.Admin.Id, conta.Email, cen.PerfilConsulta, Relogio, Ct));

        Assert.Null(convite);
        Assert.NotNull(acesso);
        Assert.Equal(cen.PerfilConsulta, acesso.PerfilId);
        var gravado = Assert.Single(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id);
        Assert.Equal((acesso.Id, cen.PerfilConsulta, bd.A, 1), (gravado.Id, gravado.PerfilId, gravado.EmpresaId, gravado.Versao));
        Assert.Empty(await LerAsync<Convite>(bd));
    }

    [Theory]
    [MemberData(nameof(CasosComAcesso))]
    public async Task ConvidarAsync_ContaComAcesso_LancaInvalidOperationException(string sgbd, ComAcesso caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta", emailConfirmado: caso == ComAcesso.Confirmada);
        await GravarAcessoAsync(bd, bd.A, conta.Id, cen.PerfilConsulta);

        var ex = await RecusarAsync<InvalidOperationException>(
            bd, bd.A, c => GestorConvites.ConvidarAsync(c, cen.Admin.Id, conta.Email, cen.PerfilConsulta, Relogio, Ct));

        Assert.Equal(JaTemAcesso, ex.Message);
        Assert.Empty(await LerAsync<Convite>(bd));
    }

    [Theory]
    [MemberData(nameof(CasosValidade))]
    public async Task ConvidarAsync_PendenteDoMesmoEmail_CancelaESubstitui(string sgbd, Validade caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var consultaDeB = await GravarPerfilAsync(bd, bd.B, "Consulta");
        var anterior = await GravarPendenteAsync(bd, cen, EmailNovo, caso);
        var deB = await GravarConviteAsync(bd, bd.B, EmailNovo, consultaDeB.Id, cen.Admin.Id);
        var deOutroEmail = await GravarPendenteAsync(bd, cen, "outro@exemplo.test");

        var (novo, acesso) = await ExecutarAsync(bd, bd.A, c => GestorConvites.ConvidarAsync(c, cen.Admin.Id, EmailNovo, cen.PerfilIt, Relogio, Ct));

        Assert.Null(acesso);
        Assert.NotNull(novo);
        var convites = await LerAsync<Convite>(bd);
        Assert.Equal(4, convites.Count);
        Assert.Equal((EstadoConvite.Cancelado, 2), Estado(convites, anterior.Id));
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(convites, novo.Id));
        Assert.Equal(cen.PerfilIt, Assert.Single(convites, c => c.Id == novo.Id).PerfilId);
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(convites, deB.Id));
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(convites, deOutroEmail.Id));
    }

    [Theory]
    [MemberData(nameof(CasosNaoCabe))]
    public async Task ConvidarAsync_PerfilQueNaoCabe_LancaUnauthorizedAccessException(string sgbd, CasoNaoCabe caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var autorIt = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor IT");
        var perfilId = caso == CasoNaoCabe.NovoAdministrador ? cen.PerfilAdministrador : cen.PerfilConsulta;
        if (caso == CasoNaoCabe.SubstituidoDeAdministrador)
        {
            await GravarConviteAsync(bd, bd.A, EmailNovo, cen.PerfilAdministrador, cen.Admin.Id);
        }

        var ex = await RecusarAsync<UnauthorizedAccessException>(
            bd, bd.A, c => GestorConvites.ConvidarAsync(c, autorIt.UtilizadorId, EmailNovo, perfilId, Relogio, Ct));

        Assert.Equal(NaoCabe, ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosInvalido))]
    public async Task ConvidarAsync_EmailOuPerfilInvalido_LancaArgumentException(string sgbd, Invalido caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var deB = await GravarPerfilAsync(bd, bd.B, "Consulta");
        var (email, perfilId, parametro, mensagem) = caso switch
        {
            Invalido.EmailInvalido => (" novo@exemplo.test", cen.PerfilConsulta, "email", EmailInvalido),
            Invalido.Perfil => (EmailNovo, Guid.CreateVersion7(), "perfilId", PerfilInexistente),
            _ => (EmailNovo, deB.Id, "perfilId", PerfilInexistente),
        };

        var ex = await RecusarAsync<ArgumentException>(bd, bd.A, c => GestorConvites.ConvidarAsync(c, cen.Admin.Id, email, perfilId, Relogio, Ct));

        AssertArgumento(ex, parametro, mensagem);
        Assert.Empty(await LerAsync<Convite>(bd));
    }

    [Theory]
    [MemberData(nameof(CasosPassoEValidade))]
    public async Task CancelarOuReenviar_Pendente_Grava(string sgbd, Passo passo, Validade validade)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var convite = await GravarPendenteAsync(bd, cen, EmailNovo, validade);
        var outro = await GravarPendenteAsync(bd, cen, "outro@exemplo.test");
        var depois = new RelogioFixo(Relogio.GetUtcNow().AddDays(3));

        var devolvido = await ExecutarAsync(bd, bd.A, c =>
            passo == Passo.Cancelar
                ? GestorConvites.CancelarAsync(c, cen.Admin.Id, convite.Id, Ct)
                : GestorConvites.ReenviarAsync(c, cen.Admin.Id, convite.Id, depois, Ct));

        var convites = await LerAsync<Convite>(bd);
        var gravado = Assert.Single(convites, c => c.Id == convite.Id);
        Assert.Equal(convite.Id, devolvido.Id);
        Assert.Equal(gravado.Estado, devolvido.Estado);
        Assert.Equal(2, gravado.Versao);
        if (passo == Passo.Cancelar)
        {
            Assert.Equal(EstadoConvite.Cancelado, gravado.Estado);
            Assert.Equal(convite.ExpiraEm, gravado.ExpiraEm);
        }
        else
        {
            Assert.Equal(EstadoConvite.Pendente, gravado.Estado);
            Assert.Equal(depois.GetUtcNow().UtcDateTime + Convite.Validade, gravado.ExpiraEm);
        }

        Assert.Equal((EstadoConvite.Pendente, 1), Estado(convites, outro.Id));
    }

    [Theory]
    [MemberData(nameof(CasosPassoERecusa))]
    public async Task CancelarOuReenviar_PorCaso_Lanca(string sgbd, Passo passo, Recusa caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var consultaDeB = await GravarPerfilAsync(bd, bd.B, "Consulta");
        var autorIt = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor IT");
        var aceite = await GravarConviteAsync(bd, bd.A, "aceite@exemplo.test", cen.PerfilConsulta, cen.Admin.Id, EstadoConvite.Aceite);
        var cancelado = await GravarConviteAsync(bd, bd.A, "cancelado@exemplo.test", cen.PerfilConsulta, cen.Admin.Id, EstadoConvite.Cancelado);
        var deAdministrador = await GravarConviteAsync(bd, bd.A, "admin@exemplo.test", cen.PerfilAdministrador, cen.Admin.Id);
        var deB = await GravarConviteAsync(bd, bd.B, "deb@exemplo.test", consultaDeB.Id, cen.Admin.Id);
        var (autorId, conviteId) = caso switch
        {
            Recusa.Aceite => (cen.Admin.Id, aceite.Id),
            Recusa.Cancelado => (cen.Admin.Id, cancelado.Id),
            Recusa.NaoCabe => (autorIt.UtilizadorId, deAdministrador.Id),
            Recusa.Inexistente => (cen.Admin.Id, Guid.CreateVersion7()),
            _ => (cen.Admin.Id, deB.Id),
        };
        Task Operar(ContextoTeste c) => PassoAsync(c, passo, autorId, conviteId, Relogio);

        switch (caso)
        {
            case Recusa.Aceite or Recusa.Cancelado:
                Assert.Equal(MensagemNaoPendente, (await RecusarAsync<InvalidOperationException>(bd, bd.A, Operar)).Message);
                break;
            case Recusa.NaoCabe:
                Assert.Equal(NaoCabe, (await RecusarAsync<UnauthorizedAccessException>(bd, bd.A, Operar)).Message);
                break;
            default:
                AssertArgumento(await RecusarAsync<ArgumentException>(bd, bd.A, Operar), "conviteId", ConviteInexistente);
                break;
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AceitarAsync_ContaConfirmadaDoEmail_DaOAcessoEMarcaAceite(string sgbd)
    {
        var (cen, convite, conta, bd) = await PrepararOperacaoAsync(sgbd);

        var acesso = await ExecutarAsync(bd, bd.A, c => GestorConvites.AceitarAsync(c, convite.Id, 1, conta.Id, Relogio, Ct));

        var gravado = Assert.Single(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id);
        Assert.Equal((acesso.Id, cen.PerfilConsulta, bd.A), (gravado.Id, gravado.PerfilId, gravado.EmpresaId));
        Assert.Equal((EstadoConvite.Aceite, 2), Estado(await LerAsync<Convite>(bd), convite.Id));
    }

    [Theory]
    [MemberData(nameof(CasosNaoAceitavel))]
    public async Task AceitarAsync_ConviteNaoAceitavel_LancaInvalidOperationException(string sgbd, NaoAceitavel caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta", emailConfirmado: true);
        var temporario = await GravarPerfilAsync(bd, bd.A, "Temporario");
        var (estado, perfilId, relogio) = caso switch
        {
            NaoAceitavel.Cancelado => (EstadoConvite.Cancelado, cen.PerfilConsulta, Relogio),
            NaoAceitavel.Aceite => (EstadoConvite.Aceite, cen.PerfilConsulta, Relogio),
            NaoAceitavel.Expirado => (EstadoConvite.Pendente, cen.PerfilConsulta, Antes(8)),
            _ => (EstadoConvite.Pendente, temporario.Id, Relogio),
        };
        var convite = await GravarConviteAsync(bd, bd.A, conta.Email, perfilId, cen.Admin.Id, estado, relogio);
        if (caso == NaoAceitavel.PerfilApagado)
        {
            await using var contexto = bd.Abrir(bd.A);
            // Com o convite seguido, apagar o perfil põe-lhe o PerfilId a nulo.
            await contexto.Set<Convite>().AsTracking().SingleAsync(c => c.Id == convite.Id, Ct);
            contexto.Remove(await contexto.Set<Perfil>().Include(p => p.Permissoes).AsTracking().SingleAsync(p => p.Id == temporario.Id, Ct));
            await contexto.SaveChangesAsync(Ct);
        }

        // Apagar o perfil gravou o convite, que passou à versão 2.
        var versao = caso == NaoAceitavel.PerfilApagado ? 2 : 1;
        var ex = await RecusarAsync<InvalidOperationException>(bd, bd.A, c => GestorConvites.AceitarAsync(c, convite.Id, versao, conta.Id, Relogio, Ct));

        var esperada = caso switch
        {
            NaoAceitavel.Expirado => MensagemExpirado,
            NaoAceitavel.PerfilApagado => MensagemPerfilApagado,
            _ => MensagemNaoPendente,
        };
        Assert.Equal(esperada, ex.Message);
        Assert.DoesNotContain(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AceitarAsync_ConviteSubstituido_LancaDbUpdateConcurrencyException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta");
        var primeiro = await GravarPendenteAsync(bd, cen, conta.Email);
        await ExecutarAsync(bd, bd.A, c => GestorConvites.ConvidarAsync(c, cen.Admin.Id, conta.Email, cen.PerfilConsulta, Relogio, Ct));

        var ex = await RecusarAsync<DbUpdateConcurrencyException>(
            bd, bd.A, c => GestorConvites.AceitarAsync(c, primeiro.Id, 1, conta.Id, Relogio, Ct));

        Assert.Equal(MensagemConviteAlterado, ex.Message);
        Assert.Equal((EstadoConvite.Cancelado, 2), Estado(await LerAsync<Convite>(bd), primeiro.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AceitarAsync_ContaPorConfirmar_LancaInvalidOperationExceptionEFicaPendente(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta");
        var convite = await GravarPendenteAsync(bd, cen, conta.Email);

        var ex = await RecusarAsync<InvalidOperationException>(
            bd, bd.A, c => GestorConvites.AceitarAsync(c, convite.Id, 1, conta.Id, Relogio, Ct));

        Assert.Equal(MensagemEmailPorConfirmar, ex.Message);
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(await LerAsync<Convite>(bd), convite.Id));
        Assert.DoesNotContain(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id);
    }

    [Theory]
    [MemberData(nameof(CasosSemDireito))]
    public async Task AceitarAsync_ConvidanteSemDireito_LancaInvalidOperationException(string sgbd, SemDireito caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta", emailConfirmado: true);
        var convidante = await GravarUtilizadorAsync(bd, "Convidante");
        if (caso == SemDireito.PerfilJaNaoCabe)
        {
            await GravarAcessoAsync(bd, bd.A, convidante.Id, cen.PerfilIt);
        }

        // O perfil Administrador não cabe nas permissões do «IT».
        var convite = await GravarConviteAsync(bd, bd.A, conta.Email, cen.PerfilAdministrador, convidante.Id);

        var ex = await RecusarAsync<InvalidOperationException>(
            bd, bd.A, c => GestorConvites.AceitarAsync(c, convite.Id, 1, conta.Id, Relogio, Ct));

        Assert.Equal(GestorConvites.MensagemConvidante, ex.Message);
        Assert.DoesNotContain(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id);
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(await LerAsync<Convite>(bd), convite.Id));
    }

    [Theory]
    [MemberData(nameof(CasosUtilizador))]
    public async Task AceitarAsync_UtilizadorQueNaoEDoConvite_LancaArgumentException(string sgbd, Utilizadores caso)
    {
        var (_, convite, _, bd) = await PrepararOperacaoAsync(sgbd);
        var outro = await GravarUtilizadorAsync(bd, "Outro", emailConfirmado: true);
        var (utilizadorId, mensagem) = caso == Utilizadores.Inexistente
            ? (Guid.CreateVersion7(), UtilizadorInexistente)
            : (outro.Id, "O utilizador não é o do convite.");

        var ex = await RecusarAsync<ArgumentException>(bd, bd.A, c => GestorConvites.AceitarAsync(c, convite.Id, 1, utilizadorId, Relogio, Ct));

        AssertArgumento(ex, "utilizadorId", mensagem);
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(await LerAsync<Convite>(bd), convite.Id));
    }

    [Theory]
    [MemberData(nameof(CasosMetodo))]
    public async Task Operar_SemTransaccao_LancaInvalidOperationException(string sgbd, Metodo metodo)
    {
        var (cen, convite, conta, bd) = await PrepararOperacaoAsync(sgbd);

        var ex = await RecusarAsync<InvalidOperationException>(bd, bd.A, c => ChamarAsync(c, metodo, cen, convite, conta), comTransaccao: false);

        Assert.Equal("O GestorConvites exige uma transacção activa.", ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosMetodo))]
    public async Task Operar_ComAlteracoesPendentes_LancaInvalidOperationException(string sgbd, Metodo metodo)
    {
        var (cen, convite, conta, bd) = await PrepararOperacaoAsync(sgbd);

        var ex = await RecusarAsync<InvalidOperationException>(
            bd, bd.A, c => ChamarAsync(c, metodo, cen, convite, conta), preparar: c => c.Add(new Perfil("Pendente", [], new CatalogoPermissoes(PermissoesBase.Todas))));

        Assert.Equal("O GestorConvites exige um contexto sem alterações pendentes.", ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosMetodo))]
    public async Task Operar_SemEmpresaActiva_LancaInvalidOperationException(string sgbd, Metodo metodo)
    {
        var (cen, convite, conta, bd) = await PrepararOperacaoAsync(sgbd);

        var ex = await RecusarAsync<InvalidOperationException>(bd, null, c => ChamarAsync(c, metodo, cen, convite, conta));

        Assert.Equal(SemEmpresa, ex.Message);
    }
}

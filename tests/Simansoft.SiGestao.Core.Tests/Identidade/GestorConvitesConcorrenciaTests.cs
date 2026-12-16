using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

using static Simansoft.SiGestao.Core.Tests.Identidade.GestorAcessosTests;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

[Collection(nameof(GestorAcessosConcorrenciaTests))]
public class GestorConvitesConcorrenciaTests(ContentoresSgbd contentores)
{
    public enum Pendentes
    {
        DoisConvites,
        ConviteEDarAcesso,
    }

    public enum Disputa
    {
        ApagarPerfilEConvidar,
        ApagarPerfilEDarAcesso,
        ConvidarEApagarPerfil,
        DarAcessoEConvidar,
    }

    public enum Aceitacao
    {
        AceitarEDarAcesso,
        AceitarEConvidar,
        DarAcessoEAceitar,
        ConvidarEAceitar,
        AceitarECancelar,
        CancelarEAceitar,
    }

    public static IEnumerable<TheoryDataRow<string, Aceitacao>> CasosAceitacao => Sgbds.Com(
        Aceitacao.AceitarEDarAcesso, Aceitacao.AceitarEConvidar, Aceitacao.DarAcessoEAceitar,
        Aceitacao.ConvidarEAceitar, Aceitacao.AceitarECancelar, Aceitacao.CancelarEAceitar);

    public static IEnumerable<TheoryDataRow<string, Pendentes>> CasosPendentes => Sgbds.Com(Pendentes.DoisConvites, Pendentes.ConviteEDarAcesso);

    public static IEnumerable<TheoryDataRow<string, Disputa>> CasosDisputa =>
        Sgbds.Com(Disputa.ApagarPerfilEConvidar, Disputa.ApagarPerfilEDarAcesso, Disputa.ConvidarEApagarPerfil, Disputa.DarAcessoEConvidar);

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(CasosPendentes))]
    public async Task EscritasEmSimultaneo_PendenteDoMesmoEmail_SegundaEsperaECancelaOPendente(string sgbd, Pendentes caso)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta");
        await using var contexto1 = bd.Abrir(bd.A);
        await using var contexto2 = bd.Abrir(bd.A);
        await using var transaccao1 = await contexto1.Database.BeginTransactionAsync(ct);
        await using var transaccao2 = await contexto2.Database.BeginTransactionAsync(ct);
        var (primeiro, _) = await GestorConvites.ConvidarAsync(contexto1, cen.Admin.Id, conta.Email, cen.PerfilConsulta, Relogio, ct);

        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task tarefa2 = caso == Pendentes.DoisConvites
            ? GestorConvites.ConvidarAsync(contexto2, cen.Admin.Id, conta.Email, cen.PerfilIt, Relogio, cancelamento.Token)
            : GestorAcessos.DarAcessoAsync(contexto2, cen.Admin.Id, conta.Id, cen.PerfilConsulta, cancelamento.Token);
        var ex = await GestorAcessosConcorrenciaTests.EsperarAposCommitAsync(tarefa2, cancelamento, transaccao1);

        Assert.Null(ex);
        await transaccao2.CommitAsync(ct);
        var convites = await LerAsync<Convite>(bd);
        Assert.Equal((EstadoConvite.Cancelado, 2), Estado(convites, primeiro!.Id));
        if (caso == Pendentes.DoisConvites)
        {
            var segundo = Assert.Single(convites, c => c.Id != primeiro.Id);
            Assert.Equal((EstadoConvite.Pendente, 1, cen.PerfilIt), (segundo.Estado, segundo.Versao, segundo.PerfilId));
            Assert.DoesNotContain(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id);
        }
        else
        {
            Assert.Single(convites);
            Assert.Equal(cen.PerfilConsulta, Assert.Single(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id).PerfilId);
        }
    }

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(CasosDisputa))]
    public async Task EscritasEmSimultaneo_PerfilOuContaDisputados_SegundaEsperaERecebeRecusa(string sgbd, Disputa caso)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta");
        var disputado = await GravarPerfilAsync(bd, bd.A, "Disputado");
        await using var contexto1 = bd.Abrir(bd.A);
        await using var contexto2 = bd.Abrir(bd.A);
        await using var transaccao1 = await contexto1.Database.BeginTransactionAsync(ct);
        await using var transaccao2 = await contexto2.Database.BeginTransactionAsync(ct);
        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task tarefa2;
        switch (caso)
        {
            case Disputa.ApagarPerfilEConvidar:
                await GestorAcessos.ApagarPerfilAsync(contexto1, cen.Admin.Id, disputado.Id, ct);
                tarefa2 = GestorConvites.ConvidarAsync(contexto2, cen.Admin.Id, conta.Email, disputado.Id, Relogio, cancelamento.Token);
                break;
            case Disputa.ApagarPerfilEDarAcesso:
                await GestorAcessos.ApagarPerfilAsync(contexto1, cen.Admin.Id, disputado.Id, ct);
                tarefa2 = GestorAcessos.DarAcessoAsync(contexto2, cen.Admin.Id, conta.Id, disputado.Id, cancelamento.Token);
                break;
            case Disputa.ConvidarEApagarPerfil:
                await GestorConvites.ConvidarAsync(contexto1, cen.Admin.Id, conta.Email, disputado.Id, Relogio, ct);
                tarefa2 = GestorAcessos.ApagarPerfilAsync(contexto2, cen.Admin.Id, disputado.Id, cancelamento.Token);
                break;
            default:
                await GestorAcessos.DarAcessoAsync(contexto1, cen.Admin.Id, conta.Id, cen.PerfilConsulta, ct);
                tarefa2 = GestorConvites.ConvidarAsync(contexto2, cen.Admin.Id, conta.Email, cen.PerfilConsulta, Relogio, cancelamento.Token);
                break;
        }

        var ex = await GestorAcessosConcorrenciaTests.EsperarRecusaAsync(tarefa2, cancelamento, transaccao1);

        await transaccao2.RollbackAsync(ct);
        switch (caso)
        {
            case Disputa.ApagarPerfilEConvidar or Disputa.ApagarPerfilEDarAcesso:
                AssertArgumento(Assert.IsType<ArgumentException>(ex), "perfilId", PerfilInexistente);
                Assert.DoesNotContain(await LerAsync<Perfil>(bd), p => p.Id == disputado.Id);
                Assert.Empty(await LerAsync<Convite>(bd));
                Assert.DoesNotContain(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id);
                break;
            case Disputa.ConvidarEApagarPerfil:
                Assert.Equal(PerfilTemConvites, Assert.IsType<InvalidOperationException>(ex).Message);
                Assert.Contains(await LerAsync<Perfil>(bd), p => p.Id == disputado.Id);
                Assert.Equal(EstadoConvite.Pendente, Assert.Single(await LerAsync<Convite>(bd)).Estado);
                break;
            default:
                Assert.Equal(JaTemAcesso, Assert.IsType<InvalidOperationException>(ex).Message);
                Assert.Empty(await LerAsync<Convite>(bd));
                Assert.Single(await LerAsync<Acesso>(bd), a => a.UtilizadorId == conta.Id);
                break;
        }
    }

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(CasosAceitacao))]
    public async Task AceitarAsync_EmSimultaneoComOutraEscritaNoConvite_SoUmaVenceEASegundaRecebeRecusa(string sgbd, Aceitacao caso)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var conta = await GravarUtilizadorAsync(bd, "Conta", emailConfirmado: true);
        var convite = await GravarConviteAsync(bd, bd.A, conta.Email, cen.PerfilConsulta, cen.Admin.Id);
        await using var contexto1 = bd.Abrir(bd.A);
        await using var contexto2 = bd.Abrir(bd.A);
        await using var transaccao1 = await contexto1.Database.BeginTransactionAsync(ct);
        await using var transaccao2 = await contexto2.Database.BeginTransactionAsync(ct);
        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task tarefa2;
        switch (caso)
        {
            case Aceitacao.AceitarEDarAcesso:
                await GestorConvites.AceitarAsync(contexto1, convite.Id, 1, conta.Id, Relogio, ct);
                tarefa2 = GestorAcessos.DarAcessoAsync(contexto2, cen.Admin.Id, conta.Id, cen.PerfilIt, cancelamento.Token);
                break;
            case Aceitacao.AceitarEConvidar:
                await GestorConvites.AceitarAsync(contexto1, convite.Id, 1, conta.Id, Relogio, ct);
                tarefa2 = GestorConvites.ConvidarAsync(contexto2, cen.Admin.Id, conta.Email, cen.PerfilIt, Relogio, cancelamento.Token);
                break;
            case Aceitacao.DarAcessoEAceitar:
                await GestorAcessos.DarAcessoAsync(contexto1, cen.Admin.Id, conta.Id, cen.PerfilIt, ct);
                tarefa2 = GestorConvites.AceitarAsync(contexto2, convite.Id, 1, conta.Id, Relogio, cancelamento.Token);
                break;
            case Aceitacao.ConvidarEAceitar:
                await GestorConvites.ConvidarAsync(contexto1, cen.Admin.Id, conta.Email, cen.PerfilIt, Relogio, ct);
                tarefa2 = GestorConvites.AceitarAsync(contexto2, convite.Id, 1, conta.Id, Relogio, cancelamento.Token);
                break;
            case Aceitacao.AceitarECancelar:
                await GestorConvites.AceitarAsync(contexto1, convite.Id, 1, conta.Id, Relogio, ct);
                tarefa2 = GestorConvites.CancelarAsync(contexto2, cen.Admin.Id, convite.Id, cancelamento.Token);
                break;
            default:
                await GestorConvites.CancelarAsync(contexto1, cen.Admin.Id, convite.Id, ct);
                tarefa2 = GestorConvites.AceitarAsync(contexto2, convite.Id, 1, conta.Id, Relogio, cancelamento.Token);
                break;
        }

        var ex = await GestorAcessosConcorrenciaTests.EsperarRecusaAsync(tarefa2, cancelamento, transaccao1);

        await transaccao2.RollbackAsync(ct);
        var convites = await LerAsync<Convite>(bd);
        var acessos = await LerAsync<Acesso>(bd);
        Assert.DoesNotContain(convites, c => c.Estado == EstadoConvite.Pendente);
        switch (caso)
        {
            case Aceitacao.AceitarEDarAcesso or Aceitacao.AceitarEConvidar:
                Assert.Equal(JaTemAcesso, Assert.IsType<InvalidOperationException>(ex).Message);
                Assert.Equal(cen.PerfilConsulta, Assert.Single(acessos, a => a.UtilizadorId == conta.Id).PerfilId);
                Assert.Equal((EstadoConvite.Aceite, 2), Estado(convites, convite.Id));
                break;
            case Aceitacao.DarAcessoEAceitar or Aceitacao.ConvidarEAceitar:
                Assert.Equal(GestorConvitesTests.MensagemConviteAlterado, Assert.IsType<DbUpdateConcurrencyException>(ex).Message);
                Assert.Equal(cen.PerfilIt, Assert.Single(acessos, a => a.UtilizadorId == conta.Id).PerfilId);
                Assert.Equal((EstadoConvite.Cancelado, 2), Estado(convites, convite.Id));
                break;
            case Aceitacao.AceitarECancelar:
                Assert.Equal(GestorConvitesTests.MensagemNaoPendente, Assert.IsType<InvalidOperationException>(ex).Message);
                Assert.Equal(cen.PerfilConsulta, Assert.Single(acessos, a => a.UtilizadorId == conta.Id).PerfilId);
                Assert.Equal((EstadoConvite.Aceite, 2), Estado(convites, convite.Id));
                break;
            default:
                Assert.Equal(GestorConvitesTests.MensagemConviteAlterado, Assert.IsType<DbUpdateConcurrencyException>(ex).Message);
                Assert.DoesNotContain(acessos, a => a.UtilizadorId == conta.Id);
                Assert.Equal((EstadoConvite.Cancelado, 2), Estado(convites, convite.Id));
                break;
        }
    }

    private static (EstadoConvite Estado, int Versao) Estado(List<Convite> convites, Guid id)
    {
        var convite = Assert.Single(convites, c => c.Id == id);
        return (convite.Estado, convite.Versao);
    }
}

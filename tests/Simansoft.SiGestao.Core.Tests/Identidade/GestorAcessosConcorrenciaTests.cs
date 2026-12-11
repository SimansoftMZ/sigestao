using System.Data.Common;

using Microsoft.EntityFrameworkCore.Storage;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Core.Tests.Numeracao;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

/// <summary>Colecção sem paralelismo: o teste das largadas usa duas ligações em simultâneo e os testes de espera dependem de prazos.</summary>
[CollectionDefinition(nameof(GestorAcessosConcorrenciaTests), DisableParallelization = true)]
public sealed class GestorAcessosConcorrenciaColecao;

[Collection(nameof(GestorAcessosConcorrenciaTests))]
public class GestorAcessosConcorrenciaTests(ContentoresSgbd contentores)
{
    public enum Disputa
    {
        RetirarProprio,
        MudarProprio,
        RetirarUmAoOutro,
    }

    public static IEnumerable<TheoryDataRow<string, Disputa>> CasosDisputa =>
        Sgbds.Com(Disputa.RetirarProprio, Disputa.MudarProprio, Disputa.RetirarUmAoOutro);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Confirma que a segunda tarefa não acaba com a transacção da primeira aberta; depois do commit da primeira, devolve a excepção com que acaba.
    private static async Task<Exception> EsperarRecusaAsync(Task segunda, CancellationTokenSource cancelamento, IDbContextTransaction transaccao1)
    {
        if (await Task.WhenAny(segunda, Task.Delay(TimeSpan.FromSeconds(2), Ct)) == segunda)
        {
            // Deixa passar a excepção da segunda operação, se a houver.
            await segunda;
            Assert.Fail("A segunda operação terminou com a transacção da primeira aberta.");
        }

        await transaccao1.CommitAsync(Ct);
        var ex = await Record.ExceptionAsync(() => segunda.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        if (ex is TimeoutException)
        {
            await NumeradorConcorrenciaTests.CancelarAsync(cancelamento, segunda);
            Assert.Fail("A segunda operação não terminou em 10 s depois do commit da primeira.");
        }

        return Assert.IsAssignableFrom<Exception>(ex);
    }

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(CasosDisputa))]
    public async Task MudarOuRetirarAcesso_DoisAdministradoresEmSimultaneo_SegundoEsperaERecebeRecusa(string sgbd, Disputa disputa)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await GestorAcessosTests.CriarCenarioAsync(bd, bd.A);
        var segundo = await GestorAcessosTests.NovoAcessoAsync(bd, bd.A, cen.PerfilAdministrador, "Segundo");
        await using var contexto1 = bd.Abrir(bd.A);
        await using var contexto2 = bd.Abrir(bd.A);
        await using var transaccao1 = await contexto1.Database.BeginTransactionAsync(ct);
        await using var transaccao2 = await contexto2.Database.BeginTransactionAsync(ct);
        var (escrita, alvo1, alvo2) = disputa switch
        {
            Disputa.RetirarProprio => (GestorAcessosTests.Escrita.Retirar, cen.AcessoAdmin.Id, segundo.Id),
            Disputa.MudarProprio => (GestorAcessosTests.Escrita.Mudar, cen.AcessoAdmin.Id, segundo.Id),
            _ => (GestorAcessosTests.Escrita.Retirar, segundo.Id, cen.AcessoAdmin.Id),
        };
        await GestorAcessosTests.EscreverAsync(contexto1, escrita, cen.Admin.Id, alvo1, cen.PerfilConsulta);

        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var tarefa2 = escrita == GestorAcessosTests.Escrita.Mudar
            ? GestorAcessos.MudarAcessoAsync(contexto2, segundo.UtilizadorId, alvo2, 1, cen.PerfilConsulta, cancelamento.Token)
            : GestorAcessos.RetirarAcessoAsync(contexto2, segundo.UtilizadorId, alvo2, cancelamento.Token);
        var ex = await EsperarRecusaAsync(tarefa2, cancelamento, transaccao1);

        if (disputa == Disputa.RetirarUmAoOutro)
        {
            var recusa = Assert.IsType<UnauthorizedAccessException>(ex);
            Assert.Equal(GestorAcessosTests.SemAcesso, recusa.Message);
        }
        else
        {
            var recusa = Assert.IsType<InvalidOperationException>(ex);
            Assert.Equal(GestorAcessosTests.UltimoAdministrador, recusa.Message);
        }

        await transaccao2.RollbackAsync(ct);
        Assert.Single(await GestorAcessosTests.LerAsync<Acesso>(bd), a => a.PerfilId == cen.PerfilAdministrador);
    }

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarAcessoAsync_EmpresaAComTransaccaoAberta_EmpresaBNoPrazo(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cenA = await GestorAcessosTests.CriarCenarioAsync(bd, bd.A);
        var segundoA = await GestorAcessosTests.NovoAcessoAsync(bd, bd.A, cenA.PerfilAdministrador, "Segundo A");
        var cenB = await GestorAcessosTests.CriarCenarioAsync(bd, bd.B);
        var segundoB = await GestorAcessosTests.NovoAcessoAsync(bd, bd.B, cenB.PerfilAdministrador, "Segundo B");
        await using var contextoA = bd.Abrir(bd.A);
        await using var contextoB = bd.Abrir(bd.B);
        await using var transaccaoA = await contextoA.Database.BeginTransactionAsync(ct);
        await using var transaccaoB = await contextoB.Database.BeginTransactionAsync(ct);
        await GestorAcessos.RetirarAcessoAsync(contextoA, cenA.Admin.Id, segundoA.Id, ct);

        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var tarefaB = GestorAcessos.RetirarAcessoAsync(contextoB, cenB.Admin.Id, segundoB.Id, cancelamento.Token);
        try
        {
            await tarefaB.WaitAsync(TimeSpan.FromSeconds(5), ct);
        }
        catch (TimeoutException)
        {
            await NumeradorConcorrenciaTests.CancelarAsync(cancelamento, tarefaB);
            Assert.Fail("A empresa B não retirou o acesso em 5 s com a transacção da empresa A aberta.");
            return;
        }

        await transaccaoB.CommitAsync(ct);
        await transaccaoA.CommitAsync(ct);
        var acessos = await GestorAcessosTests.LerAsync<Acesso>(bd);
        Assert.Equal(2, acessos.Count);
        Assert.Equal(cenA.AcessoAdmin.Id, Assert.Single(acessos, a => a.EmpresaId == bd.A).Id);
        Assert.Equal(cenB.AcessoAdmin.Id, Assert.Single(acessos, a => a.EmpresaId == bd.B).Id);
    }

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarPerfilAdministradorAsync_EmpresaAComTransaccaoAberta_EmpresaBNoPrazo(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cenA = await GestorAcessosTests.CriarCenarioAsync(bd, bd.A);
        var segundoA = await GestorAcessosTests.NovoAcessoAsync(bd, bd.A, cenA.PerfilAdministrador, "Segundo A");
        var utilizadorB = await GestorAcessosTests.GravarUtilizadorAsync(bd, "Utilizador B");
        await using var contextoA = bd.Abrir(bd.A);
        await using var contextoB = bd.Abrir(bd.B);
        await using var transaccaoA = await contextoA.Database.BeginTransactionAsync(ct);
        await using var transaccaoB = await contextoB.Database.BeginTransactionAsync(ct);
        await GestorAcessos.RetirarAcessoAsync(contextoA, cenA.Admin.Id, segundoA.Id, ct);

        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var tarefaB = GestorAcessos.CriarPerfilAdministradorAsync(contextoB, utilizadorB.Id, cancelamento.Token);
        try
        {
            await tarefaB.WaitAsync(TimeSpan.FromSeconds(5), ct);
        }
        catch (TimeoutException)
        {
            await NumeradorConcorrenciaTests.CancelarAsync(cancelamento, tarefaB);
            Assert.Fail("A empresa B não criou o perfil Administrador em 5 s com a transacção da empresa A aberta.");
            return;
        }

        await transaccaoB.CommitAsync(ct);
        await transaccaoA.CommitAsync(ct);
        Assert.Single(await GestorAcessosTests.LerAsync<Perfil>(bd), p => p.Administrador && p.EmpresaId == bd.B);
    }

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizadorAsync_DoisAdministradoresInstalacaoEmSimultaneo_SegundoEsperaERecebeRecusa(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var primeiro = await GestorAcessosTests.GravarUtilizadorAsync(bd, "Primeiro", administradorInstalacao: true);
        var segundo = await GestorAcessosTests.GravarUtilizadorAsync(bd, "Segundo", administradorInstalacao: true);
        await using var contexto1 = bd.Abrir(null);
        await using var contexto2 = bd.Abrir(null);
        await using var transaccao1 = await contexto1.Database.BeginTransactionAsync(ct);
        await using var transaccao2 = await contexto2.Database.BeginTransactionAsync(ct);
        await GestorAcessos.AlterarUtilizadorAsync(contexto1, segundo.Id, 1, "Segundo", false, true, ct);

        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var tarefa2 = GestorAcessos.AlterarUtilizadorAsync(contexto2, primeiro.Id, 1, "Primeiro", false, true, cancelamento.Token);
        var ex = await EsperarRecusaAsync(tarefa2, cancelamento, transaccao1);

        var recusa = Assert.IsType<InvalidOperationException>(ex);
        Assert.Equal(GestorAcessosTests.UltimoAdministradorInstalacao, recusa.Message);
        await transaccao2.RollbackAsync(ct);
        var activos = Assert.Single(await GestorAcessosTests.LerAsync<Utilizador>(bd), u => u.Activo && u.AdministradorInstalacao);
        Assert.Equal(primeiro.Id, activos.Id);
    }

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizadorAsync_DuasDesactivacoesLargadasJuntas_FicaUmAdministradorActivo(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var primeiro = await GestorAcessosTests.GravarUtilizadorAsync(bd, "Primeiro", administradorInstalacao: true);
        var segundo = await GestorAcessosTests.GravarUtilizadorAsync(bd, "Segundo", administradorInstalacao: true);

        var largada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Exception?> Desactivar(Utilizador alvo) => Task.Run(async () =>
        {
            await largada.Task;
            try
            {
                await GestorAcessosTests.ConfirmarAsync(bd, null, c => GestorAcessos.AlterarUtilizadorAsync(c, alvo.Id, 1, alvo.Nome, false, true, ct));
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }, ct);
        var tarefas = new[] { Desactivar(primeiro), Desactivar(segundo) };
        largada.SetResult();

        var resultados = await Task.WhenAll(tarefas);

        // A que falha recebe a recusa do último administrador ou um impasse (o teste não exige qual).
        var falha = Assert.Single(resultados, r => r is not null)!;
        Assert.True(
            falha is InvalidOperationException { Message: GestorAcessosTests.UltimoAdministradorInstalacao } || falha is DbException || falha.InnerException is DbException,
            $"Falha inesperada: {falha}");
        Assert.Single(await GestorAcessosTests.LerAsync<Utilizador>(bd), u => u.Activo && u.AdministradorInstalacao);
    }
}

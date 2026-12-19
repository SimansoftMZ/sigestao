using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

[Collection(nameof(GestorAcessosConcorrenciaTests))]
public class GestorFormasEntradaConcorrenciaTests(ContentoresSgbd contentores)
{
    private static readonly string[] Google = ["Google"];

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task BloquearParaRetirarAsync_DuasRemocoesEmSimultaneo_SegundaEsperaERecebeRecusa(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = new Utilizador("Ana", "ana@exemplo.test") { HashPalavraPasse = "hash" };
        await using (var preparacao = bd.Abrir(null))
        {
            preparacao.Add(utilizador);
            await preparacao.SaveChangesAsync(ct);
        }

        await FormasEntradaPersistenciaTests.GravarChaveAsync(bd, utilizador.Id, [1, 2, 3]);
        await using var contexto1 = bd.Abrir(null);
        await using var contexto2 = bd.Abrir(null);
        await using var transaccao1 = await contexto1.Database.BeginTransactionAsync(ct);
        await using var transaccao2 = await contexto2.Database.BeginTransactionAsync(ct);
        var relido = await GestorFormasEntrada.BloquearParaRetirarAsync(contexto1, utilizador.Id, true, Google, ct);
        relido.HashPalavraPasse = null;
        await contexto1.SaveChangesAsync(ct);

        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var tarefa2 = GestorFormasEntrada.BloquearParaRetirarAsync(contexto2, utilizador.Id, true, Google, cancelamento.Token);
        var ex = await GestorAcessosConcorrenciaTests.EsperarRecusaAsync(tarefa2, cancelamento, transaccao1);

        var recusa = Assert.IsType<InvalidOperationException>(ex);
        Assert.Equal(GestorFormasEntrada.MensagemUltimaFormaEntrada, recusa.Message);
        await transaccao2.RollbackAsync(ct);
        Assert.Null(Assert.Single(await GestorAcessosTests.LerAsync<Utilizador>(bd)).HashPalavraPasse);
        Assert.Single(await GestorAcessosTests.LerAsync<ChaveAcesso>(bd));
    }
}

using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class GestorFormasEntradaTests(ContentoresSgbd contentores)
{
    internal const string UltimaForma = "A conta tem de ficar com pelo menos uma forma de entrar.";

    private static readonly string[] Google = ["Google"];

    public enum Caso
    {
        ChaveComChavesDesligadas,
        LoginRemovido,
        FornecedorForaDosActivos,
        FormasDeOutroUtilizador,
    }

    public static IEnumerable<TheoryDataRow<string, Caso>> Casos =>
        Sgbds.Com(Caso.ChaveComChavesDesligadas, Caso.LoginRemovido, Caso.FornecedorForaDosActivos, Caso.FormasDeOutroUtilizador);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Utilizador> GravarComHashAsync(BaseTeste bd, string email, bool comHash = true)
    {
        var utilizador = new Utilizador("Ana", email);
        if (comHash)
        {
            utilizador.HashPalavraPasse = "hash";
        }

        await using var contexto = bd.Abrir(null);
        contexto.Add(utilizador);
        await contexto.SaveChangesAsync(Ct);
        return utilizador;
    }

    private static async Task<Utilizador> LerUtilizadorAsync(BaseTeste bd, Guid id) =>
        (await GestorAcessosTests.LerAsync<Utilizador>(bd)).Single(u => u.Id == id);

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task BloquearParaRetirarAsync_SoPalavraPasse_LancaUltimaFormaEntrada(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarComHashAsync(bd, "ana@exemplo.test");
        await using var contexto = bd.Abrir(null);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => GestorFormasEntrada.BloquearParaRetirarAsync(contexto, utilizador.Id, true, Google, Ct));

        Assert.Equal(UltimaForma, ex.Message);
        Assert.Equal(UltimaForma, GestorFormasEntrada.MensagemUltimaFormaEntrada);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task BloquearParaRetirarAsync_PalavraPasseEChaveAcesso_DevolveUtilizadorRelidoComVersaoMaisUm(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarComHashAsync(bd, "ana@exemplo.test");
        await FormasEntradaPersistenciaTests.GravarChaveAsync(bd, utilizador.Id, [1, 2, 3]);
        await using var contexto = bd.Abrir(null);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);

        var relido = await GestorFormasEntrada.BloquearParaRetirarAsync(contexto, utilizador.Id, true, Google, Ct);

        Assert.Equal(utilizador.Id, relido.Id);
        Assert.Equal(2, relido.Versao);
        Assert.Equal("hash", relido.HashPalavraPasse);
        Assert.Equal(EntityState.Unchanged, contexto.Entry(relido).State);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task BloquearParaRetirarAsync_DepoisRetirarHashEGravar_NaoDaConflitoDeVersao(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarComHashAsync(bd, "ana@exemplo.test");
        await FormasEntradaPersistenciaTests.GravarChaveAsync(bd, utilizador.Id, [1, 2, 3]);
        await using var contexto = bd.Abrir(null);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);

        var relido = await GestorFormasEntrada.BloquearParaRetirarAsync(contexto, utilizador.Id, true, Google, Ct);
        relido.HashPalavraPasse = null;
        await contexto.SaveChangesAsync(Ct);
        await transaccao.CommitAsync(Ct);

        Assert.Null((await LerUtilizadorAsync(bd, utilizador.Id)).HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task BloquearParaRetirarAsync_FormaQueNaoConta_LancaUltimaFormaEntrada(string sgbd, Caso caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarComHashAsync(bd, "ana@exemplo.test");
        var outro = await GravarComHashAsync(bd, "rui@exemplo.test", comHash: false);
        var chavesActivas = caso != Caso.ChaveComChavesDesligadas;
        switch (caso)
        {
            case Caso.ChaveComChavesDesligadas:
                await FormasEntradaPersistenciaTests.GravarChaveAsync(bd, utilizador.Id, [1]);
                break;
            case Caso.LoginRemovido:
                await FormasEntradaPersistenciaTests.GravarLoginAsync(bd, utilizador.Id, "abc", "Google", removido: true);
                break;
            case Caso.FornecedorForaDosActivos:
                await FormasEntradaPersistenciaTests.GravarLoginAsync(bd, utilizador.Id, "abc", "Microsoft");
                break;
            default:
                await FormasEntradaPersistenciaTests.GravarChaveAsync(bd, outro.Id, [1]);
                await FormasEntradaPersistenciaTests.GravarLoginAsync(bd, outro.Id, "abc", "Google");
                break;
        }

        await using var contexto = bd.Abrir(null);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => GestorFormasEntrada.BloquearParaRetirarAsync(contexto, utilizador.Id, chavesActivas, Google, Ct));

        Assert.Equal(UltimaForma, ex.Message);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task BloquearParaRetirarAsync_LoginDeFornecedorActivo_DevolveUtilizador(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarComHashAsync(bd, "ana@exemplo.test");
        await FormasEntradaPersistenciaTests.GravarLoginAsync(bd, utilizador.Id, "abc", "Google");
        await using var contexto = bd.Abrir(null);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);

        var relido = await GestorFormasEntrada.BloquearParaRetirarAsync(contexto, utilizador.Id, false, Google, Ct);

        Assert.Equal(utilizador.Id, relido.Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task BloquearParaRetirarAsync_UtilizadorInexistente_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => GestorFormasEntrada.BloquearParaRetirarAsync(contexto, Guid.NewGuid(), true, Google, Ct));

        Assert.Equal("utilizadorId", ex.ParamName);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task BloquearParaRetirarAsync_ContextoInvalido_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarComHashAsync(bd, "ana@exemplo.test");

        await using var semTransaccao = bd.Abrir(null);
        var ex1 = await Assert.ThrowsAsync<InvalidOperationException>(
            () => GestorFormasEntrada.BloquearParaRetirarAsync(semTransaccao, utilizador.Id, true, Google, Ct));
        Assert.Equal("O GestorFormasEntrada exige uma transacção activa.", ex1.Message);

        await using var pendentes = bd.Abrir(null);
        await using var transaccao = await pendentes.Database.BeginTransactionAsync(Ct);
        pendentes.Add(new Utilizador("Rui", "rui@exemplo.test"));
        var ex2 = await Assert.ThrowsAsync<InvalidOperationException>(
            () => GestorFormasEntrada.BloquearParaRetirarAsync(pendentes, utilizador.Id, true, Google, Ct));
        Assert.Equal("O GestorFormasEntrada exige um contexto sem alterações pendentes.", ex2.Message);
    }
}

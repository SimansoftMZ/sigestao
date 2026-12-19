using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class FormasEntradaPersistenciaTests(ContentoresSgbd contentores)
{
    private static readonly DateTime Momento = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    internal static async Task<Utilizador> GravarUtilizadorAsync(BaseTeste bd, string email = "ana@exemplo.test")
    {
        var utilizador = new Utilizador("Ana", email);
        await using var contexto = bd.Abrir(null);
        contexto.Add(utilizador);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return utilizador;
    }

    internal static ChaveAcesso NovaChave(Guid utilizadorId, byte[] credencial, long contador = 1) =>
        new(utilizadorId, credencial, [9, 9], contador, "usb", new byte[16], true, false, true, [1], [2], "Chave", Momento);

    internal static async Task<ChaveAcesso> GravarChaveAsync(BaseTeste bd, Guid utilizadorId, byte[] credencial, long contador = 1)
    {
        var chave = NovaChave(utilizadorId, credencial, contador);
        await using var contexto = bd.Abrir(null);
        contexto.Add(chave);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return chave;
    }

    internal static async Task<LoginExterno> GravarLoginAsync(BaseTeste bd, Guid utilizadorId, string chave, string fornecedor = "Google", bool removido = false)
    {
        var login = new LoginExterno(utilizadorId, fornecedor, chave, "ana@exemplo.test", Momento);
        if (removido)
        {
            login.Remover(Momento.AddHours(1));
        }

        await using var contexto = bd.Abrir(null);
        contexto.Add(login);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return login;
    }

    private static async Task<List<T>> LerAsync<T>(BaseTeste bd)
        where T : class
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<T>().IgnoreQueryFilters().AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_FormasEntrada_NomesTamanhosEChavesDaEspecificacao(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);
        var chave = contexto.Model.FindEntityType(typeof(ChaveAcesso))!;
        var login = contexto.Model.FindEntityType(typeof(LoginExterno))!;

        Assert.Equal("PK_ChaveAcesso", chave.FindPrimaryKey()!.GetName());
        Assert.Equal("PK_LoginExterno", login.FindPrimaryKey()!.GetName());
        Assert.Equal(["FK_ChaveAcesso_Utilizador"], chave.GetForeignKeys().Select(f => f.GetConstraintName()));
        Assert.Equal(["FK_LoginExterno_Utilizador"], login.GetForeignKeys().Select(f => f.GetConstraintName()));
        Assert.All(chave.GetForeignKeys().Concat(login.GetForeignKeys()), f =>
        {
            Assert.Equal(typeof(Utilizador), f.PrincipalEntityType.ClrType);
            Assert.Equal(DeleteBehavior.Restrict, f.DeleteBehavior);
        });
        Assert.Equal(
            ["IX_ChaveAcesso_CredencialId", "IX_ChaveAcesso_UtilizadorId"],
            chave.GetIndexes().Select(i => i.GetDatabaseName()).Order());
        Assert.Equal(
            ["IX_LoginExterno_Chave", "IX_LoginExterno_UtilizadorId"],
            login.GetIndexes().Select(i => i.GetDatabaseName()).Order());
        var nomes = new[] { chave, login }.SelectMany(e => e.GetKeys().Select(k => k.GetName())
            .Concat(e.GetForeignKeys().Select(f => f.GetConstraintName()))
            .Concat(e.GetIndexes().Select(i => i.GetDatabaseName())));
        Assert.All(nomes, n => Assert.True(n!.Length <= 30, $"«{n}» tem mais de 30 caracteres."));
        Assert.Null(chave.FindDeclaredQueryFilter("Empresa"));
        Assert.Null(login.FindDeclaredQueryFilter("Empresa"));

        var credencial = Assert.Single(chave.GetIndexes(), i => i.GetDatabaseName() == "IX_ChaveAcesso_CredencialId");
        Assert.True(credencial.IsUnique);
        Assert.Equal(["CredencialId"], credencial.Properties.Select(p => p.Name));
        var par = Assert.Single(login.GetIndexes(), i => i.GetDatabaseName() == "IX_LoginExterno_Chave");
        Assert.True(par.IsUnique);
        Assert.Equal(["Fornecedor", "ChaveFornecedor"], par.Properties.Select(p => p.Name));

        Assert.Equal(1024, chave.FindProperty("CredencialId")!.GetMaxLength());
        Assert.Equal(16, chave.FindProperty("Aaguid")!.GetMaxLength());
        Assert.Equal(200, chave.FindProperty("Transportes")!.GetMaxLength());
        Assert.Equal(100, chave.FindProperty("Nome")!.GetMaxLength());
        Assert.Equal(20, login.FindProperty("Fornecedor")!.GetMaxLength());
        Assert.Equal(1024, login.FindProperty("ChaveFornecedor")!.GetMaxLength());
        Assert.Equal(256, login.FindProperty("Email")!.GetMaxLength());
        Assert.Null(chave.FindProperty("ChavePublica")!.GetMaxLength());
        Assert.Null(chave.FindProperty("ObjectoAtestacao")!.GetMaxLength());
        Assert.Null(chave.FindProperty("ClientDataJson")!.GetMaxLength());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_ChaveAcessoGravada_DevolveCampos(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var gravada = await GravarChaveAsync(bd, utilizador.Id, [1, 2, 3], uint.MaxValue);

        var lida = Assert.Single(await LerAsync<ChaveAcesso>(bd));

        Assert.Equal(gravada.Id, lida.Id);
        Assert.Equal(utilizador.Id, lida.UtilizadorId);
        Assert.Equal([1, 2, 3], lida.CredencialId);
        Assert.Equal([9, 9], lida.ChavePublica);
        Assert.Equal(uint.MaxValue, lida.Contador);
        Assert.Equal("usb", lida.Transportes);
        Assert.Equal(new byte[16], lida.Aaguid);
        Assert.True(lida.ElegivelCopia);
        Assert.False(lida.ComCopia);
        Assert.True(lida.UtilizadorVerificado);
        Assert.Equal([1], lida.ObjectoAtestacao);
        Assert.Equal([2], lida.ClientDataJson);
        Assert.Equal("Chave", lida.Nome);
        Assert.Equal(Momento, lida.CriadaEm);
        Assert.Equal(DateTimeKind.Utc, lida.CriadaEm.Kind);
        Assert.Null(lida.UltimaUtilizacaoEm);
        Assert.Equal(1, lida.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_CredencialRepetida_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        await GravarChaveAsync(bd, utilizador.Id, [1, 2, 3]);
        await using var contexto = bd.Abrir(null);
        contexto.Add(NovaChave(utilizador.Id, [1, 2, 3]));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Single(await LerAsync<ChaveAcesso>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_ParRepetidoComLinhaRemovida_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        await GravarLoginAsync(bd, utilizador.Id, "abc", removido: true);
        await using var contexto = bd.Abrir(null);
        contexto.Add(new LoginExterno(utilizador.Id, "Google", "abc", null, Momento));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Single(await LerAsync<LoginExterno>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_MesmaChaveOutroFornecedor_Grava(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        await GravarLoginAsync(bd, utilizador.Id, "abc", "Google");
        await GravarLoginAsync(bd, utilizador.Id, "abc", "Microsoft");

        Assert.Equal(2, (await LerAsync<LoginExterno>(bd)).Count);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_ChavesQueSoDiferemNoCaso_GravaDuasEProcuraDevolveUma(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        await GravarLoginAsync(bd, utilizador.Id, "abc");
        var maiusculas = await GravarLoginAsync(bd, utilizador.Id, "ABC");
        var ct = TestContext.Current.CancellationToken;

        await using var contexto = bd.Abrir(null);
        var encontrados = await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsNoTracking(), "Google", "ABC").ToListAsync(ct);

        Assert.Equal(2, (await LerAsync<LoginExterno>(bd)).Count);
        Assert.Equal(maiusculas.Id, Assert.Single(encontrados).Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_Chave255Caracteres_DevolveInteira(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var chave = new string('k', 255);
        var gravado = await GravarLoginAsync(bd, utilizador.Id, chave);
        var ct = TestContext.Current.CancellationToken;

        await using var contexto = bd.Abrir(null);
        var lido = await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsNoTracking(), "Google", chave).SingleAsync(ct);

        Assert.Equal(gravado.Id, lido.Id);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(chave), lido.ChaveFornecedor);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ProcurarPorCredencial_ValorComZeroADireita_NaoEncontra(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var ct = TestContext.Current.CancellationToken;
        await GravarChaveAsync(bd, utilizador.Id, [1, 2]);

        await using (var contexto = bd.Abrir(null))
        {
            var fonte = contexto.Set<ChaveAcesso>().AsNoTracking();
            Assert.Empty(await ChaveAcesso.ProcurarPorCredencial(fonte, [1, 2, 0]).ToListAsync(ct));
            Assert.Single(await ChaveAcesso.ProcurarPorCredencial(fonte, [1, 2]).ToListAsync(ct));
        }

        var outro = await GravarUtilizadorAsync(bd, "rui@exemplo.test");
        await GravarChaveAsync(bd, outro.Id, [5, 0]);
        await using var contexto2 = bd.Abrir(null);
        Assert.Empty(await ChaveAcesso.ProcurarPorCredencial(contexto2.Set<ChaveAcesso>().AsNoTracking(), [5]).ToListAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ProcurarPorChave_LoginRemovido_Encontra(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var gravado = await GravarLoginAsync(bd, utilizador.Id, "abc", removido: true);
        var ct = TestContext.Current.CancellationToken;

        await using var contexto = bd.Abrir(null);
        var lido = await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsNoTracking(), "Google", "abc").SingleAsync(ct);

        Assert.Equal(gravado.Id, lido.Id);
        Assert.NotNull(lido.RemovidoEm);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_UtilizadorComFormasEntradaApagado_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        await GravarChaveAsync(bd, utilizador.Id, [1, 2, 3]);
        await GravarLoginAsync(bd, utilizador.Id, "abc");
        var ct = TestContext.Current.CancellationToken;
        await using var contexto = bd.Abrir(null);
        contexto.Remove(await contexto.Set<Utilizador>().SingleAsync(ct));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(ct));

        Assert.Single(await LerAsync<Utilizador>(bd));
        Assert.Single(await LerAsync<ChaveAcesso>(bd));
        Assert.Single(await LerAsync<LoginExterno>(bd));
    }
}

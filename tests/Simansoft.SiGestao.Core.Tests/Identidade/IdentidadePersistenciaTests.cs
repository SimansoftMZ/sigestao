using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class IdentidadePersistenciaTests(ContentoresSgbd contentores)
{
    public enum Alteracao
    {
        Nome,
        MarcaRetirada,
        Eliminado,
        UpdateDesligado,
        MarcaDadaAOutro,
    }

    private const string MensagemAdministrador = "O perfil Administrador não se altera nem se apaga.";

    private static readonly CatalogoPermissoes Catalogo = new(PermissoesBase.Todas);

    private static async Task<Utilizador> GravarUtilizadorAsync(BaseTeste bd, string nome = "Ana", string email = "ana@exemplo.test", bool administradorInstalacao = false)
    {
        var utilizador = new Utilizador(nome, email, administradorInstalacao);
        await using var contexto = bd.Abrir(null);
        contexto.Add(utilizador);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return utilizador;
    }

    private static async Task<Perfil> GravarPerfilAsync(BaseTeste bd, Guid empresa, Perfil perfil)
    {
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(perfil);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return perfil;
    }

    private static Task<Perfil> GravarPerfilAsync(BaseTeste bd, Guid empresa, string nome = "IT", params string[] permissoes) =>
        GravarPerfilAsync(bd, empresa, new Perfil(nome, permissoes, Catalogo));

    private static async Task<Acesso> GravarAcessoAsync(BaseTeste bd, Guid empresa, Guid utilizadorId, Guid perfilId)
    {
        var acesso = new Acesso(utilizadorId, perfilId);
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(acesso);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return acesso;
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
    public async Task Ler_UtilizadorGravado_DevolveCamposEMesmoCarimbo(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var gravado = await GravarUtilizadorAsync(bd, "Ana", "Ana@Exemplo.Test", administradorInstalacao: true);

        var lido = Assert.Single(await LerAsync<Utilizador>(bd));

        Assert.Equal(gravado.Id, lido.Id);
        Assert.Equal("Ana", lido.Nome);
        Assert.Equal("Ana@Exemplo.Test", lido.Email);
        Assert.Equal("ANA@EXEMPLO.TEST", lido.EmailNormalizado);
        Assert.True(lido.Activo);
        Assert.True(lido.AdministradorInstalacao);
        Assert.Null(lido.HashPalavraPasse);
        Assert.Equal(0, lido.TentativasFalhadas);
        Assert.Null(lido.BloqueadoAte);
        Assert.False(lido.MudarPalavraPasse);
        Assert.Equal(1, lido.Versao);
        Assert.Equal(gravado.CarimboSeguranca, lido.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_EmailRepetidoNoutraCapitalizacao_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarUtilizadorAsync(bd, "Ana", "ana@exemplo.test");
        await using var contexto = bd.Abrir(null);
        contexto.Add(new Utilizador("Outra", "ANA@Exemplo.Test"));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Single(await LerAsync<Utilizador>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_NomeDoPerfilRepetidoNaEmpresa_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarPerfilAsync(bd, bd.A);
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new Perfil("IT", [], Catalogo));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Single(await LerAsync<Perfil>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_NomeDoPerfilNoutraEmpresa_Grava(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarPerfilAsync(bd, bd.A);
        await GravarPerfilAsync(bd, bd.B);

        var perfis = await LerAsync<Perfil>(bd);

        Assert.Equal(2, perfis.Count);
        Assert.Equal(new[] { bd.A, bd.B }.Order(), perfis.Select(p => p.EmpresaId).Order());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_PermissaoRepetidaNoPerfil_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var perfil = await GravarPerfilAsync(bd, bd.A, "IT", "Perfis.Gerir");
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new PerfilPermissao(perfil.Id, "Perfis.Gerir"));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Single(await LerAsync<PerfilPermissao>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_PerfilApagado_ApagaPermissoes(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarPerfilAsync(bd, bd.A, "IT", "Perfis.Gerir", "Acessos.Gerir");
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(2, (await LerAsync<PerfilPermissao>(bd)).Count);
        await using (var contexto = bd.Abrir(bd.A))
        {
            contexto.Remove(await contexto.Set<Perfil>().SingleAsync(ct));
            await contexto.SaveChangesAsync(ct);
        }

        Assert.Empty(await LerAsync<Perfil>(bd));
        Assert.Empty(await LerAsync<PerfilPermissao>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_SegundoAcessoNaEmpresa_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var p1 = await GravarPerfilAsync(bd, bd.A, "P1");
        var p2 = await GravarPerfilAsync(bd, bd.A, "P2");
        await GravarAcessoAsync(bd, bd.A, utilizador.Id, p1.Id);
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new Acesso(utilizador.Id, p2.Id));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Single(await LerAsync<Acesso>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_AcessoNoutraEmpresa_Grava(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var deA = await GravarPerfilAsync(bd, bd.A);
        var deB = await GravarPerfilAsync(bd, bd.B);
        await GravarAcessoAsync(bd, bd.A, utilizador.Id, deA.Id);
        await GravarAcessoAsync(bd, bd.B, utilizador.Id, deB.Id);

        var acessos = await LerAsync<Acesso>(bd);

        Assert.Equal(2, acessos.Count);
        Assert.Equal(new[] { bd.A, bd.B }.Order(), acessos.Select(a => a.EmpresaId).Order());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_AcessoComPerfilDeOutraEmpresa_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var deB = await GravarPerfilAsync(bd, bd.B);
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new Acesso(utilizador.Id, deB.Id));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Empty(await LerAsync<Acesso>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_PerfilEmUsoApagado_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A);
        await GravarAcessoAsync(bd, bd.A, utilizador.Id, perfil.Id);
        var ct = TestContext.Current.CancellationToken;
        await using var contexto = bd.Abrir(bd.A);
        contexto.Remove(await contexto.Set<Perfil>().SingleAsync(ct));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(ct));

        Assert.Single(await LerAsync<Perfil>(bd));
        Assert.Single(await LerAsync<Acesso>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_UtilizadorComAcessosApagado_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A);
        await GravarAcessoAsync(bd, bd.A, utilizador.Id, perfil.Id);
        var ct = TestContext.Current.CancellationToken;
        await using var contexto = bd.Abrir(null);
        contexto.Remove(await contexto.Set<Utilizador>().SingleAsync(ct));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(ct));

        Assert.Single(await LerAsync<Utilizador>(bd));
        Assert.Single(await LerAsync<Acesso>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_PerfisEAcessosNoutraEmpresa_NaoDevolve(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A, "IT", "Perfis.Gerir");
        await GravarAcessoAsync(bd, bd.A, utilizador.Id, perfil.Id);
        var ct = TestContext.Current.CancellationToken;

        foreach (var empresa in new Guid?[] { bd.B, null })
        {
            await using var contexto = bd.Abrir(empresa);
            Assert.Empty(await contexto.Set<Perfil>().AsNoTracking().ToListAsync(ct));
            Assert.Empty(await contexto.Set<PerfilPermissao>().AsNoTracking().ToListAsync(ct));
            Assert.Empty(await contexto.Set<Acesso>().AsNoTracking().ToListAsync(ct));
        }

        await using var emA = bd.Abrir(bd.A);
        Assert.Single(await emA.Set<Perfil>().AsNoTracking().ToListAsync(ct));
        Assert.Single(await emA.Set<PerfilPermissao>().AsNoTracking().ToListAsync(ct));
        Assert.Single(await emA.Set<Acesso>().AsNoTracking().ToListAsync(ct));
    }

    public static IEnumerable<TheoryDataRow<string, Alteracao>> TodasAsAlteracoes =>
        Sgbds.Com(Alteracao.Nome, Alteracao.MarcaRetirada, Alteracao.Eliminado, Alteracao.UpdateDesligado, Alteracao.MarcaDadaAOutro);

    [Theory]
    [MemberData(nameof(TodasAsAlteracoes))]
    public async Task SaveChanges_PerfilAdministradorAlteradoOuEliminado_LancaInvalidOperationExceptionEMantemLinha(string sgbd, Alteracao alteracao)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var administrador = await GravarPerfilAsync(bd, bd.A, Perfil.CriarAdministrador());
        await GravarPerfilAsync(bd, bd.A, "IT");
        var ct = TestContext.Current.CancellationToken;
        await using (var contexto = bd.Abrir(bd.A))
        {
            switch (alteracao)
            {
                case Alteracao.Nome:
                    var comNome = await contexto.Set<Perfil>().SingleAsync(p => p.Administrador, ct);
                    contexto.Entry(comNome).Property(p => p.Nome).CurrentValue = "Outro";
                    break;
                case Alteracao.MarcaRetirada:
                    var semMarca = await contexto.Set<Perfil>().SingleAsync(p => p.Administrador, ct);
                    contexto.Entry(semMarca).Property(p => p.Administrador).CurrentValue = false;
                    break;
                case Alteracao.Eliminado:
                    contexto.Remove(await contexto.Set<Perfil>().SingleAsync(p => p.Administrador, ct));
                    break;
                case Alteracao.UpdateDesligado:
                    contexto.Update(await contexto.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Administrador, ct));
                    break;
                default:
                    var it = await contexto.Set<Perfil>().SingleAsync(p => p.Nome == "IT", ct);
                    contexto.Entry(it).Property(p => p.Administrador).CurrentValue = true;
                    break;
            }

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(ct));

            Assert.Equal(MensagemAdministrador, ex.Message);
        }

        var perfis = await LerAsync<Perfil>(bd);
        Assert.Equal(2, perfis.Count);
        var admin = Assert.Single(perfis, p => p.Administrador);
        Assert.Equal(administrador.Id, admin.Id);
        Assert.Equal("Administrador", admin.Nome);
        Assert.Equal(1, admin.Versao);
        var normal = Assert.Single(perfis, p => !p.Administrador);
        Assert.Equal("IT", normal.Nome);
        Assert.Equal(1, normal.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_PerfilNovoComMarcaENomeDiferente_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var perfil = new Perfil("Outro", [], Catalogo);
        contexto.Add(perfil);
        contexto.Entry(perfil).Property(p => p.Administrador).CurrentValue = true;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal("O perfil Administrador só se cria com o nome «Administrador».", ex.Message);
        Assert.Empty(await LerAsync<Perfil>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_SegundoAdministradorNaEmpresa_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarPerfilAsync(bd, bd.A, Perfil.CriarAdministrador());
        await GravarPerfilAsync(bd, bd.B, Perfil.CriarAdministrador());
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(Perfil.CriarAdministrador());

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        var perfis = await LerAsync<Perfil>(bd);
        Assert.Equal(2, perfis.Count);
        Assert.All(perfis, p => Assert.True(p.Administrador));
        Assert.Equal(new[] { bd.A, bd.B }.Order(), perfis.Select(p => p.EmpresaId).Order());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_PerfilNormalAlterado_GravaComVersaoSeguinte(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarPerfilAsync(bd, bd.A);
        var ct = TestContext.Current.CancellationToken;
        await using (var contexto = bd.Abrir(bd.A))
        {
            var perfil = await contexto.Set<Perfil>().SingleAsync(ct);
            perfil.Nome = "Suporte";
            await contexto.SaveChangesAsync(ct);
        }

        var lido = Assert.Single(await LerAsync<Perfil>(bd));

        Assert.Equal("Suporte", lido.Nome);
        Assert.Equal(2, lido.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_Identidade_NomesTamanhosEChavesDaEspecificacao(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var utilizador = Verificar(contexto.Model.FindEntityType(typeof(Utilizador))!, "PK_Utilizador", [], [], ["IX_Utilizador_EmailNormalizado"], comFiltro: false);
        Assert.Empty(utilizador.GetDeclaredQueryFilters());
        Assert.Equal(200, utilizador.FindProperty("Nome")!.GetMaxLength());
        Assert.Equal(256, utilizador.FindProperty("Email")!.GetMaxLength());
        Assert.Equal(256, utilizador.FindProperty("EmailNormalizado")!.GetMaxLength());
        Assert.Equal(500, utilizador.FindProperty("HashPalavraPasse")!.GetMaxLength());
        Assert.True(utilizador.FindProperty("HashPalavraPasse")!.IsNullable);
        Assert.Equal(100, utilizador.FindProperty("CarimboSeguranca")!.GetMaxLength());
        Assert.False(utilizador.FindProperty("CarimboSeguranca")!.IsNullable);
        var email = Assert.Single(utilizador.GetIndexes());
        Assert.True(email.IsUnique);
        Assert.Equal(["EmailNormalizado"], email.Properties.Select(p => p.Name));

        var perfil = Verificar(contexto.Model.FindEntityType(typeof(Perfil))!, "PK_Perfil", ["AK_Perfil_Empresa"], ["FK_Perfil_Empresa"], ["IX_Perfil_EmpresaId_Nome"], comFiltro: true);
        Assert.Equal(100, perfil.FindProperty("Nome")!.GetMaxLength());
        var nomePerfil = Assert.Single(perfil.GetIndexes());
        Assert.True(nomePerfil.IsUnique);
        Assert.Equal(["EmpresaId", "Nome"], nomePerfil.Properties.Select(p => p.Name));

        var permissao = Verificar(
            contexto.Model.FindEntityType(typeof(PerfilPermissao))!,
            "PK_PerfilPermissao",
            ["AK_PerfilPermissao_Empresa"],
            ["FK_PerfilPermissao_Empresa", "FK_PerfilPermissao_Perfil"],
            ["IX_PerfilPermissao_PerfilPerm"],
            comFiltro: true);
        Assert.Equal(100, permissao.FindProperty("Permissao")!.GetMaxLength());
        Assert.False(permissao.FindProperty("Permissao")!.IsNullable);
        var unica = Assert.Single(permissao.GetIndexes());
        Assert.True(unica.IsUnique);
        Assert.Equal(["EmpresaId", "PerfilId", "Permissao"], unica.Properties.Select(p => p.Name));
        var chavePerfil = Assert.Single(permissao.GetForeignKeys(), f => f.GetConstraintName() == "FK_PerfilPermissao_Perfil");
        Assert.Equal(["EmpresaId", "PerfilId"], chavePerfil.Properties.Select(p => p.Name));
        Assert.Equal("AK_Perfil_Empresa", chavePerfil.PrincipalKey.GetName());
        Assert.Equal(DeleteBehavior.Cascade, chavePerfil.DeleteBehavior);
        Assert.Equal("Permissoes", chavePerfil.PrincipalToDependent!.Name);
        Assert.DoesNotContain(permissao.GetIndexes(), i => i.GetDatabaseName() == "IX_PerfilPermissao_Perfil");

        var acesso = Verificar(
            contexto.Model.FindEntityType(typeof(Acesso))!,
            "PK_Acesso",
            ["AK_Acesso_Empresa"],
            ["FK_Acesso_Empresa", "FK_Acesso_Perfil", "FK_Acesso_Utilizador"],
            ["IX_Acesso_Perfil", "IX_Acesso_UtilizadorId", "IX_Acesso_Empresa_Utilizador"],
            comFiltro: true);
        var chaveUtilizador = Assert.Single(acesso.GetForeignKeys(), f => f.GetConstraintName() == "FK_Acesso_Utilizador");
        Assert.Equal(["UtilizadorId"], chaveUtilizador.Properties.Select(p => p.Name));
        Assert.Equal(typeof(Utilizador), chaveUtilizador.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, chaveUtilizador.DeleteBehavior);
        var chaveAcessoPerfil = Assert.Single(acesso.GetForeignKeys(), f => f.GetConstraintName() == "FK_Acesso_Perfil");
        Assert.Equal(["EmpresaId", "PerfilId"], chaveAcessoPerfil.Properties.Select(p => p.Name));
        Assert.Equal("AK_Perfil_Empresa", chaveAcessoPerfil.PrincipalKey.GetName());
        Assert.Equal(DeleteBehavior.Restrict, chaveAcessoPerfil.DeleteBehavior);
        var unico = Assert.Single(acesso.GetIndexes(), i => i.GetDatabaseName() == "IX_Acesso_Empresa_Utilizador");
        Assert.True(unico.IsUnique);
        Assert.Equal(["EmpresaId", "UtilizadorId"], unico.Properties.Select(p => p.Name));
    }

    /// <summary>Confere os nomes de chaves, referências e índices, o tamanho máximo de 30 e o filtro; devolve a entidade.</summary>
    private static IEntityType Verificar(IEntityType entidade, string chavePrincipal, string[] chavesAlternativas, string[] referencias, string[] indices, bool comFiltro)
    {
        Assert.Equal(chavePrincipal, entidade.FindPrimaryKey()!.GetName());
        Assert.Equal(chavesAlternativas.Order(), entidade.GetKeys().Where(k => !k.IsPrimaryKey()).Select(k => k.GetName()).Order());
        Assert.Equal(referencias.Order(), entidade.GetForeignKeys().Select(f => f.GetConstraintName()).Order());
        Assert.Equal(indices.Order(), entidade.GetIndexes().Select(i => i.GetDatabaseName()).Order());
        var nomes = chavesAlternativas.Concat(referencias).Concat(indices).Append(chavePrincipal);
        Assert.All(nomes, n => Assert.True(n.Length <= 30, $"«{n}» tem mais de 30 caracteres."));
        Assert.Equal(comFiltro, entidade.FindDeclaredQueryFilter("Empresa") is not null);
        foreach (var chave in entidade.GetForeignKeys().Where(f => f.GetConstraintName() != "FK_PerfilPermissao_Perfil"))
        {
            Assert.Equal(DeleteBehavior.Restrict, chave.DeleteBehavior);
        }

        return entidade;
    }
}

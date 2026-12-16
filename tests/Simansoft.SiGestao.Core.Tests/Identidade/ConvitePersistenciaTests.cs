using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class ConvitePersistenciaTests(ContentoresSgbd contentores)
{
    private static readonly CatalogoPermissoes Catalogo = new(PermissoesBase.Todas);

    private static readonly RelogioFixo Relogio = new(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));

    private static async Task<Utilizador> GravarUtilizadorAsync(BaseTeste bd, string nome = "Ana", string email = "ana@exemplo.test")
    {
        var utilizador = new Utilizador(nome, email);
        await using var contexto = bd.Abrir(null);
        contexto.Add(utilizador);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return utilizador;
    }

    private static async Task<Perfil> GravarPerfilAsync(BaseTeste bd, Guid empresa, string nome = "IT")
    {
        var perfil = new Perfil(nome, [], Catalogo);
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(perfil);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return perfil;
    }

    private static async Task<Convite> GravarConviteAsync(BaseTeste bd, Guid empresa, Guid perfilId, Guid autorId, string email = "novo@exemplo.test", EstadoConvite estado = EstadoConvite.Pendente)
    {
        var convite = new Convite(email, perfilId, autorId, Relogio) { Estado = estado };
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(convite);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return convite;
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
    public async Task Ler_ConviteGravado_DevolveCampos(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var autor = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A);
        var gravado = await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id, "Novo@Exemplo.Test");

        var lido = Assert.Single(await LerAsync<Convite>(bd));

        Assert.Equal(gravado.Id, lido.Id);
        Assert.Equal("Novo@Exemplo.Test", lido.Email);
        Assert.Equal("NOVO@EXEMPLO.TEST", lido.EmailNormalizado);
        Assert.Equal(perfil.Id, lido.PerfilId);
        Assert.Equal(autor.Id, lido.ConvidadoPorId);
        Assert.Equal(EstadoConvite.Pendente, lido.Estado);
        Assert.Equal(gravado.ExpiraEm, lido.ExpiraEm);
        Assert.Equal(DateTimeKind.Utc, lido.ExpiraEm.Kind);
        Assert.Equal(bd.A, lido.EmpresaId);
        Assert.Equal(1, lido.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_Convite_NomesTamanhosEChavesDaEspecificacao(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var convite = contexto.Model.FindEntityType(typeof(Convite))!;

        Assert.Equal("PK_Convite", convite.FindPrimaryKey()!.GetName());
        Assert.Equal(["AK_Convite_Empresa"], convite.GetKeys().Where(k => !k.IsPrimaryKey()).Select(k => k.GetName()));
        Assert.Equal(
            new[] { "FK_Convite_ConvidadoPor", "FK_Convite_Empresa", "FK_Convite_Perfil" },
            convite.GetForeignKeys().Select(f => f.GetConstraintName()).Order());
        Assert.Equal(
            new[] { "IX_Convite_ConvidadoPorId", "IX_Convite_Empresa_Email", "IX_Convite_Perfil" },
            convite.GetIndexes().Select(i => i.GetDatabaseName()).Order());
        var nomes = convite.GetKeys().Select(k => k.GetName())
            .Concat(convite.GetForeignKeys().Select(f => f.GetConstraintName()))
            .Concat(convite.GetIndexes().Select(i => i.GetDatabaseName()));
        Assert.All(nomes, n => Assert.True(n!.Length <= 30, $"«{n}» tem mais de 30 caracteres."));
        Assert.NotNull(convite.FindDeclaredQueryFilter("Empresa"));
        Assert.Equal(256, convite.FindProperty("Email")!.GetMaxLength());
        Assert.False(convite.FindProperty("Email")!.IsNullable);
        Assert.Equal(256, convite.FindProperty("EmailNormalizado")!.GetMaxLength());
        Assert.False(convite.FindProperty("EmailNormalizado")!.IsNullable);
        Assert.True(convite.FindProperty("PerfilId")!.IsNullable);
        Assert.Equal(typeof(int), convite.FindProperty("Estado")!.GetTypeMapping().Converter!.ProviderClrType);

        var email = Assert.Single(convite.GetIndexes(), i => i.GetDatabaseName() == "IX_Convite_Empresa_Email");
        Assert.False(email.IsUnique);
        Assert.Equal(["EmpresaId", "EmailNormalizado"], email.Properties.Select(p => p.Name));
        var perfil = Assert.Single(convite.GetForeignKeys(), f => f.GetConstraintName() == "FK_Convite_Perfil");
        Assert.Equal(["EmpresaId", "PerfilId"], perfil.Properties.Select(p => p.Name));
        Assert.Equal("AK_Perfil_Empresa", perfil.PrincipalKey.GetName());
        Assert.Equal(DeleteBehavior.ClientSetNull, perfil.DeleteBehavior);
        var autor = Assert.Single(convite.GetForeignKeys(), f => f.GetConstraintName() == "FK_Convite_ConvidadoPor");
        Assert.Equal(["ConvidadoPorId"], autor.Properties.Select(p => p.Name));
        Assert.Equal(typeof(Utilizador), autor.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, autor.DeleteBehavior);
        var empresa = Assert.Single(convite.GetForeignKeys(), f => f.GetConstraintName() == "FK_Convite_Empresa");
        Assert.Equal(DeleteBehavior.Restrict, empresa.DeleteBehavior);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_DoisConvitesDoMesmoEmailNaEmpresa_Grava(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var autor = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A);
        await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id, "novo@exemplo.test", EstadoConvite.Cancelado);
        await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id, "novo@exemplo.test");

        Assert.Equal(2, (await LerAsync<Convite>(bd)).Count);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_PerfilApagadoComConvitesCarregados_PoeReferenciaANulo(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var autor = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A);
        await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id, "a@exemplo.test", EstadoConvite.Aceite);
        await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id, "b@exemplo.test", EstadoConvite.Cancelado);
        var ct = TestContext.Current.CancellationToken;
        await using (var contexto = bd.Abrir(bd.A))
        {
            var convites = await contexto.Set<Convite>().Where(c => c.PerfilId == perfil.Id).ToListAsync(ct);
            Assert.Equal(2, convites.Count);
            contexto.Remove(await contexto.Set<Perfil>().SingleAsync(ct));
            await contexto.SaveChangesAsync(ct);
        }

        Assert.Empty(await LerAsync<Perfil>(bd));
        var lidos = await LerAsync<Convite>(bd);
        Assert.Equal(2, lidos.Count);
        Assert.All(lidos, c =>
        {
            Assert.Null(c.PerfilId);
            Assert.Equal(bd.A, c.EmpresaId);
            Assert.Equal(2, c.Versao);
        });
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_PerfilApagadoComConvitesPorCarregar_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var autor = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A);
        await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id, "a@exemplo.test", EstadoConvite.Aceite);
        await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id, "b@exemplo.test", EstadoConvite.Cancelado);
        var ct = TestContext.Current.CancellationToken;
        await using var contexto = bd.Abrir(bd.A);
        contexto.Remove(await contexto.Set<Perfil>().SingleAsync(ct));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(ct));

        Assert.Single(await LerAsync<Perfil>(bd));
        var lidos = await LerAsync<Convite>(bd);
        Assert.Equal(2, lidos.Count);
        Assert.All(lidos, c => Assert.Equal(perfil.Id, c.PerfilId));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_ConviteComPerfilDeOutraEmpresa_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var autor = await GravarUtilizadorAsync(bd);
        var deB = await GravarPerfilAsync(bd, bd.B);
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new Convite("novo@exemplo.test", deB.Id, autor.Id, Relogio));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Empty(await LerAsync<Convite>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_UtilizadorQueConvidouApagado_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var autor = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A);
        await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id);
        var ct = TestContext.Current.CancellationToken;
        await using var contexto = bd.Abrir(null);
        contexto.Remove(await contexto.Set<Utilizador>().SingleAsync(ct));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(ct));

        Assert.Single(await LerAsync<Utilizador>(bd));
        Assert.Single(await LerAsync<Convite>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_ConvitesNoutraEmpresa_NaoDevolve(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var autor = await GravarUtilizadorAsync(bd);
        var perfil = await GravarPerfilAsync(bd, bd.A);
        await GravarConviteAsync(bd, bd.A, perfil.Id, autor.Id);
        var ct = TestContext.Current.CancellationToken;

        foreach (var empresa in new Guid?[] { bd.B, null })
        {
            await using var contexto = bd.Abrir(empresa);
            Assert.Empty(await contexto.Set<Convite>().AsNoTracking().ToListAsync(ct));
        }

        await using var emA = bd.Abrir(bd.A);
        Assert.Single(await emA.Set<Convite>().AsNoTracking().ToListAsync(ct));
    }
}

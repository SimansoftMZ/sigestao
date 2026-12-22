using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Dados;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

/// <summary>O que o EF Core segue quando <see cref="Perfil.DefinirPermissoes"/> muda as linhas de um perfil já seguido. Corre sem SGBD: o DetectChanges não liga à base.</summary>
public class PerfilRastreioTests
{
    private static readonly CatalogoPermissoes Catalogo = new(PermissoesBase.Todas);

    [Fact]
    public void DefinirPermissoes_PerfilSeguido_LinhasNovasAddedERetiradasDeleted()
    {
        var opcoes = new DbContextOptionsBuilder<ContextoTeste>()
            .UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x")
            .Options;
        using var contexto = new ContextoTeste(opcoes, new EmpresaActual(), new ContextoAuditoria(TimeProvider.System));
        var perfil = new Perfil("Contas", ["Perfis.Gerir", "Acessos.Gerir"], Catalogo);
        contexto.Attach(perfil);
        var mantida = perfil.Permissoes.Single(p => p.Permissao == "Perfis.Gerir");
        var retirada = perfil.Permissoes.Single(p => p.Permissao == "Acessos.Gerir");

        perfil.DefinirPermissoes(["Perfis.Gerir", "Empresa.Alterar"], Catalogo);
        contexto.ChangeTracker.DetectChanges();

        var nova = perfil.Permissoes.Single(p => p.Permissao == "Empresa.Alterar");
        Assert.Equal(EntityState.Unchanged, contexto.Entry(mantida).State);
        Assert.Equal(EntityState.Added, contexto.Entry(nova).State);
        Assert.Equal(EntityState.Deleted, contexto.Entry(retirada).State);
    }
}

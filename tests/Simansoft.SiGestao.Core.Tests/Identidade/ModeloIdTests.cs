using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Tests.Dados;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

/// <summary>Protege o <c>ValueGeneratedNever()</c> do <c>Id</c>: sem ele, o EF trata uma entidade com Id já definido como Modified e não como Added. Corre sem SGBD.</summary>
public class ModeloIdTests
{
    [Fact]
    public void Model_TodasAsEntidades_IdNuncaGeradoPelaBase()
    {
        var opcoes = new DbContextOptionsBuilder<ContextoTeste>()
            .UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x")
            .Options;
        using var contexto = new ContextoTeste(opcoes, new EmpresaActual(), new ContextoAuditoria(TimeProvider.System));

        var entidades = contexto.Model.GetEntityTypes().Where(t => typeof(Entidade).IsAssignableFrom(t.ClrType)).ToList();

        Assert.NotEmpty(entidades);
        Assert.All(entidades, t => Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, t.FindProperty(nameof(Entidade.Id))!.ValueGenerated));
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

using Simansoft.SiGestao.Testing.Dados;

namespace Simansoft.SiGestao.Comunidade.Tests;

public class ModeloTests
{
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public void HasPendingModelChanges_ModeloDaComunidade_Falso(string sgbd)
    {
        using var contexto = new ComunidadeDesignTimeFactory().CreateDbContext([sgbd]);

        Assert.False(contexto.Database.HasPendingModelChanges());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public void Verificar_ModeloDaComunidade_SemViolacoes(string sgbd)
    {
        using var contexto = new ComunidadeDesignTimeFactory().CreateDbContext([sgbd]);

        var violacoes = VerificadorModelo.Verificar(contexto.GetService<IDesignTimeModel>().Model);

        Assert.Empty(violacoes);
    }
}

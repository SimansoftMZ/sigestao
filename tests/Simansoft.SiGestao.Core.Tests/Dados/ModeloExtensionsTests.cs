using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class ModeloExtensionsTests
{
    [Fact]
    public void TextoLivre_PropriedadeQueNaoETexto_LancaInvalidOperationException()
    {
        var propriedade = new ModelBuilder().Entity<Entidade>().Property(x => x.Numero);

        Assert.Throws<InvalidOperationException>(() => propriedade.TextoLivre());
    }

    [Fact]
    public void TextoLivre_PropriedadeDeTipoComplexoQueNaoETexto_LancaInvalidOperationException()
    {
        var propriedade = new ModelBuilder().Entity<Entidade>().ComplexProperty(x => x.Complexo).Property(c => c.Valor);

        Assert.Throws<InvalidOperationException>(() => propriedade.TextoLivre());
    }

    [Fact]
    public void TextoLivre_Texto_PoeAnotacao()
    {
        var propriedade = new ModelBuilder().Entity<Entidade>().Property(x => x.Texto).TextoLivre();

        Assert.Equal(true, propriedade.Metadata.FindAnnotation(ModeloExtensions.AnotacaoTextoLivre)?.Value);
    }

    [Theory]
    [InlineData(DeleteBehavior.SetNull)]
    [InlineData(DeleteBehavior.ClientCascade)]
    [InlineData(DeleteBehavior.NoAction)]
    [InlineData(DeleteBehavior.ClientNoAction)]
    public void ReferenciaDeEmpresa_EliminacaoNaoPermitida_LancaArgumentException(DeleteBehavior eliminacao)
    {
        var filho = new ModelBuilder().Entity<Filho>();

        Assert.Throws<ArgumentException>(() => filho.ReferenciaDeEmpresa(f => f.PaiId, eliminacao, f => f.Pai));
    }

    [Fact]
    public void ReferenciaDeEmpresa_ExpressaoQueNaoEPropriedadeDaEntidade_LancaArgumentException()
    {
        var filho = new ModelBuilder().Entity<Filho>();

        Assert.Throws<ArgumentException>(() => filho.ReferenciaDeEmpresa<Filho, Pai>(f => f.Pai!.Id, DeleteBehavior.Cascade));
    }

    private sealed class Pai : EntidadeDeEmpresa;

    private sealed class Filho : EntidadeDeEmpresa
    {
        public Guid PaiId { get; set; }

        public Pai? Pai { get; set; }
    }

    private sealed class Entidade
    {
        public int Id { get; set; }

        public int Numero { get; set; }

        public string Texto { get; set; } = "";

        public Parte Complexo { get; set; } = new();
    }

    private sealed class Parte
    {
        public decimal Valor { get; set; }
    }
}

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

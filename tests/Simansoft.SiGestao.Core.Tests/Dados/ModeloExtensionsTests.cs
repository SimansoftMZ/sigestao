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

    [Fact]
    public void ForaDaAuditoria_EntidadeEPropriedades_PoeAnotacao()
    {
        var entidade = new ModelBuilder().Entity<Entidade>();
        entidade.ForaDaAuditoria();
        var propriedade = entidade.Property(x => x.Texto).ForaDaAuditoria();
        var complexa = entidade.ComplexProperty(x => x.Complexo).Property(c => c.Valor).ForaDaAuditoria();

        Assert.Equal(true, entidade.Metadata.FindAnnotation("SiGestao:ForaDaAuditoria")?.Value);
        Assert.Equal(true, propriedade.Metadata.FindAnnotation("SiGestao:ForaDaAuditoria")?.Value);
        Assert.Equal(true, complexa.Metadata.FindAnnotation("SiGestao:ForaDaAuditoria")?.Value);
    }

    [Fact]
    public void OcultoNaAuditoria_Propriedades_PoeAnotacao()
    {
        var entidade = new ModelBuilder().Entity<Entidade>();
        var propriedade = entidade.Property(x => x.Texto).OcultoNaAuditoria();
        var complexa = entidade.ComplexProperty(x => x.Complexo).Property(c => c.Valor).OcultoNaAuditoria();

        Assert.Equal(true, propriedade.Metadata.FindAnnotation("SiGestao:OcultoNaAuditoria")?.Value);
        Assert.Equal(true, complexa.Metadata.FindAnnotation("SiGestao:OcultoNaAuditoria")?.Value);
    }

    [Fact]
    public void AfectaUtilizador_GuidEGuidNulo_PoeAnotacao()
    {
        var entidade = new ModelBuilder().Entity<Entidade>();
        var obrigatoria = entidade.Property(x => x.UtilizadorId).AfectaUtilizador();
        var opcional = entidade.Property(x => x.UtilizadorOpcionalId).AfectaUtilizador();

        Assert.Equal(true, obrigatoria.Metadata.FindAnnotation("SiGestao:AfectaUtilizador")?.Value);
        Assert.Equal(true, opcional.Metadata.FindAnnotation("SiGestao:AfectaUtilizador")?.Value);
    }

    [Fact]
    public void AfectaUtilizador_PropriedadeQueNaoEGuid_LancaInvalidOperationException()
    {
        var propriedade = new ModelBuilder().Entity<Entidade>().Property(x => x.Numero);

        Assert.Throws<InvalidOperationException>(() => propriedade.AfectaUtilizador());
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

        public Guid UtilizadorId { get; set; }

        public Guid? UtilizadorOpcionalId { get; set; }

        public string Texto { get; set; } = "";

        public Parte Complexo { get; set; } = new();
    }

    private sealed class Parte
    {
        public decimal Valor { get; set; }
    }
}

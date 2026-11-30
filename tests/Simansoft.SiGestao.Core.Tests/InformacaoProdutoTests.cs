namespace Simansoft.SiGestao.Core.Tests;

public class InformacaoProdutoTests
{
    [Fact]
    public void Nome_Sempre_ESiGestao()
    {
        Assert.Equal("siGestão", InformacaoProduto.Nome);
    }

    [Fact]
    public void Licenca_Sempre_EAgpl3SoVersao3()
    {
        Assert.Equal("AGPL-3.0-only", InformacaoProduto.Licenca);
    }
}

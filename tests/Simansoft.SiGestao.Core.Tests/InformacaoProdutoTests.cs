namespace Simansoft.SiGestao.Core.Tests;

public class InformacaoProdutoTests
{
    [Fact]
    public void Nome_Sempre_ESiGestao()
    {
        Assert.Equal("siGestão", InformacaoProduto.Nome);
    }
}

using Simansoft.SiGestao.Api.Email;

namespace Simansoft.SiGestao.Api.Tests.Email;

public class CodificacaoHtmlTests
{
    [Fact]
    public void Codificar_CaracteresEspeciais_DevolveEntidades()
    {
        var resultado = CodificacaoHtml.Codificar("<a href=\"x\">'&");

        Assert.Equal("&lt;a href=&quot;x&quot;&gt;&#39;&amp;", resultado);
    }
}

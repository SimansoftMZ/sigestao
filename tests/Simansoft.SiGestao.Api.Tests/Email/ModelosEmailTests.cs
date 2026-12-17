using Microsoft.Extensions.Configuration;

using Simansoft.SiGestao.Api.Email;

namespace Simansoft.SiGestao.Api.Tests.Email;

public class ModelosEmailTests
{
    [Fact]
    public void ConfirmacaoEmail_NomeComHtml_Codifica()
    {
        const string link = "https://app.exemplo.test/email/confirmar?utilizador=1&token=abc";

        var mensagem = ModelosEmail.ConfirmacaoEmail("ana@exemplo.test", "<b>Ana</b>", link);

        Assert.Equal("confirmacao-email", mensagem.Tipo);
        Assert.Equal("ana@exemplo.test", mensagem.Destinatario);
        Assert.Equal("Confirme o seu email", mensagem.Assunto);
        Assert.Contains("&lt;b&gt;", mensagem.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>Ana", mensagem.Html, StringComparison.Ordinal);
        Assert.Contains("utilizador=1&amp;token=abc", mensagem.Html, StringComparison.Ordinal);
        Assert.Contains(link, mensagem.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void PalavraPasseRedefinida_AutorComHtml_Codifica()
    {
        var mensagem = ModelosEmail.PalavraPasseRedefinida("ana@exemplo.test", "Ana", "<b>X</b>");

        Assert.Equal("palavra-passe-redefinida", mensagem.Tipo);
        Assert.Equal("ana@exemplo.test", mensagem.Destinatario);
        Assert.Contains("&lt;b&gt;", mensagem.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>X", mensagem.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("http", mensagem.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Link_UrlComBarraFinal_JuntaSemBarraDupla()
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:UrlCliente"] = "https://a.test/" }).Build();

        var link = ModelosEmail.Link(OpcoesEmail.Ler(configuracao), "/email/confirmar", ("utilizador", "123"), ("token", "a+b/c="));

        Assert.Equal("https://a.test/email/confirmar?utilizador=123&token=a%2Bb%2Fc%3D", link);
    }
}

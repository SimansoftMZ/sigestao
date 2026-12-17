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

    [Fact]
    public void ConviteEAcessoRecebido_ValoresComHtml_Codificam()
    {
        const string link = "https://app.exemplo.test/convites/aceitar?token=a&b";

        var convite = ModelosEmail.Convite("ana@exemplo.test", "<b>E</b>", "<b>P</b>", "<b>A</b>", link);
        var acesso = ModelosEmail.AcessoRecebido("ana@exemplo.test", "<b>N</b>", "<b>E</b>", "<b>P</b>");

        Assert.Equal("convite", convite.Tipo);
        Assert.Equal("ana@exemplo.test", convite.Destinatario);
        Assert.Contains("&lt;b&gt;E", convite.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;b&gt;P", convite.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;b&gt;A", convite.Html, StringComparison.Ordinal);
        Assert.Contains("token=a&amp;b", convite.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", convite.Html, StringComparison.Ordinal);
        Assert.Contains(link, convite.Texto, StringComparison.Ordinal);
        Assert.Contains("7 dias", convite.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("&lt;", convite.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("<p>", convite.Texto, StringComparison.Ordinal);
        Assert.Equal("acesso-recebido", acesso.Tipo);
        Assert.Equal("ana@exemplo.test", acesso.Destinatario);
        Assert.Contains("&lt;b&gt;N", acesso.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;b&gt;E", acesso.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;b&gt;P", acesso.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", acesso.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("&lt;", acesso.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("http", acesso.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Registo_TemLinkE24Horas()
    {
        const string link = "https://app.exemplo.test/registo/concluir?token=a&b";

        var mensagem = ModelosEmail.Registo("ana@exemplo.test", link);

        Assert.Equal("registo", mensagem.Tipo);
        Assert.Equal("ana@exemplo.test", mensagem.Destinatario);
        Assert.Contains(link, mensagem.Texto, StringComparison.Ordinal);
        Assert.Contains("24 horas", mensagem.Texto, StringComparison.Ordinal);
        Assert.Contains("token=a&amp;b", mensagem.Html, StringComparison.Ordinal);
        Assert.Contains("24 horas", mensagem.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void ContaExistente_NomeComHtml_Codificado()
    {
        var mensagem = ModelosEmail.ContaExistente("ana@exemplo.test", "<b>Ana</b>");

        Assert.Equal("conta-existente", mensagem.Tipo);
        Assert.Equal("ana@exemplo.test", mensagem.Destinatario);
        Assert.Contains("&lt;b&gt;", mensagem.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>Ana", mensagem.Html, StringComparison.Ordinal);
        Assert.Contains("Já tem conta. Se esqueceu a palavra-passe, recupere-a.", mensagem.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("http", mensagem.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("token", mensagem.Texto, StringComparison.OrdinalIgnoreCase);
    }
}

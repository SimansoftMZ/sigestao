using System.Globalization;

namespace Simansoft.SiGestao.Api.Email;

internal static class ModelosEmail
{
    public static MensagemEmail ConfirmacaoEmail(string destinatario, string nome, string link) =>
        new(
            "confirmacao-email",
            destinatario,
            "Confirme o seu email",
            $"Olá {nome},\n\nConfirme o seu email com este link:\n{link}\n\nSe não pediu esta confirmação, ignore esta mensagem.",
            $"<p>Olá {CodificacaoHtml.Codificar(nome)},</p><p>Confirme o seu email com <a href=\"{CodificacaoHtml.Codificar(link)}\">este link</a>.</p><p>Se não pediu esta confirmação, ignore esta mensagem.</p>");

    public static string Link(OpcoesEmail opcoes, string caminho, params (string Nome, string Valor)[] parametros) =>
        string.Create(CultureInfo.InvariantCulture, $"{opcoes.UrlCliente!.TrimEnd('/')}{caminho}?{string.Join('&', parametros.Select(p => $"{p.Nome}={Uri.EscapeDataString(p.Valor)}"))}");
}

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

    public static MensagemEmail Recuperacao(string destinatario, string nome, string link) =>
        new(
            "recuperacao",
            destinatario,
            "Recupere a sua palavra-passe",
            $"Olá {nome},\n\nDefina uma palavra-passe nova com este link, válido durante 1 hora:\n{link}\n\nSe não pediu esta recuperação, ignore esta mensagem.",
            $"<p>Olá {CodificacaoHtml.Codificar(nome)},</p><p>Defina uma palavra-passe nova com <a href=\"{CodificacaoHtml.Codificar(link)}\">este link</a>, válido durante 1 hora.</p><p>Se não pediu esta recuperação, ignore esta mensagem.</p>");

    public static MensagemEmail PalavraPasseMudada(string destinatario, string nome) =>
        Aviso("palavra-passe-mudada", destinatario, "A sua palavra-passe foi mudada", nome, "A sua palavra-passe foi mudada.");

    public static MensagemEmail PalavraPasseRedefinida(string destinatario, string nome, string autor) =>
        Aviso("palavra-passe-redefinida", destinatario, "A sua palavra-passe foi redefinida", nome, $"A sua palavra-passe foi redefinida por {autor}.");

    private static MensagemEmail Aviso(string tipo, string destinatario, string assunto, string nome, string facto)
    {
        const string Conselho = "Se não foi você, recupere a palavra-passe e fale com o administrador.";
        return new(
            tipo,
            destinatario,
            assunto,
            $"Olá {nome},\n\n{facto}\n\n{Conselho}",
            $"<p>Olá {CodificacaoHtml.Codificar(nome)},</p><p>{CodificacaoHtml.Codificar(facto)}</p><p>{Conselho}</p>");
    }

    public static string Link(OpcoesEmail opcoes, string caminho, params (string Nome, string Valor)[] parametros) =>
        string.Create(CultureInfo.InvariantCulture, $"{opcoes.UrlCliente!.TrimEnd('/')}{caminho}?{string.Join('&', parametros.Select(p => $"{p.Nome}={Uri.EscapeDataString(p.Valor)}"))}");
}

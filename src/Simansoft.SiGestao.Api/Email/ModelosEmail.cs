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

    public static MensagemEmail PalavraPasseDefinida(string destinatario, string nome) =>
        Aviso("palavra-passe-definida", destinatario, "Foi definida uma palavra-passe na sua conta", nome, "Foi definida uma palavra-passe na sua conta.");

    public static MensagemEmail PalavraPasseRetirada(string destinatario, string nome) =>
        Aviso("palavra-passe-retirada", destinatario, "A palavra-passe da sua conta foi retirada", nome, "A palavra-passe da sua conta foi retirada.");

    public static MensagemEmail ChaveAcessoRegistada(string destinatario, string nome) =>
        Aviso("chave-acesso-registada", destinatario, "Foi registada uma chave de acesso na sua conta", nome, "Foi registada uma chave de acesso na sua conta.");

    public static MensagemEmail ChaveAcessoRemovida(string destinatario, string nome) =>
        Aviso("chave-acesso-removida", destinatario, "Foi removida uma chave de acesso da sua conta", nome, "Foi removida uma chave de acesso da sua conta.");

    public static MensagemEmail FormaEntradaAssociada(string destinatario, string nome, string fornecedor) =>
        Aviso("forma-entrada-associada", destinatario, "Foi associada uma conta externa à sua conta", nome, $"Foi associada uma conta {fornecedor} à sua conta.");

    public static MensagemEmail FormaEntradaRemovida(string destinatario, string nome, string fornecedor) =>
        Aviso("forma-entrada-removida", destinatario, "Foi removida uma conta externa da sua conta", nome, $"Foi removida a conta {fornecedor} das formas de entrar da sua conta.");

    public static MensagemEmail PalavraPasseRedefinida(string destinatario, string nome, string autor) =>
        Aviso("palavra-passe-redefinida", destinatario, "A sua palavra-passe foi redefinida", nome, $"A sua palavra-passe foi redefinida por {autor}.");

    public static MensagemEmail Convite(string destinatario, string empresa, string perfil, string autor, string link) =>
        new(
            "convite",
            destinatario,
            $"Convite para {empresa}",
            $"Olá,\n\n{autor} convidou-o para a empresa {empresa}, com o perfil {perfil}.\n\nAceite o convite com este link, válido durante 7 dias:\n{link}\n\nSe não esperava este convite, ignore-o.",
            $"<p>Olá,</p><p>{CodificacaoHtml.Codificar(autor)} convidou-o para a empresa {CodificacaoHtml.Codificar(empresa)}, com o perfil {CodificacaoHtml.Codificar(perfil)}.</p><p>Aceite o convite com <a href=\"{CodificacaoHtml.Codificar(link)}\">este link</a>, válido durante 7 dias.</p><p>Se não esperava este convite, ignore-o.</p>");

    public static MensagemEmail AcessoRecebido(string destinatario, string nome, string empresa, string perfil) =>
        new(
            "acesso-recebido",
            destinatario,
            $"Tem acesso a {empresa}",
            $"Olá {nome},\n\nPassou a ter acesso à empresa {empresa}, com o perfil {perfil}.\n\nSe não esperava este acesso, fale com o administrador.",
            $"<p>Olá {CodificacaoHtml.Codificar(nome)},</p><p>Passou a ter acesso à empresa {CodificacaoHtml.Codificar(empresa)}, com o perfil {CodificacaoHtml.Codificar(perfil)}.</p><p>Se não esperava este acesso, fale com o administrador.</p>");

    public static MensagemEmail Registo(string destinatario, string link) =>
        new(
            "registo",
            destinatario,
            "Conclua o seu registo",
            $"Olá,\n\nConclua o seu registo com este link, válido durante 24 horas:\n{link}\n\nSe não pediu este registo, ignore esta mensagem.",
            $"<p>Olá,</p><p>Conclua o seu registo com <a href=\"{CodificacaoHtml.Codificar(link)}\">este link</a>, válido durante 24 horas.</p><p>Se não pediu este registo, ignore esta mensagem.</p>");

    public static MensagemEmail ContaExistente(string destinatario, string nome) =>
        new(
            "conta-existente",
            destinatario,
            "Já tem conta",
            $"Olá {nome},\n\nJá tem conta. Se esqueceu a palavra-passe, recupere-a.\n\nSe não pediu um registo, ignore esta mensagem.",
            $"<p>Olá {CodificacaoHtml.Codificar(nome)},</p><p>Já tem conta. Se esqueceu a palavra-passe, recupere-a.</p><p>Se não pediu um registo, ignore esta mensagem.</p>");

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

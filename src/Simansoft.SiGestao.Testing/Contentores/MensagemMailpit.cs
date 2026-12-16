namespace Simansoft.SiGestao.Testing.Contentores;

/// <summary>Mensagem recebida pelo Mailpit.</summary>
/// <param name="De">Endereço do remetente.</param>
/// <param name="Para">Endereços dos destinatários.</param>
/// <param name="Assunto">Assunto.</param>
/// <param name="Texto">Corpo em texto simples.</param>
/// <param name="Html">Corpo em HTML.</param>
public sealed record MensagemMailpit(string De, IReadOnlyList<string> Para, string Assunto, string Texto, string Html);

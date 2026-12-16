namespace Simansoft.SiGestao.Api.Email;

/// <summary>Mensagem de email.</summary>
/// <param name="Tipo">Código curto do tipo de mensagem (por exemplo <c>confirmacao-email</c>); é o que os logs mostram.</param>
/// <param name="Destinatario">Endereço do destinatário.</param>
/// <param name="Assunto">Assunto.</param>
/// <param name="Texto">Corpo em texto simples.</param>
/// <param name="Html">Corpo em HTML.</param>
public sealed record MensagemEmail(string Tipo, string Destinatario, string Assunto, string Texto, string Html);

using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;

using MimeKit;

namespace Simansoft.SiGestao.Api.Email;

internal sealed class EnviadorEmailSmtp(OpcoesEmail opcoes) : IEnviadorEmail
{
    public async Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        var email = new MimeMessage();
        email.From.Add(new MailboxAddress(opcoes.RemetenteNome, opcoes.RemetenteEndereco ?? string.Empty));
        email.To.Add(new MailboxAddress(null, mensagem.Destinatario));
        email.Subject = mensagem.Assunto;
        email.Body = new BodyBuilder { TextBody = mensagem.Texto, HtmlBody = mensagem.Html }.ToMessageBody();

        using var cliente = new SmtpClient();
        await cliente.ConnectAsync(opcoes.Servidor ?? string.Empty, opcoes.Porta, opcoes.Seguranca switch
        {
            SegurancaSmtp.Nenhuma => SecureSocketOptions.None,
            SegurancaSmtp.SslTls => SecureSocketOptions.SslOnConnect,
            _ => SecureSocketOptions.StartTls,
        }, ct);
        if (opcoes.Utilizador is not null)
        {
            await cliente.AuthenticateAsync(opcoes.Utilizador, opcoes.PalavraPasse ?? string.Empty, ct);
        }

        await cliente.SendAsync(new SendRequest(email), ct);
        await cliente.DisconnectAsync(true, ct);
    }
}

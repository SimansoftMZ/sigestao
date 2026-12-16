namespace Simansoft.SiGestao.Api.Email;

// Marcador: sem SMTP configurado nem enviador da distro. Nunca deve ser chamado (a fila fica indisponível).
internal sealed class EnviadorEmailIndisponivel : IEnviadorEmail
{
    public Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct) =>
        throw new InvalidOperationException("O envio de email não está configurado (falta Email:Smtp:Servidor).");
}

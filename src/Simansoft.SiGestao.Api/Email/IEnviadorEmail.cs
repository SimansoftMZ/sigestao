namespace Simansoft.SiGestao.Api.Email;

/// <summary>Envia um email. A base traz a implementação SMTP; a distro pode registar outra.</summary>
public interface IEnviadorEmail
{
    /// <summary>Envia a mensagem.</summary>
    /// <param name="mensagem">Mensagem a enviar.</param>
    /// <param name="ct">Cancelamento.</param>
    /// <returns>A tarefa de envio.</returns>
    Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct);
}

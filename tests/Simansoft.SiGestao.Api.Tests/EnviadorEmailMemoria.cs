using System.Collections.Concurrent;
using System.Threading.Channels;

using Simansoft.SiGestao.Api.Email;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Enviador de teste: guarda as mensagens em memória em vez de as enviar.</summary>
public sealed class EnviadorEmailMemoria : IEnviadorEmail
{
    private readonly ConcurrentQueue<MensagemEmail> _mensagens = new();
    private readonly Channel<MensagemEmail> _canal = Channel.CreateUnbounded<MensagemEmail>();

    /// <summary>Mensagens recebidas até agora.</summary>
    public IReadOnlyCollection<MensagemEmail> Mensagens => [.. _mensagens];

    /// <inheritdoc />
    public Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct)
    {
        _mensagens.Enqueue(mensagem);
        _canal.Writer.TryWrite(mensagem);
        return Task.CompletedTask;
    }

    /// <summary>Espera pela próxima mensagem ainda não lida.</summary>
    /// <param name="ct">Cancelamento da espera.</param>
    /// <returns>A mensagem.</returns>
    public async Task<MensagemEmail> EsperarAsync(CancellationToken ct) => await _canal.Reader.ReadAsync(ct);
}

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Guarda a mensagem formatada e a excepção de cada registo, de qualquer categoria.</summary>
public sealed class LogsCapturados : ILoggerProvider
{
    private readonly ConcurrentQueue<(LogLevel Nivel, string Mensagem, Exception? Excepcao)> _registos = new();

    /// <summary>Registos capturados até agora.</summary>
    public IReadOnlyCollection<(string Mensagem, Exception? Excepcao)> Registos => [.. _registos.Select(r => (r.Mensagem, r.Excepcao))];

    /// <summary>Nível e mensagem de cada registo capturado até agora, pela ordem de chegada.</summary>
    public IReadOnlyList<(LogLevel Nivel, string Mensagem)> PorNivel => [.. _registos.Select(r => (r.Nivel, r.Mensagem))];

    /// <summary>Avisos desde o registo <paramref name="antes"/>, sem os que o host já dá: o do limite de corpo (o <c>TestServer</c> não o aplica) e o do limite de falhas atingido.</summary>
    public IReadOnlyList<string> AvisosDesde(int antes) =>
        [.. PorNivel.Skip(antes)
            .Where(r => r.Nivel == LogLevel.Warning
                && !r.Mensagem.StartsWith("A request body size limit", StringComparison.Ordinal)
                && !r.Mensagem.StartsWith("Limite ", StringComparison.Ordinal))
            .Select(r => r.Mensagem)];

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Capturador(_registos);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Capturador(ConcurrentQueue<(LogLevel Nivel, string Mensagem, Exception? Excepcao)> registos) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            registos.Enqueue((logLevel, formatter(state, exception), exception));
    }
}

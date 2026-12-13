using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Guarda a mensagem formatada e a excepção de cada registo, de qualquer categoria.</summary>
public sealed class LogsCapturados : ILoggerProvider
{
    private readonly ConcurrentQueue<(string Mensagem, Exception? Excepcao)> _registos = new();

    /// <summary>Registos capturados até agora.</summary>
    public IReadOnlyCollection<(string Mensagem, Exception? Excepcao)> Registos => [.. _registos];

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Capturador(_registos);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Capturador(ConcurrentQueue<(string Mensagem, Exception? Excepcao)> registos) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            registos.Enqueue((formatter(state, exception), exception));
    }
}

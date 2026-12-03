namespace Simansoft.SiGestao.Testing;

/// <summary>Relógio que devolve sempre o mesmo instante, para testes.</summary>
public sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
{
    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => agora.ToUniversalTime();
}

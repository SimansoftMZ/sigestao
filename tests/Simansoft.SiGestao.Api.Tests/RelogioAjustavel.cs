namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Relógio que o teste pode adiantar; começa na hora actual.</summary>
public sealed class RelogioAjustavel : TimeProvider
{
    /// <summary>Instante devolvido por <see cref="GetUtcNow"/>.</summary>
    public DateTimeOffset Agora { get; set; } = DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Agora;
}

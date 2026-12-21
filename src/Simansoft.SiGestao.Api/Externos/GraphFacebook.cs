using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Externos;

/// <summary>Resposta do <c>debug_token</c> da Graph API.</summary>
internal sealed record RespostaDebugTokenFacebook([property: JsonPropertyName("data")] DadosDebugTokenFacebook? Data);

/// <summary>Dados do token no <c>debug_token</c>; <c>IssuedAt</c> em segundos Unix.</summary>
internal sealed record DadosDebugTokenFacebook(
    [property: JsonPropertyName("app_id")] string? AppId,
    [property: JsonPropertyName("is_valid")] bool IsValid,
    [property: JsonPropertyName("user_id")] string? UserId,
    [property: JsonPropertyName("issued_at")] long? IssuedAt);

/// <summary>Resposta do <c>/me</c> da Graph API.</summary>
internal sealed record PerfilFacebook(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("email")] string? Email);

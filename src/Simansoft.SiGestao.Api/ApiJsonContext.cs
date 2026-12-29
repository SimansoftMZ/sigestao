using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Authentication.BearerToken;

using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Seguranca;

namespace Simansoft.SiGestao.Api;

/// <summary>Contexto JSON (source generator) dos tipos do framework que a API devolve.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AccessTokenResponse))]
[JsonSerializable(typeof(DadosRegistoExterno))]
[JsonSerializable(typeof(RespostaDebugTokenFacebook))]
[JsonSerializable(typeof(PerfilFacebook))]
[JsonSerializable(typeof(RespostaErroFacebook))]
internal sealed partial class ApiJsonContext : JsonSerializerContext
{
}

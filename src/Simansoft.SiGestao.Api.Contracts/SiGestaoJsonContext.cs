using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Contexto JSON (source generator) dos pedidos da API, com nomes em camelCase.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PedidoEntrar))]
[JsonSerializable(typeof(PedidoRenovar))]
[JsonSerializable(typeof(PedidoMudarPalavraPasse))]
[JsonSerializable(typeof(RespostaEu))]
public sealed partial class SiGestaoJsonContext : JsonSerializerContext
{
}

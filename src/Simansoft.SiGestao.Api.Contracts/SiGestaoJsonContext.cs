using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Contexto JSON (source generator) dos pedidos da API, com nomes em camelCase.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PedidoEntrar))]
[JsonSerializable(typeof(PedidoRenovar))]
[JsonSerializable(typeof(PedidoMudarPalavraPasse))]
[JsonSerializable(typeof(RespostaEu))]
[JsonSerializable(typeof(PedidoCriarEmpresa))]
[JsonSerializable(typeof(RespostaEmpresa))]
[JsonSerializable(typeof(PedidoCriarUtilizador))]
[JsonSerializable(typeof(PedidoAlterarUtilizador))]
[JsonSerializable(typeof(PedidoRedefinirPalavraPasse))]
[JsonSerializable(typeof(RespostaUtilizador))]
[JsonSerializable(typeof(IReadOnlyList<RespostaEmpresa>))]
[JsonSerializable(typeof(IReadOnlyList<RespostaUtilizador>))]
public sealed partial class SiGestaoJsonContext : JsonSerializerContext
{
}

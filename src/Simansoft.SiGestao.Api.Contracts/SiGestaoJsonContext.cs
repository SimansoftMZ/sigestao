using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Contexto JSON (source generator) dos pedidos da API, com nomes em camelCase.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PedidoEntrar))]
[JsonSerializable(typeof(PedidoRenovar))]
[JsonSerializable(typeof(PedidoConfirmarEmail))]
[JsonSerializable(typeof(PedidoRecuperarPalavraPasse))]
[JsonSerializable(typeof(PedidoConcluirRecuperacao))]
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
[JsonSerializable(typeof(PedidoAlterarEmpresa))]
[JsonSerializable(typeof(RespostaPermissao))]
[JsonSerializable(typeof(PedidoCriarPerfil))]
[JsonSerializable(typeof(PedidoAlterarPerfil))]
[JsonSerializable(typeof(RespostaPerfil))]
[JsonSerializable(typeof(IReadOnlyList<RespostaPermissao>))]
[JsonSerializable(typeof(IReadOnlyList<RespostaPerfil>))]
[JsonSerializable(typeof(PedidoDarAcesso))]
[JsonSerializable(typeof(PedidoMudarAcesso))]
[JsonSerializable(typeof(RespostaAcesso))]
[JsonSerializable(typeof(IReadOnlyList<RespostaAcesso>))]
[JsonSerializable(typeof(PedidoConvidar))]
[JsonSerializable(typeof(PedidoAceitarConvite))]
[JsonSerializable(typeof(PedidoRegisto))]
[JsonSerializable(typeof(PedidoConcluirRegisto))]
[JsonSerializable(typeof(RespostaMetodosAutenticacao))]
[JsonSerializable(typeof(RespostaMetodosEu))]
[JsonSerializable(typeof(PedidoRetirarPalavraPasse))]
[JsonSerializable(typeof(RespostaConvite))]
[JsonSerializable(typeof(IReadOnlyList<RespostaConvite>))]
public sealed partial class SiGestaoJsonContext : JsonSerializerContext
{
}

using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de alteração da empresa actual: <c>PUT /v1/seguranca/empresas/actual</c>.</summary>
/// <param name="Nome">Novo nome (1 a 200 caracteres).</param>
/// <param name="Fuso">Novo fuso horário IANA.</param>
/// <param name="Versao">Versão da empresa que o cliente leu.</param>
public sealed record PedidoAlterarEmpresa(string Nome, string Fuso, [property: JsonRequired] int Versao);

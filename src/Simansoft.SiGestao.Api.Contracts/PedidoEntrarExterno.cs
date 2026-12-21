namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Entrada com um fornecedor externo.</summary>
/// <param name="Fornecedor">Fornecedor (Microsoft, Google ou Apple).</param>
/// <param name="Token">ID token OIDC do fornecedor.</param>
/// <param name="Nonce">Nonce pedido a <c>POST /v1/seguranca/autenticacao/externo/nonce</c> e usado no token.</param>
public sealed record PedidoEntrarExterno(string Fornecedor, string Token, string Nonce);

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Nonce de uso único para o ID token de um fornecedor externo, na resposta de <c>POST /v1/seguranca/autenticacao/externo/nonce</c>.</summary>
/// <param name="Nonce">Valor opaco, válido 10 minutos; o cliente passa-o ao fornecedor e devolve-o com o token.</param>
public sealed record RespostaNonceExterno(string Nonce);

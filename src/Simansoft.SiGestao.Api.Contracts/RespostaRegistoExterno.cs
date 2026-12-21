namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Resposta (202) à entrada com um fornecedor externo sem conta para o email: o token para concluir o registo.</summary>
/// <param name="Token">Token a enviar em <c>POST /v1/seguranca/registo/concluir</c>, válido 24 horas.</param>
/// <param name="Email">Email garantido pelo fornecedor, para o formulário.</param>
/// <param name="Nome">Nome do pedido de entrada, se veio.</param>
public sealed record RespostaRegistoExterno(string Token, string Email, string? Nome);

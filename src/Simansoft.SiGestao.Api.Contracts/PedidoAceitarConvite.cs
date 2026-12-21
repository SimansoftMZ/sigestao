namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido para aceitar um convite com o token do link; o nome, a palavra-passe e o fornecedor só servem se o email ainda não tem conta.</summary>
/// <param name="Token">Token do link do convite.</param>
/// <param name="Nome">Nome da conta nova.</param>
/// <param name="PalavraPasse">Palavra-passe da conta nova; não se envia com <paramref name="Externo"/>.</param>
/// <param name="Externo">Token e nonce de um fornecedor externo, em vez da palavra-passe; com conta confirmada existente ignora-se, mas tem de ser válido.</param>
public sealed record PedidoAceitarConvite(string Token, string? Nome, string? PalavraPasse, PedidoAssociarLoginExterno? Externo = null);

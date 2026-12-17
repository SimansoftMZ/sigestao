namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido para aceitar um convite com o token do link; o nome e a palavra-passe só servem se o email ainda não tem conta.</summary>
/// <param name="Token">Token do link do convite.</param>
/// <param name="Nome">Nome da conta nova.</param>
/// <param name="PalavraPasse">Palavra-passe da conta nova.</param>
public sealed record PedidoAceitarConvite(string Token, string? Nome, string? PalavraPasse);

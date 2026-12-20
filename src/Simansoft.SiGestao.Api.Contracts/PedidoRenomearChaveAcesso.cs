namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Novo nome de uma chave de acesso.</summary>
/// <param name="Nome">Nome da chave (1 a 100 caracteres, sem espaços no início nem no fim).</param>
public sealed record PedidoRenomearChaveAcesso(string Nome);

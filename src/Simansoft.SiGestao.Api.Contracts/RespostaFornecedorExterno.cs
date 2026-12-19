namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Fornecedor externo de identidade configurado, nas respostas de <c>GET /v1/seguranca/autenticacao/metodos</c>.</summary>
/// <param name="Fornecedor">Nome do fornecedor (<c>Microsoft</c>, <c>Google</c>, <c>Apple</c> ou <c>Facebook</c>).</param>
/// <param name="ClientIds">Identificadores públicos de cliente que a instalação aceita; nunca segredos.</param>
public sealed record RespostaFornecedorExterno(string Fornecedor, IReadOnlyList<string> ClientIds);

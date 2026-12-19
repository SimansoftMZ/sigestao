namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Formas de entrar disponíveis na instalação, na resposta de <c>GET /v1/seguranca/autenticacao/metodos</c>.</summary>
/// <param name="PalavraPasse">Entrar com email e palavra-passe; está sempre disponível.</param>
/// <param name="Passkeys">Entrar com passkey.</param>
/// <param name="Fornecedores">Fornecedores externos configurados.</param>
public sealed record RespostaMetodosAutenticacao(bool PalavraPasse, bool Passkeys, IReadOnlyList<RespostaFornecedorExterno> Fornecedores);

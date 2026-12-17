namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Conclusão do registo com o link recebido: <c>POST /v1/seguranca/registo/concluir</c>.</summary>
/// <param name="Token">Token do link.</param>
/// <param name="Nome">Nome do utilizador.</param>
/// <param name="PalavraPasse">Palavra-passe da conta.</param>
/// <param name="NomeEmpresa">Nome da empresa.</param>
/// <param name="Pais">País da empresa.</param>
/// <param name="NumeroFiscal">Número fiscal da empresa.</param>
/// <param name="Fuso">Fuso horário da empresa.</param>
public sealed record PedidoConcluirRegisto(string Token, string? Nome, string? PalavraPasse, string? NomeEmpresa, string? Pais, string? NumeroFiscal, string? Fuso);

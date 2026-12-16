namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Empresa, nas respostas de <c>/v1/seguranca/empresas</c>.</summary>
/// <param name="Id">Identificador da empresa.</param>
/// <param name="Nome">Nome da empresa.</param>
/// <param name="Pais">Código ISO do país.</param>
/// <param name="NumeroFiscal">Número fiscal, em maiúsculas.</param>
/// <param name="Fuso">Fuso horário IANA.</param>
/// <param name="Versao">Versão da empresa.</param>
public sealed record RespostaEmpresa(Guid Id, string Nome, string Pais, string NumeroFiscal, string Fuso, int Versao);

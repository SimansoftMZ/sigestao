namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de criação de uma empresa: <c>POST /v1/seguranca/empresas</c>.</summary>
/// <param name="Nome">Nome da empresa (1 a 200 caracteres).</param>
/// <param name="Pais">Código ISO do país, com duas letras maiúsculas.</param>
/// <param name="NumeroFiscal">Número fiscal, válido para o país.</param>
/// <param name="Fuso">Fuso horário IANA.</param>
/// <param name="AdministradorId">Utilizador que fica com o perfil Administrador da empresa.</param>
public sealed record PedidoCriarEmpresa(string Nome, string Pais, string NumeroFiscal, string Fuso, Guid AdministradorId);

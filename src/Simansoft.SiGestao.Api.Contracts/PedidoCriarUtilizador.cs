namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de criação de um utilizador: <c>POST /v1/seguranca/utilizadores</c>. A palavra-passe é temporária.</summary>
/// <param name="Nome">Nome do utilizador (1 a 200 caracteres).</param>
/// <param name="Email">Email do utilizador.</param>
/// <param name="PalavraPasse">Palavra-passe temporária, que o utilizador muda na primeira entrada.</param>
/// <param name="AdministradorInstalacao">Indica se administra a instalação.</param>
public sealed record PedidoCriarUtilizador(string Nome, string Email, string PalavraPasse, bool AdministradorInstalacao);

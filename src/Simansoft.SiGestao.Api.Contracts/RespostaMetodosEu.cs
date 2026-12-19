namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Formas de entrar do utilizador autenticado que contam na instalação, na resposta de <c>GET /v1/seguranca/eu/metodos</c>.</summary>
/// <param name="PalavraPasse">A conta tem palavra-passe.</param>
/// <param name="ChavesAcesso">Chaves de acesso, se as passkeys estão ligadas.</param>
/// <param name="LoginsExternos">Logins externos activos de fornecedores ligados.</param>
public sealed record RespostaMetodosEu(bool PalavraPasse, IReadOnlyList<RespostaChaveAcesso> ChavesAcesso, IReadOnlyList<RespostaLoginExterno> LoginsExternos);

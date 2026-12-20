using System.Text.Json;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Registo de uma chave de acesso.</summary>
/// <param name="Credencial">Resultado do <c>navigator.credentials.create()</c> serializado em JSON, como objecto.</param>
/// <param name="Estado">Estado devolvido com as opções.</param>
/// <param name="Nome">Nome da chave (1 a 100 caracteres, sem espaços no início nem no fim).</param>
public sealed record PedidoRegistarChaveAcesso(JsonElement Credencial, string Estado, string Nome);

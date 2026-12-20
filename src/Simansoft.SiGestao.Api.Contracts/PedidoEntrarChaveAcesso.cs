using System.Text.Json;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Entrada com uma chave de acesso.</summary>
/// <param name="Credencial">Resultado do <c>navigator.credentials.get()</c> serializado em JSON, como objecto.</param>
/// <param name="Estado">Estado devolvido com as opções.</param>
public sealed record PedidoEntrarChaveAcesso(JsonElement Credencial, string Estado);

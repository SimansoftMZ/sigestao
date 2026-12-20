using System.Text.Json;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Opções para registar uma chave de acesso: o cliente passa-as ao <c>parseCreationOptionsFromJSON</c>.</summary>
/// <param name="Opcoes">Opções de criação da credencial (WebAuthn), como objecto JSON.</param>
/// <param name="Estado">Estado opaco, de uso único e válido 5 minutos; devolve-se no registo.</param>
public sealed record RespostaOpcoesChaveAcesso(JsonElement Opcoes, string Estado);

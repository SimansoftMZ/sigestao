using System.Text.Json.Nodes;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

/// <summary>Compara os <c>Dados</c> pelo JSON lido, não pelo texto.</summary>
internal static class LeituraDados
{
    public static JsonObject Ler(string? dados)
    {
        Assert.NotNull(dados);
        return JsonNode.Parse(dados)!.AsObject();
    }

    public static void Igual(string esperado, string? dados) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(esperado), Ler(dados)), $"Esperado: {esperado}\nObtido: {dados}");
}

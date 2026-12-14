using System.Text;
using System.Text.Json;

using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class JsonInvalidoTests(ContentoresSgbd contentores)
{
    public enum Caso
    {
        EntrarNulo,
        EntrarVazio,
        EntrarMalformado,
        EntrarTipoErrado,
        RenovarNulo,
        RenovarVazio,
        RenovarMalformado,
        RenovarTipoErrado,
    }

    public static IEnumerable<TheoryDataRow<string, Caso>> Casos => Sgbds.Com(
        Caso.EntrarNulo,
        Caso.EntrarVazio,
        Caso.EntrarMalformado,
        Caso.EntrarTipoErrado,
        Caso.RenovarNulo,
        Caso.RenovarVazio,
        Caso.RenovarMalformado,
        Caso.RenovarTipoErrado);

    private static string Rota(Caso caso) =>
        $"/v1/seguranca/autenticacao/{(caso < Caso.RenovarNulo ? "entrar" : "renovar")}";

    // O marcador vai nos corpos que o permitem, para provar que nada do pedido volta na resposta nem nos logs.
    private static string Corpo(Caso caso, string marcador) => caso switch
    {
        Caso.EntrarNulo or Caso.RenovarNulo => "null",
        Caso.EntrarVazio or Caso.RenovarVazio => string.Empty,
        Caso.EntrarMalformado => $"{{\"email\":\"{marcador}\"",
        Caso.RenovarMalformado => $"{{\"tokenRenovacao\":\"{marcador}\"",
        Caso.EntrarTipoErrado => $"{{\"email\":[\"{marcador}\"],\"palavraPasse\":\"{marcador}\"}}",
        _ => $"{{\"tokenRenovacao\":[\"{marcador}\"]}}",
    };

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task Pedido_CorpoIlegivel_Responde400EmProblemDetails(string sgbd, Caso caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var marcador = $"segredo-{Guid.NewGuid():N}";
        using var corpo = new StringContent(Corpo(caso, marcador), Encoding.UTF8, "application/json");

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota(caso), corpo: corpo);

        await HostApi.ConferirProblemaAsync(resposta, 400, "O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros.");
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(texto);
        Assert.False(documento.RootElement.TryGetProperty("errors", out _));
        Assert.DoesNotContain(marcador, texto, StringComparison.Ordinal);
        foreach (var (mensagem, excepcao) in host.Logs.Registos)
        {
            Assert.DoesNotContain(marcador, mensagem, StringComparison.Ordinal);
            Assert.DoesNotContain(marcador, excepcao?.ToString() ?? string.Empty, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Pedido_TipoDeConteudoNaoJson_Responde415EmProblemDetails(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        using var corpo = new StringContent("{\"email\":\"a@exemplo.test\",\"palavraPasse\":\"x\"}", Encoding.UTF8, "text/plain");

        using var resposta = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/autenticacao/entrar", corpo: corpo);

        await HostApi.ConferirProblemaAsync(resposta, 415, "O corpo do pedido tem de ser application/json.");
    }
}

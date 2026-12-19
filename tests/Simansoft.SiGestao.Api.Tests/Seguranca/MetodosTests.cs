using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class MetodosTests(ContentoresSgbd contentores)
{
    private const string Rota = "/v1/seguranca/autenticacao/metodos";

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Metodos_SemConfiguracao_SoPalavraPasse(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.True(corpo.RootElement.GetProperty("palavraPasse").GetBoolean());
        Assert.False(corpo.RootElement.GetProperty("chavesAcesso").GetBoolean());
        Assert.Empty(corpo.RootElement.GetProperty("fornecedores").EnumerateArray());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Metodos_ComConfiguracao_DevolveClientIdsSemSegredo(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota);

        Assert.Equal(200, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(HostApi.SegredoFacebookDeTeste, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(host.Logs.Registos, r => r.Mensagem.Contains(HostApi.SegredoFacebookDeTeste, StringComparison.Ordinal));
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.True(corpo.RootElement.GetProperty("palavraPasse").GetBoolean());
        Assert.True(corpo.RootElement.GetProperty("chavesAcesso").GetBoolean());
        var fornecedores = corpo.RootElement.GetProperty("fornecedores").EnumerateArray()
            .Select(f => (f.GetProperty("fornecedor").GetString(), string.Join(" ", f.GetProperty("clientIds").EnumerateArray().Select(c => c.GetString()))))
            .ToList();
        Assert.Equal(
            [
                ("Microsoft", HostApi.ClientIdMicrosoftDeTeste),
                ("Google", "google-web.apps.googleusercontent.com google-android.apps.googleusercontent.com"),
                ("Apple", "mz.co.exemplo.app"),
                ("Facebook", "1234567890"),
            ],
            fornecedores);
    }
}

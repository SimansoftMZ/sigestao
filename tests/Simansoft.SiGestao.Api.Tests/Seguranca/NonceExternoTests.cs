using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class NonceExternoTests(ContentoresSgbd contentores)
{
    private const string Rota = "/v1/seguranca/autenticacao/externo/nonce";

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Nonce_Anonimo_DevolveNonceQueOValidadorAceita(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var nonce = await host.NonceAsync();

        Assert.False(string.IsNullOrEmpty(nonce));
        var validador = host.Servicos.GetRequiredService<ValidadorTokensExternos>();
        Assert.True(ValidadorTokensExternos.TentarFornecedor("Google", out var google));
        var identidade = await validador.ValidarAsync(google, host.TokenOidc("Google", nonce, "sub-123", "ana@exemplo.test"), nonce, TestContext.Current.CancellationToken);
        Assert.NotNull(identidade);
        Assert.Equal("sub-123", identidade.Chave);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Nonce_SemFornecedores_Responde404(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota);

        await HostApi.ConferirProblemaAsync(resposta, 404, ExigenciaFormaEntrada.Mensagem);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Nonce_OnzePedidosNoMinuto_Passam(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);

        for (var i = 0; i < 11; i++)
        {
            Assert.False(string.IsNullOrEmpty(await host.NonceAsync("203.0.113.70")));
        }
    }
}

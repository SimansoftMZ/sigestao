using System.Text.Json;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class AuditoriaContextoTests(ContentoresSgbd contentores)
{
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarEmpresa_DoisPedidos_AutorIpECorrelacaoDeCadaUm(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var administrador = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(administrador.Id);
        var (acesso, _) = await host.ObterTokensAsync(administrador);
        var versao = (await host.LerEmpresaAsync(empresa)).Versao;

        async Task AlterarAsync(int lida)
        {
            using var resposta = await host.PedidoAsync(
                HttpMethod.Put,
                "/v1/seguranca/empresas/actual",
                acesso,
                empresa.ToString(),
                HostApi.CorpoAlterarEmpresa($"Alterada {Guid.NewGuid():N}", "Africa/Maputo", lida));
            Assert.Equal(200, (int)resposta.StatusCode);
        }

        host.Cliente.DefaultRequestHeaders.Add(IpTeste.Cabecalho, "2001:db8:1:2:aaaa::1");
        await AlterarAsync(versao);
        var primeiro = Assert.Single(await host.LerRegistosAsync(r => r.EntidadeId == empresa && r.Accao == "Alteracao"));

        host.Cliente.DefaultRequestHeaders.Remove(IpTeste.Cabecalho);
        await AlterarAsync(versao + 1);
        var segundo = Assert.Single(
            await host.LerRegistosAsync(r => r.EntidadeId == empresa && r.Accao == "Alteracao"), r => r.Id != primeiro.Id);

        Assert.All([primeiro, segundo], r =>
        {
            Assert.Equal("Api", r.Origem);
            Assert.Equal(administrador.Id, r.AutorId);
        });
        Assert.Equal("2001:db8:1:2:aaaa::1", primeiro.Ip);
        Assert.Null(segundo.Ip);
        Assert.NotEqual(primeiro.Correlacao, segundo.Correlacao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DarAcesso_ConvitePendente_CancelamentoComAutorDoPedido(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var email = $"ana-{Guid.NewGuid():N}@exemplo.test";
        using var convidado = await host.PedidoAsync(
            HttpMethod.Post, "/v1/seguranca/convites", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoConvidar(email, c.PerfilConsulta.Id));
        Assert.Equal(201, (int)convidado.StatusCode);
        var convite = JsonSerializer.Deserialize(await convidado.Content.ReadAsStringAsync(ct), SiGestaoJsonContext.Default.RespostaConvite)!;
        await host.CriarUtilizadorAsync(email: email);
        host.Cliente.DefaultRequestHeaders.Add(IpTeste.Cabecalho, "203.0.113.24");

        using var dado = await host.PedidoAsync(
            HttpMethod.Post, "/v1/seguranca/acessos", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(email, c.PerfilConsulta.Id));

        Assert.Equal(201, (int)dado.StatusCode);
        var acesso = JsonSerializer.Deserialize(await dado.Content.ReadAsStringAsync(ct), SiGestaoJsonContext.Default.RespostaAcesso)!;
        var cancelamento = Assert.Single(await host.LerRegistosAsync(r => r.EntidadeId == convite.Id && r.Accao == "Alteracao"));
        var criacao = Assert.Single(await host.LerRegistosAsync(r => r.EntidadeId == acesso.Id && r.Accao == "Criacao"));
        Assert.All([cancelamento, criacao], r =>
        {
            Assert.Equal("Api", r.Origem);
            Assert.Equal(c.Administrador.Id, r.AutorId);
            Assert.Equal("203.0.113.24", r.Ip);
        });
        Assert.Equal(cancelamento.Correlacao, criacao.Correlacao);
    }
}

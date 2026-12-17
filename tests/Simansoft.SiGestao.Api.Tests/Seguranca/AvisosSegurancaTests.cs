using System.Net.Http.Json;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class AvisosSegurancaTests(ContentoresSgbd contentores)
{
    public enum Via
    {
        Mudar,
        Acessos,
        Utilizadores,
    }

    private const string NomeAutor = "Ana Autora";
    private const string PalavraPasseNova = "palavra-passe-nova-1";

    public static IEnumerable<TheoryDataRow<string, Via>> CasosAdministrador =>
        Sgbds.Com(Via.Acessos, Via.Utilizadores);

    public static IEnumerable<TheoryDataRow<string, Via>> CasosTodasAsVias =>
        Sgbds.Com(Via.Mudar, Via.Acessos, Via.Utilizadores);

    private static async Task<MensagemEmail> EsperarAsync(HostApi host)
    {
        var ct = TestContext.Current.CancellationToken;
        return await host.Email!.EsperarAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    // Muda a palavra-passe do alvo pela via indicada e devolve o alvo; falha se a operação não correr bem.
    private static async Task<Utilizador> MudarAsync(HostApi host, Via via, bool confirmar)
    {
        HttpResponseMessage resposta;
        Utilizador alvo;
        if (via == Via.Mudar)
        {
            alvo = await host.CriarUtilizadorAsync();
            if (confirmar)
            {
                await host.ConfirmarEmailAsync(alvo.Id);
            }

            var (acesso, _) = await host.ObterTokensAsync(alvo);
            resposta = await host.PedidoAsync(
                HttpMethod.Post,
                "/v1/seguranca/eu/palavra-passe",
                acesso,
                corpo: JsonContent.Create(new PedidoMudarPalavraPasse(HostApi.PalavraPasseDeTeste, PalavraPasseNova), SiGestaoJsonContext.Default.PedidoMudarPalavraPasse));
        }
        else
        {
            var autor = await host.CriarUtilizadorAsync(administradorInstalacao: via == Via.Utilizadores, nome: NomeAutor);
            alvo = await host.CriarUtilizadorAsync();
            if (confirmar)
            {
                await host.ConfirmarEmailAsync(alvo.Id);
            }

            if (via == Via.Utilizadores)
            {
                var (acesso, _) = await host.ObterTokensAsync(autor);
                resposta = await host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{alvo.Id}/palavra-passe", acesso, corpo: HostApi.CorpoRedefinirPalavraPasse(PalavraPasseNova));
            }
            else
            {
                var empresa = await host.CriarEmpresaAsync(autor.Id);
                await host.DarAcessoAsync(empresa, autor.Id, alvo.Id);
                var (acesso, _) = await host.ObterTokensAsync(autor);
                var acessoAlvo = await host.LerAcessoAsync(empresa, alvo.Id);
                resposta = await host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/acessos/{acessoAlvo.Id}/palavra-passe", acesso, empresa.ToString(), HostApi.CorpoRedefinirPalavraPasse(PalavraPasseNova));
            }
        }

        using (resposta)
        {
            Assert.True((int)resposta.StatusCode is 200 or 204, $"Estado {(int)resposta.StatusCode}.");
        }

        return alvo;
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasse_EmailConfirmado_Avisa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);

        var utilizador = await MudarAsync(host, Via.Mudar, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("palavra-passe-mudada", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
    }

    [Theory]
    [MemberData(nameof(CasosAdministrador))]
    public async Task RedefinirPalavraPasse_PeloAdministrador_AvisaComAutor(string sgbd, Via via)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);

        var alvo = await MudarAsync(host, via, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("palavra-passe-redefinida", mensagem.Tipo);
        Assert.Equal(alvo.Email, mensagem.Destinatario);
        Assert.Contains(NomeAutor, mensagem.Texto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(CasosTodasAsVias))]
    public async Task Avisos_EmailPorConfirmar_NaoAvisa(string sgbd, Via via)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);

        await MudarAsync(host, via, confirmar: false);

        // A fila é assíncrona: dá-lhe tempo para entregar o que lá estiver.
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Empty(host.Email!.Mensagens);
    }
}

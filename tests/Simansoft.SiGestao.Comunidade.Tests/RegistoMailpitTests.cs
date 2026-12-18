using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Testing.Contentores;

[assembly: AssemblyFixture(typeof(ContentorMailpit))]

namespace Simansoft.SiGestao.Comunidade.Tests;

[Trait("Contentor", "Mailpit")]
public partial class RegistoMailpitTests(ContentoresSgbd contentores, ContentorMailpit mailpit)
{
    [GeneratedRegex(@"/registo/concluir\?token=(\S+)")]
    private static partial Regex PadraoLink();

    private static async Task<MensagemMailpit> EsperarMensagemAsync(ContentorMailpit mailpit, string destinatario, CancellationToken ct)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            while (true)
            {
                var mensagens = await mailpit.LerMensagensAsync(limite.Token);
                var encontrada = mensagens.FirstOrDefault(m => m.Para.Contains(destinatario, StringComparer.OrdinalIgnoreCase));
                if (encontrada is not null)
                {
                    return encontrada;
                }

                await Task.Delay(200, limite.Token);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new Xunit.Sdk.XunitException("O email do registo não chegou ao Mailpit em 30 s.");
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RegistoEConcluir_ComMailpit_CriaEmpresaEEuResponde(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        await mailpit.IniciarAsync(ct);
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        using (var saida = new StringWriter())
        using (var erro = new StringWriter())
        {
            var codigo = await Comandos.ExecutarAsync(
                ["migrar", $"--Sgbd={sgbd}", $"--ConnectionStrings:SiGestao={cadeia}"], new StringReader(string.Empty), saida, erro);
            Assert.True(codigo == 0, erro.ToString());
        }

        var configuracao = new Dictionary<string, string?>
        {
            ["Identidade:AutoRegisto"] = "true",
            ["Email:Smtp:Servidor"] = mailpit.Servidor,
            ["Email:Smtp:Porta"] = mailpit.PortaSmtp.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Email:Smtp:Seguranca"] = "Nenhuma",
            ["Email:Remetente:Endereco"] = "no-reply@exemplo.test",
            ["Email:UrlCliente"] = "https://app.exemplo.test",
        };
        await using var host = await HostComunidade.CriarAsync(configuracao, sgbd: sgbd, cadeiaLigacao: cadeia);
        var email = $"ana-{Guid.NewGuid():N}@exemplo.test";
        var nuit = $"7{Random.Shared.Next(10_000_000, 99_999_999)}";

        using var registo = await host.Cliente.PostAsync(
            new Uri("/v1/seguranca/registo", UriKind.Relative),
            JsonContent.Create(new PedidoRegisto(email), SiGestaoJsonContext.Default.PedidoRegisto), ct);
        Assert.Equal(202, (int)registo.StatusCode);

        var mensagem = await EsperarMensagemAsync(mailpit, email, ct);
        Assert.Contains("Conclua o seu registo", mensagem.Assunto + mensagem.Texto, StringComparison.Ordinal);
        var ligacao = PadraoLink().Match(mensagem.Texto);
        Assert.True(ligacao.Success, "A mensagem não tem o link do registo.");
        var token = Uri.UnescapeDataString(ligacao.Groups[1].Value);
        using var concluir = await host.Cliente.PostAsync(
            new Uri("/v1/seguranca/registo/concluir", UriKind.Relative),
            JsonContent.Create(
                new PedidoConcluirRegisto(token, "Ana Nova", "palavra-passe-nova-123", "Empresa Nova", "MZ", nuit, "Africa/Maputo"),
                SiGestaoJsonContext.Default.PedidoConcluirRegisto),
            ct);
        Assert.Equal(200, (int)concluir.StatusCode);
        using var tokens = JsonDocument.Parse(await concluir.Content.ReadAsStringAsync(ct));

        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/v1/seguranca/eu");
        pedido.Headers.Authorization = new("Bearer", tokens.RootElement.GetProperty("accessToken").GetString());
        using var eu = await host.Cliente.SendAsync(pedido, ct);

        Assert.Equal(200, (int)eu.StatusCode);
        using var corpo = JsonDocument.Parse(await eu.Content.ReadAsStringAsync(ct));
        var empresa = Assert.Single(corpo.RootElement.GetProperty("empresas").EnumerateArray());
        Assert.Equal("Empresa Nova", empresa.GetProperty("nome").GetString());
        Assert.Equal("Administrador", empresa.GetProperty("perfil").GetString());
    }
}

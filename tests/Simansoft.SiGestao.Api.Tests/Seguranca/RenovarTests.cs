using System.Security.Cryptography;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class RenovarTests(ContentoresSgbd contentores)
{
    public enum Valido
    {
        Novo,
        QuaseExpirado,
    }

    public enum Recusado
    {
        Expirado,
        Lixo,
        TokenDeAcesso,
    }

    public enum Limite
    {
        QuaseExpirado,
        Expirado,
    }

    private const string MensagemRenovacao = "A sessão terminou. Entre de novo.";

    public static IEnumerable<TheoryDataRow<string, Valido>> CasosValido => Sgbds.Com(Valido.Novo, Valido.QuaseExpirado);

    public static IEnumerable<TheoryDataRow<string, Recusado>> CasosRecusado => Sgbds.Com(Recusado.Expirado, Recusado.Lixo, Recusado.TokenDeAcesso);

    public static IEnumerable<TheoryDataRow<string, Limite>> CasosRelogioAdiantado => Sgbds.Com(Limite.QuaseExpirado, Limite.Expirado);

    private static async Task<(string Acesso, string Renovacao)> EntrarAsync(HostApi host, Utilizador utilizador)
    {
        using var resposta = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste);
        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        return (corpo.RootElement.GetProperty("accessToken").GetString()!, corpo.RootElement.GetProperty("refreshToken").GetString()!);
    }

    [Theory]
    [MemberData(nameof(CasosValido))]
    public async Task RenovarAsync_TokenValido_DevolveTokensNovos(string sgbd, Valido valido)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var inicio = host.Relogio.Agora;
        var (acesso, renovacao) = await EntrarAsync(host, utilizador);
        if (valido == Valido.QuaseExpirado)
        {
            // Suposição do plano: o relógio do teste é o TimeProvider do contentor, que o endpoint usa para conferir a validade.
            host.Relogio.Agora = inicio.AddDays(14).AddSeconds(-1);
        }

        using var resposta = await host.RenovarAsync(renovacao);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.Equal("Bearer", corpo.RootElement.GetProperty("tokenType").GetString());
        Assert.NotEqual(acesso, corpo.RootElement.GetProperty("accessToken").GetString());
        Assert.NotEqual(renovacao, corpo.RootElement.GetProperty("refreshToken").GetString());
    }

    [Theory]
    [MemberData(nameof(CasosRecusado))]
    public async Task RenovarAsync_TokenRecusado_Responde401(string sgbd, Recusado recusado)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, renovacao) = await EntrarAsync(host, utilizador);
        var token = recusado switch
        {
            Recusado.Lixo => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
            Recusado.TokenDeAcesso => acesso,
            _ => renovacao,
        };
        if (recusado == Recusado.Expirado)
        {
            // Passa os 14 dias do token com folga de um segundo, medidos a partir da hora real da emissão.
            host.Relogio.Agora = DateTimeOffset.UtcNow.AddDays(14).AddSeconds(1);
        }

        using var resposta = await host.RenovarAsync(token);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemRenovacao);
    }

    [Theory]
    [MemberData(nameof(CasosRelogioAdiantado))]
    public async Task RenovarAsync_RelogioAdiantadoAntesDeEntrar_ValidadeContaDoRelogioDoHost(string sgbd, Limite limite)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        host.Relogio.Agora = host.Relogio.Agora.AddDays(30);
        var entrada = host.Relogio.Agora;
        var (acesso, renovacao) = await EntrarAsync(host, utilizador);
        host.Relogio.Agora = limite == Limite.QuaseExpirado ? entrada.AddDays(14).AddSeconds(-1) : entrada.AddDays(14).AddSeconds(1);

        using var resposta = await host.RenovarAsync(renovacao);

        if (limite == Limite.QuaseExpirado)
        {
            Assert.Equal(200, (int)resposta.StatusCode);
            using var corpo = await HostApi.LerAsync(resposta);
            Assert.NotEqual(acesso, corpo.RootElement.GetProperty("accessToken").GetString());
            Assert.NotEqual(renovacao, corpo.RootElement.GetProperty("refreshToken").GetString());
        }
        else
        {
            await HostApi.ConferirProblemaAsync(resposta, 401, MensagemRenovacao);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RenovarAsync_UtilizadorInactivo_Responde401(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (_, renovacao) = await EntrarAsync(host, utilizador);
        var antes = await host.LerUtilizadorAsync(utilizador.Id);
        Assert.NotNull(antes);

        // Directo na base, sem renovar o carimbo: assim só a verificação do estado activo pode recusar.
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>()
                .Where(u => u.Id == utilizador.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Activo, false), TestContext.Current.CancellationToken);
        }

        using var resposta = await host.RenovarAsync(renovacao);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemRenovacao);
        var depois = await host.LerUtilizadorAsync(utilizador.Id);
        Assert.NotNull(depois);
        Assert.False(depois.Activo);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RenovarAsync_CarimboMudado_Responde401(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (_, renovacao) = await EntrarAsync(host, utilizador);
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var carregado = await gestor.FindByIdAsync(utilizador.Id.ToString());
            Assert.True((await gestor.UpdateSecurityStampAsync(carregado!)).Succeeded);
        }

        using var resposta = await host.RenovarAsync(renovacao);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemRenovacao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RenovarAsync_TokenEmFalta_Responde400(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);

        using var resposta = await host.RenovarAsync(string.Empty);

        await HostApi.ConferirProblemaAsync(resposta, 400, "Indique o token de renovação.");
    }
}

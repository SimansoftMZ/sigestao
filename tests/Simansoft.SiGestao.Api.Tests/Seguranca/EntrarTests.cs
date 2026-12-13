using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class EntrarTests(ContentoresSgbd contentores)
{
    public enum Recusa
    {
        PalavraPasseErrada,
        Inexistente,
        Inactivo,
        SemPalavraPasse,
    }

    public enum Origem
    {
        PeloUserManager,
        PeloContexto,
    }

    public enum Tentativa
    {
        Certa,
        Errada,
    }

    public enum Falta
    {
        EmailVazio,
        PalavraPasseNula,
    }

    public enum EmailImpossivel
    {
        NaoCaracter,
        Nulo,
    }

    private const string MensagemGenerica = "O email ou a palavra-passe estão errados, ou a conta está temporariamente bloqueada.";

    public static IEnumerable<TheoryDataRow<string, Recusa>> CasosRecusa => Sgbds.Com(Recusa.PalavraPasseErrada, Recusa.Inexistente, Recusa.Inactivo, Recusa.SemPalavraPasse);

    public static IEnumerable<TheoryDataRow<string, Origem>> CasosOrigem => Sgbds.Com(Origem.PeloUserManager, Origem.PeloContexto);

    public static IEnumerable<TheoryDataRow<string, Tentativa>> CasosTentativa => Sgbds.Com(Tentativa.Certa, Tentativa.Errada);

    public static IEnumerable<TheoryDataRow<string, Falta>> CasosFalta => Sgbds.Com(Falta.EmailVazio, Falta.PalavraPasseNula);

    public static IEnumerable<TheoryDataRow<string, EmailImpossivel>> CasosEmailImpossivel => Sgbds.Com(EmailImpossivel.NaoCaracter, EmailImpossivel.Nulo);

    [Theory]
    [MemberData(nameof(CasosEmailImpossivel))]
    public async Task EntrarAsync_EmailImpossivelDePesquisar_Responde401ComMensagemGenerica(string sgbd, EmailImpossivel caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var email = caso == EmailImpossivel.NaoCaracter ? "a\uFFFEb@exemplo.mz" : "a\u0000b@exemplo.mz";

        using var resposta = await host.EntrarAsync(email, "palavra-passe-qualquer");

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemGenerica);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarAsync_CredenciaisCertas_DevolveTokensComExpiracaoDeUmaHora(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();

        using var resposta = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.Equal("Bearer", corpo.RootElement.GetProperty("tokenType").GetString());
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("accessToken").GetString()));
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("refreshToken").GetString()));
        Assert.Equal(3600, corpo.RootElement.GetProperty("expiresIn").GetInt64());
        Assert.Equal(0, (await host.LerUtilizadorAsync(utilizador.Id))!.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarAsync_EmailNoutraCapitalizacao_DevolveTokens(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();

        using var resposta = await host.EntrarAsync(utilizador.Email.ToUpperInvariant(), HostApi.PalavraPasseDeTeste);

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosRecusa))]
    public async Task EntrarAsync_CredenciaisRecusadas_Responde401ComMesmaMensagem(string sgbd, Recusa recusa)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (utilizador, email, palavraPasse) = await PrepararAsync(host, recusa);

        using var resposta = await host.EntrarAsync(email, palavraPasse);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemGenerica);
        if (utilizador is not null)
        {
            var lido = (await host.LerUtilizadorAsync(utilizador.Id))!;
            Assert.Null(lido.BloqueadoAte);

            // Só estes dois contam com certeza: o inactivo não chega a conferir a palavra-passe.
            if (recusa == Recusa.PalavraPasseErrada)
            {
                Assert.Equal(1, lido.TentativasFalhadas);
            }
            else if (recusa == Recusa.Inactivo)
            {
                Assert.Equal(0, lido.TentativasFalhadas);
            }
        }
    }

    [Theory]
    [MemberData(nameof(CasosOrigem))]
    public async Task EntrarAsync_CincoFalhas_BloqueiaQuinzeMinutos(string sgbd, Origem origem)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await CriarComPalavraPasseAsync(host, origem);

        for (var i = 0; i < 5; i++)
        {
            using var resposta = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseErrada);
            Assert.Equal(401, (int)resposta.StatusCode);
        }

        var lido = (await host.LerUtilizadorAsync(utilizador.Id))!;
        var agora = DateTime.UtcNow;
        Assert.NotNull(lido.BloqueadoAte);
        Assert.InRange(lido.BloqueadoAte.Value, agora.AddMinutes(14), agora.AddMinutes(16));
        Assert.Equal(0, lido.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarAsync_QuatroFalhasECerta_ZeraTentativas(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();

        for (var i = 0; i < 4; i++)
        {
            using var resposta = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseErrada);
            Assert.Equal(401, (int)resposta.StatusCode);
        }

        using var certa = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste);

        Assert.Equal(200, (int)certa.StatusCode);
        var lido = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(0, lido.TentativasFalhadas);
        Assert.Null(lido.BloqueadoAte);
    }

    [Theory]
    [MemberData(nameof(CasosTentativa))]
    public async Task EntrarAsync_ContaBloqueada_RespondeSempreAMensagemGenerica(string sgbd, Tentativa tentativa)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        for (var i = 0; i < 5; i++)
        {
            using var falha = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseErrada);
        }

        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;
        var certa = tentativa == Tentativa.Certa;

        using var resposta = await host.EntrarAsync(utilizador.Email, certa ? HostApi.PalavraPasseDeTeste : HostApi.PalavraPasseErrada);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemGenerica);
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.NotNull(antes.BloqueadoAte);
        Assert.Equal(antes.BloqueadoAte, depois.BloqueadoAte);
        Assert.Equal(antes.TentativasFalhadas, depois.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarAsync_BloqueioTerminado_EntraComPalavraPasseCerta(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        for (var i = 0; i < 5; i++)
        {
            using var falha = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseErrada);
        }

        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var carregado = await gestor.FindByIdAsync(utilizador.Id.ToString());
            var resultado = await gestor.SetLockoutEndDateAsync(carregado!, DateTimeOffset.UtcNow.AddMinutes(-1));
            Assert.True(resultado.Succeeded);
        }

        using var resposta = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("accessToken").GetString()));
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("refreshToken").GetString()));
    }

    [Theory]
    [MemberData(nameof(CasosFalta))]
    public async Task EntrarAsync_EmailOuPalavraPasseEmFalta_Responde400(string sgbd, Falta falta)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();

        using var resposta = falta == Falta.EmailVazio
            ? await host.EntrarAsync(string.Empty, HostApi.PalavraPasseDeTeste)
            : await host.EntrarAsync(utilizador.Email, null);

        await HostApi.ConferirProblemaAsync(resposta, 400, "Indique o email e a palavra-passe.");
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarERenovar_FluxoCompleto_LogsSemSegredos(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var hash = (await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse!;

        using var errada = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseErrada);
        using var certa = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste);
        using var corpo = await HostApi.LerAsync(certa);
        var acesso = corpo.RootElement.GetProperty("accessToken").GetString()!;
        var renovacao = corpo.RootElement.GetProperty("refreshToken").GetString()!;
        using var renovada = await host.RenovarAsync(renovacao);

        Assert.Equal(200, (int)renovada.StatusCode);
        Assert.NotEmpty(host.Logs.Registos);
        string[] segredos = [HostApi.PalavraPasseDeTeste, HostApi.PalavraPasseErrada, acesso, renovacao, hash];
        foreach (var (mensagem, excepcao) in host.Logs.Registos)
        {
            foreach (var segredo in segredos)
            {
                Assert.DoesNotContain(segredo, mensagem, StringComparison.Ordinal);
                Assert.DoesNotContain(segredo, excepcao?.ToString() ?? string.Empty, StringComparison.Ordinal);
            }
        }
    }

    private static async Task<Utilizador> CriarComPalavraPasseAsync(HostApi host, Origem origem)
    {
        if (origem == Origem.PeloUserManager)
        {
            return await host.CriarUtilizadorAsync();
        }

        var utilizador = await host.GravarUtilizadorAsync();
        await using var ambito = host.Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var carregado = await gestor.FindByIdAsync(utilizador.Id.ToString());
        var resultado = await gestor.AddPasswordAsync(carregado!, HostApi.PalavraPasseDeTeste);
        Assert.True(resultado.Succeeded);
        return utilizador;
    }

    private static async Task<(Utilizador? Utilizador, string Email, string Palavra)> PrepararAsync(HostApi host, Recusa recusa)
    {
        switch (recusa)
        {
            case Recusa.PalavraPasseErrada:
                var errada = await host.CriarUtilizadorAsync();
                return (errada, errada.Email, HostApi.PalavraPasseErrada);
            case Recusa.Inexistente:
                return (null, $"{Guid.NewGuid():N}@exemplo.test", HostApi.PalavraPasseDeTeste);
            case Recusa.Inactivo:
                var inactivo = await host.CriarUtilizadorAsync();
                await host.DesactivarAsync(inactivo.Id);
                return (inactivo, inactivo.Email, HostApi.PalavraPasseDeTeste);
            default:
                var semSenha = await host.GravarUtilizadorAsync();
                return (semSenha, semSenha.Email, HostApi.PalavraPasseDeTeste);
        }
    }
}

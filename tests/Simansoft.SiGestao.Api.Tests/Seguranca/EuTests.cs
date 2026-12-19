using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class EuTests(ContentoresSgbd contentores)
{
    public enum Acessos
    {
        SemAcessos,
        ComAcessos,
    }

    public enum PedidoRecusado
    {
        NovaCom11Caracteres,
        CampoVazio,
    }

    private const string PalavraPasseNova = "palavra-passe-nova-12";
    private const string Rota = "/v1/seguranca/eu";
    private const string RotaPalavraPasse = "/v1/seguranca/eu/palavra-passe";

    public static IEnumerable<TheoryDataRow<string, Acessos>> CasosAcessos => Sgbds.Com(Acessos.SemAcessos, Acessos.ComAcessos);

    public static IEnumerable<TheoryDataRow<string, PedidoRecusado>> CasosPedidoRecusado => Sgbds.Com(PedidoRecusado.NovaCom11Caracteres, PedidoRecusado.CampoVazio);

    private static JsonContent Corpo(string actual, string nova) =>
        JsonContent.Create(new PedidoMudarPalavraPasse(actual, nova), SiGestaoJsonContext.Default.PedidoMudarPalavraPasse);

    [Theory]
    [MemberData(nameof(CasosAcessos))]
    public async Task ObterEuAsync_PorUtilizador_DevolveDadosEEmpresas(string sgbd, Acessos acessos)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var comAcessos = acessos == Acessos.ComAcessos;
        var utilizador = await host.CriarUtilizadorAsync(administradorInstalacao: comAcessos);
        Guid empresaAlfa = default;
        Guid empresaBeta = default;
        string perfilBeta = string.Empty;
        if (comAcessos)
        {
            // A Beta cria-se primeiro, para a ordem pelo nome não coincidir com a ordem de criação.
            var outro = await host.CriarUtilizadorAsync();
            empresaBeta = await host.CriarEmpresaAsync(outro.Id, $"Beta {Guid.NewGuid():N}");
            perfilBeta = (await host.DarAcessoAsync(empresaBeta, outro.Id, utilizador.Id, "Teste.Ler")).Nome;
            empresaAlfa = await host.CriarEmpresaAsync(utilizador.Id, $"Alfa {Guid.NewGuid():N}");
        }
        else
        {
            await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        }

        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        var eu = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEu)!;
        Assert.Equal(utilizador.Id, eu.Id);
        Assert.Equal(utilizador.Nome, eu.Nome);
        Assert.Equal(utilizador.Email, eu.Email);
        Assert.Equal(comAcessos, eu.AdministradorInstalacao);
        Assert.Equal(!comAcessos, eu.MudarPalavraPasse);
        if (!comAcessos)
        {
            Assert.Empty(eu.Empresas);
            return;
        }

        Assert.Equal(2, eu.Empresas.Count);
        Assert.Equal(empresaAlfa, eu.Empresas[0].Id);
        Assert.StartsWith("Alfa ", eu.Empresas[0].Nome, StringComparison.Ordinal);
        Assert.Equal("Administrador", eu.Empresas[0].Perfil);
        Assert.True(eu.Empresas[0].Administrador);
        Assert.Equal(empresaBeta, eu.Empresas[1].Id);
        Assert.StartsWith("Beta ", eu.Empresas[1].Nome, StringComparison.Ordinal);
        Assert.Equal(perfilBeta, eu.Empresas[1].Perfil);
        Assert.False(eu.Empresas[1].Administrador);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasseAsync_Valida_DevolveTokensNovosETerminaOutrasSessoes(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acessoA, _) = await host.ObterTokensAsync(utilizador);
        var (acessoB, renovacaoB) = await host.ObterTokensAsync(utilizador);

        using var mudanca = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acessoA, corpo: Corpo(HostApi.PalavraPasseDeTeste, PalavraPasseNova));

        Assert.Equal(200, (int)mudanca.StatusCode);
        using var tokens = await HostApi.LerAsync(mudanca);
        var acessoNovo = tokens.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("refreshToken").GetString()));

        using var euNovo = await host.PedidoAsync(HttpMethod.Get, Rota, acessoNovo);
        using var euNovoCorpo = await HostApi.LerAsync(euNovo);
        Assert.Equal(200, (int)euNovo.StatusCode);
        Assert.False(euNovoCorpo.RootElement.GetProperty("mudarPalavraPasse").GetBoolean());
        using var autenticado = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", acessoNovo);
        Assert.Equal(200, (int)autenticado.StatusCode);

        using var antigoA = await host.PedidoAsync(HttpMethod.Get, Rota, acessoA);
        using var antigoB = await host.PedidoAsync(HttpMethod.Get, Rota, acessoB);
        using var renovarB = await host.RenovarAsync(renovacaoB);
        await HostApi.ConferirProblemaAsync(antigoA, 401, "A sessão terminou. Entre de novo.");
        await HostApi.ConferirProblemaAsync(antigoB, 401, "A sessão terminou. Entre de novo.");
        await HostApi.ConferirProblemaAsync(renovarB, 401, "A sessão terminou. Entre de novo.");

        using var entrarNova = await host.EntrarAsync(utilizador.Email, PalavraPasseNova);
        using var entrarAntiga = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste);
        Assert.Equal(200, (int)entrarNova.StatusCode);
        Assert.Equal(401, (int)entrarAntiga.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasseAsync_Valida_TokenNovoTemMomentoEntrada(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        using var mudanca = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: Corpo(HostApi.PalavraPasseDeTeste, PalavraPasseNova));
        Assert.Equal(200, (int)mudanca.StatusCode);
        using var tokens = await HostApi.LerAsync(mudanca);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/sessao-recente", tokens.RootElement.GetProperty("accessToken").GetString()!);

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasseAsync_ActualErrada_Responde400ENaoMuda(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: Corpo(HostApi.PalavraPasseErrada, PalavraPasseNova));

        await HostApi.ConferirProblemaAsync(resposta, 400, "A palavra-passe actual está errada.");
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(antes.HashPalavraPasse, depois.HashPalavraPasse);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
        Assert.True(depois.MudarPalavraPasse);
        Assert.Equal(1, depois.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasseAsync_CincoActuaisErradas_BloqueiaSemConferir(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;
        for (var i = 0; i < 5; i++)
        {
            using var errada = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: Corpo(HostApi.PalavraPasseErrada, PalavraPasseNova));
            await HostApi.ConferirProblemaAsync(errada, 400, "A palavra-passe actual está errada.");
        }

        Assert.NotNull((await host.LerUtilizadorAsync(utilizador.Id))!.BloqueadoAte);

        using var certa = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: Corpo(HostApi.PalavraPasseDeTeste, PalavraPasseNova));

        await HostApi.ConferirProblemaAsync(certa, 400, "A conta está temporariamente bloqueada por excesso de tentativas falhadas. Tente de novo mais tarde.");
        Assert.Equal(antes.HashPalavraPasse, (await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ObterEuAsync_ComOutroTipoDeClaimDoIdentificador_Responde200(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            servicos => servicos.PostConfigure<IdentityOptions>(o => o.ClaimsIdentity.UserIdClaimType = "sub"));
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        var eu = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEu)!;
        Assert.Equal(utilizador.Id, eu.Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasseAsync_NovaIgualAActual_Responde400ENaoMuda(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: Corpo(HostApi.PalavraPasseDeTeste, HostApi.PalavraPasseDeTeste));

        await HostApi.ConferirProblemaAsync(resposta, 400, "A palavra-passe nova tem de ser diferente da actual.");
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(antes.HashPalavraPasse, depois.HashPalavraPasse);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
        Assert.True(depois.MudarPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasseAsync_DepoisDeFalhas_RepoeTentativasFalhadas(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        for (var i = 0; i < 4; i++)
        {
            using var errada = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: Corpo(HostApi.PalavraPasseErrada, PalavraPasseNova));
            await HostApi.ConferirProblemaAsync(errada, 400, "A palavra-passe actual está errada.");
        }

        Assert.Equal(4, (await host.LerUtilizadorAsync(utilizador.Id))!.TentativasFalhadas);

        using var valida = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: Corpo(HostApi.PalavraPasseDeTeste, PalavraPasseNova));

        Assert.Equal(200, (int)valida.StatusCode);
        Assert.Equal(0, (await host.LerUtilizadorAsync(utilizador.Id))!.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasseAsync_NovaRecusadaComHashAntigo_NaoMudaHashNemCarimbo(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        await host.GravarHashAntigoAsync(utilizador.Id);
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: Corpo(HostApi.PalavraPasseDeTeste, "12345678901"));

        Assert.Equal(400, (int)resposta.StatusCode);
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(antes.HashPalavraPasse, depois.HashPalavraPasse);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(CasosPedidoRecusado))]
    public async Task MudarPalavraPasseAsync_PedidoInvalido_Responde400EmPortugues(string sgbd, PedidoRecusado caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var curta = caso == PedidoRecusado.NovaCom11Caracteres;
        var corpo = curta ? Corpo(HostApi.PalavraPasseDeTeste, "12345678901") : Corpo(string.Empty, PalavraPasseNova);
        string esperado;
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            esperado = curta
                ? ambito.ServiceProvider.GetRequiredService<IdentityErrorDescriber>().PasswordTooShort(12).Description
                : "Indique a palavra-passe actual e a nova.";
        }

        using var resposta = await host.PedidoAsync(HttpMethod.Post, RotaPalavraPasse, acesso, corpo: corpo);

        await HostApi.ConferirProblemaAsync(resposta, 400, esperado);
    }
}

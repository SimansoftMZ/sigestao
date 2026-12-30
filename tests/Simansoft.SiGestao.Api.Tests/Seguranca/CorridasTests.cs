using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

/// <summary>Ramos de falha das rotas do administrador da instalação, provocados de forma determinística por um interceptor.</summary>
public class CorridasTests(ContentoresSgbd contentores)
{
    private const string PalavraPasseTemporaria = "palavra-passe-temporaria-1";

    private static async Task<HostApi> CriarAsync(ContentoresSgbd contentores, string sgbd, AntesDeGravar interceptor) =>
        await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(interceptor));

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarEmpresa_RivalGravadoAntesDaGravacao_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        interceptor.Armar<Empresa>(EntityState.Added, async _ =>
        {
            // Passa a leitura prévia; o rival entra por outra ligação mesmo antes do INSERT desta.
            await using var ambito = host.Servicos.CreateAsyncScope();
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            contexto.Add(new Empresa("Rival", "PT", numeroFiscal, "Africa/Maputo"));
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        using var resposta = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/empresas", acesso, corpo: HostApi.CorpoCriarEmpresa("Empresa", "PT", numeroFiscal, "Africa/Maputo", administrador.Id));

        await HostApi.ConferirProblemaAsync(resposta, 409, "Já existe uma empresa com este número fiscal neste país.");
        Assert.Equal("Rival", Assert.Single(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant())).Nome);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarEmpresa_ArgumentExceptionDeOutroParametro_Sobe(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        interceptor.Armar<Perfil>(EntityState.Added, _ => throw new ArgumentException("Falha simulada pelo teste.", nameof(sgbd)));

        // Só o «utilizadorId» é um 404; outra ArgumentException é um defeito e sobe (num host real seria um 500).
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/empresas", acesso, corpo: HostApi.CorpoCriarEmpresa("Empresa", "PT", numeroFiscal, "Africa/Maputo", administrador.Id)));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarUtilizador_RivalGravadoAntesDaGravacao_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var email = $"{Guid.NewGuid():N}@exemplo.test";
        interceptor.Armar<Utilizador>(EntityState.Added, async _ =>
        {
            await using var ambito = host.Servicos.CreateAsyncScope();
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            contexto.Add(new Utilizador("Rival", email));
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        using var resposta = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/utilizadores", acesso, corpo: HostApi.CorpoCriarUtilizador("Ana", email, PalavraPasseTemporaria));

        await HostApi.ConferirProblemaAsync(resposta, 409, "Já existe um utilizador com este email.");
        Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RedefinirPalavraPasse_VersaoAlteradaEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var antes = (await host.LerUtilizadorAsync(alvo.Id))!;
        interceptor.Armar<Utilizador>(EntityState.Modified, async _ =>
        {
            // Entre a leitura e a gravação, outro contexto muda a versão do utilizador.
            await using var ambito = host.Servicos.CreateAsyncScope();
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>()
                .Where(u => u.Id == alvo.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Versao, u => u.Versao + 1), TestContext.Current.CancellationToken);
        });

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{alvo.Id}/palavra-passe", acesso, corpo: HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        await HostApi.ConferirProblemaAsync(resposta, 409, "O utilizador foi alterado entretanto; leia-o de novo.");
        Assert.Equal(antes.HashPalavraPasse, (await host.LerUtilizadorAsync(alvo.Id))!.HashPalavraPasse);
        Assert.Empty(await host.LerRegistosAsync(r => r.Accao == "Seguranca.PalavraPasseRedefinida" && r.AfectadoId == alvo.Id));

        using var repeticao = await host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{alvo.Id}/palavra-passe", acesso, corpo: HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        Assert.Equal(200, (int)repeticao.StatusCode);
        Assert.Single(await host.LerRegistosAsync(r => r.Accao == "Seguranca.PalavraPasseRedefinida" && r.AfectadoId == alvo.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizador_InvalidOperationExceptionDeOutraOrigem_Sobe(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var versao = (await host.LerUtilizadorAsync(alvo.Id))!.Versao;
        interceptor.Armar<Utilizador>(EntityState.Modified, _ => throw new InvalidOperationException("Falha simulada pelo teste."));

        // Só as recusas do GestorAcessos são 409; outra InvalidOperationException sobe (num host real seria um 500).
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{alvo.Id}", acesso, corpo: HostApi.CorpoAlterarUtilizador("Novo nome", true, false, versao)));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizador_ArgumentExceptionDeOutroParametro_Sobe(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var versao = (await host.LerUtilizadorAsync(alvo.Id))!.Versao;
        interceptor.Armar<Utilizador>(EntityState.Modified, _ => throw new ArgumentException("Falha simulada pelo teste.", nameof(sgbd)));

        // Só o «utilizadorId» é um 404 e o «nome» um 400; outra ArgumentException é um defeito e sobe (num host real seria um 500).
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{alvo.Id}", acesso, corpo: HostApi.CorpoAlterarUtilizador("Novo nome", true, false, versao)));
    }
}

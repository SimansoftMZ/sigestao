using System.Net.Http.Json;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

using Simansoft.SiGestao.Api.Contracts;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class PedidoTests(ContentoresSgbd contentores)
{
    public enum Invalidacao
    {
        CarimboMudado,
        Desactivado,
        Inexistente,
    }

    public enum Sessao
    {
        SemToken,
        TokenInvalido,
        TokenExpirado,
    }

    public enum Valor
    {
        NaoGuid,
        DoisValores,
        Vazio,
    }

    public enum Exigencia
    {
        ExigeEmpresa,
        ExigePermissao,
    }

    public enum OutroEsquema
    {
        SoOutroEsquema,
        BearerEOutroEsquema,
        SoBearer,
    }

    public enum SemAcesso
    {
        OutraEmpresa,
        Inexistente,
        GuidVazio,
    }

    public enum PerfilDoUtilizador
    {
        SemPermissao,
        ComPermissao,
        Administrador,
    }

    public enum Marca
    {
        SemMarca,
        ComMarca,
    }

    public enum Recusa401
    {
        SessaoTerminada,
        EntrarErrado,
        RenovarInvalido,
    }

    public enum Caso
    {
        Anonimo,
        SemEmpresa,
        ComEmpresa,
    }

    private const string MensagemSessao = "A sessão terminou. Entre de novo.";
    private const string MensagemSemSessao = "É preciso entrar para usar este recurso.";
    private const string MensagemEmpresaInvalida = "O cabeçalho X-Empresa tem de ter um só identificador de empresa (GUID).";
    private const string MensagemSemAcesso = "Não tem acesso a esta empresa.";

    public static IEnumerable<TheoryDataRow<string, Invalidacao>> CasosInvalidacao => Sgbds.Com(Invalidacao.CarimboMudado, Invalidacao.Desactivado, Invalidacao.Inexistente);

    public static IEnumerable<TheoryDataRow<string, Sessao>> CasosSessao => Sgbds.Com(Sessao.SemToken, Sessao.TokenInvalido, Sessao.TokenExpirado);

    public static IEnumerable<TheoryDataRow<string, Valor>> CasosValor => Sgbds.Com(Valor.NaoGuid, Valor.DoisValores, Valor.Vazio);

    public static IEnumerable<TheoryDataRow<string, Exigencia>> CasosExigencia => Sgbds.Com(Exigencia.ExigeEmpresa, Exigencia.ExigePermissao);

    public static IEnumerable<TheoryDataRow<string, OutroEsquema>> CasosOutroEsquema => Sgbds.Com(OutroEsquema.SoOutroEsquema, OutroEsquema.BearerEOutroEsquema, OutroEsquema.SoBearer);

    public static IEnumerable<TheoryDataRow<string, SemAcesso>> CasosSemAcesso => Sgbds.Com(SemAcesso.OutraEmpresa, SemAcesso.Inexistente, SemAcesso.GuidVazio);

    public static IEnumerable<TheoryDataRow<string, PerfilDoUtilizador>> CasosPerfil => Sgbds.Com(PerfilDoUtilizador.SemPermissao, PerfilDoUtilizador.ComPermissao, PerfilDoUtilizador.Administrador);

    public static IEnumerable<TheoryDataRow<string, Marca>> CasosMarca => Sgbds.Com(Marca.SemMarca, Marca.ComMarca);

    public static IEnumerable<TheoryDataRow<string, Caso>> CasosQueries => Sgbds.Com(Caso.Anonimo, Caso.SemEmpresa, Caso.ComEmpresa);

    public static IEnumerable<TheoryDataRow<string, Recusa401>> CasosRecusa401 => Sgbds.Com(Recusa401.SessaoTerminada, Recusa401.EntrarErrado, Recusa401.RenovarInvalido);

    [Theory]
    [MemberData(nameof(CasosRecusa401))]
    public async Task Resposta401_PorCaso_LevaWwwAuthenticateBearer(string sgbd, Recusa401 caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        string? tokenAntigo = null;
        if (caso == Recusa401.SessaoTerminada)
        {
            // Token válido de um utilizador cujo carimbo muda: a sessão terminou, não é um token qualquer.
            var utilizador = await host.CriarUtilizadorAsync();
            (tokenAntigo, _) = await host.ObterTokensAsync(utilizador);
            await using var ambito = host.Servicos.CreateAsyncScope();
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var carregado = await gestor.FindByIdAsync(utilizador.Id.ToString());
            Assert.True((await gestor.UpdateSecurityStampAsync(carregado!)).Succeeded);
        }

        using var resposta = caso switch
        {
            Recusa401.SessaoTerminada => await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", tokenAntigo),
            Recusa401.EntrarErrado => await host.EntrarAsync("ninguem@exemplo.test", HostApi.PalavraPasseErrada),
            _ => await host.RenovarAsync("token-de-renovacao-invalido"),
        };

        Assert.Equal(401, (int)resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        var desafio = Assert.Single(resposta.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", desafio.Scheme);
    }

    [Theory]
    [MemberData(nameof(CasosInvalidacao))]
    public async Task Pedido_UtilizadorInvalidado_Responde401NoPedidoSeguinte(string sgbd, Invalidacao invalidacao)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        using (var antes = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso))
        {
            Assert.Equal(200, (int)antes.StatusCode);
        }

        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var ct = TestContext.Current.CancellationToken;
            if (invalidacao == Invalidacao.CarimboMudado)
            {
                var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
                var carregado = await gestor.FindByIdAsync(utilizador.Id.ToString());
                Assert.True((await gestor.UpdateSecurityStampAsync(carregado!)).Succeeded);
            }
            else
            {
                if (invalidacao == Invalidacao.Desactivado)
                {
                    // Directo na base, sem mexer no carimbo: só a verificação do estado activo pode recusar.
                    await host.AlterarNaBaseAsync<Utilizador>(utilizador.Id, u => u.Property(x => x.Activo).CurrentValue = false);
                }
                else
                {
                    var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
                    contexto.Remove(await contexto.Set<Utilizador>().AsTracking().SingleAsync(u => u.Id == utilizador.Id, ct));
                    await contexto.SaveChangesAsync(ct);
                }
            }
        }

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemSessao);
    }

    [Theory]
    [MemberData(nameof(CasosSessao))]
    public async Task Pedido_SemSessao_Responde401EmProblemDetails(string sgbd, Sessao sessao)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        string? token = null;
        if (sessao == Sessao.TokenInvalido)
        {
            token = "token-que-nao-e-de-ninguem";
        }
        else if (sessao == Sessao.TokenExpirado)
        {
            var utilizador = await host.CriarUtilizadorAsync();
            (token, _) = await host.ObterTokensAsync(utilizador);
            host.Relogio.Agora = DateTimeOffset.UtcNow.AddHours(1).AddSeconds(1);
        }

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", token);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemSemSessao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Pedido_PalavraPasseTemporaria_SoPassamAsRotasDoEu(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(utilizador.Id);
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        using var autenticado = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", acesso);
        using var comEmpresa = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/empresa", acesso, empresa.ToString());

        Assert.Equal(200, (int)eu.StatusCode);
        await HostApi.ConferirProblemaAsync(autenticado, 403, "Tem de mudar a palavra-passe antes de continuar.");
        await HostApi.ConferirProblemaAsync(comEmpresa, 403, "Tem de mudar a palavra-passe antes de continuar.");
    }

    [Theory]
    [MemberData(nameof(CasosValor))]
    public async Task XEmpresa_ValorInvalido_Responde400(string sgbd, Valor valor)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        if (valor == Valor.Vazio)
        {
            // O HttpClient não envia cabeçalhos vazios: este caso vai directo ao servidor.
            var contexto = await host.PedidoComEmpresaVaziaAsync("/v1/teste/autenticado", acesso);
            await HostApi.ConferirProblemaAsync(contexto, 400, MensagemEmpresaInvalida);
            return;
        }

        var cabecalho = valor == Valor.NaoGuid
            ? new StringValues("nao-e-um-guid")
            : new StringValues([Guid.NewGuid().ToString(), Guid.NewGuid().ToString()]);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", acesso, cabecalho);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemEmpresaInvalida);
    }

    [Theory]
    [MemberData(nameof(CasosExigencia))]
    public async Task XEmpresa_EmFalta_Responde400(string sgbd, Exigencia exigencia)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var rota = exigencia == Exigencia.ExigeEmpresa ? "/v1/teste/empresa" : "/v1/teste/permissao";

        using var resposta = await host.PedidoAsync(HttpMethod.Get, rota, acesso);

        await HostApi.ConferirProblemaAsync(resposta, 400, "Indique a empresa no cabeçalho X-Empresa.");
    }

    [Theory]
    [MemberData(nameof(CasosSemAcesso))]
    public async Task XEmpresa_SemAcesso_Responde403ComAMesmaMensagem(string sgbd, SemAcesso caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var empresa = caso switch
        {
            SemAcesso.OutraEmpresa => await host.CriarEmpresaAsync((await host.CriarUtilizadorAsync()).Id),
            SemAcesso.Inexistente => Guid.NewGuid(),
            _ => Guid.Empty,
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", acesso, empresa.ToString());

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSemAcesso);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task XEmpresa_ComAcesso_DefineEmpresaActual(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/empresa", acesso, empresa.ToString());

        Assert.Equal(200, (int)resposta.StatusCode);
        Assert.Equal(empresa.ToString(), await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task XEmpresa_PedidoAnonimo_Ignorado(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        using var corpo = JsonContent.Create(new PedidoEntrar(utilizador.Email, HostApi.PalavraPasseDeTeste), SiGestaoJsonContext.Default.PedidoEntrar);

        using var entrar = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/autenticacao/entrar", empresa: "lixo", corpo: corpo);
        using var semToken = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", empresa: "lixo");

        Assert.Equal(200, (int)entrar.StatusCode);
        await HostApi.ConferirProblemaAsync(semToken, 401, MensagemSemSessao);
    }

    [Theory]
    [MemberData(nameof(CasosPerfil))]
    public async Task ExigePermissao_PorPerfil_RespondeConformeAPermissao(string sgbd, PerfilDoUtilizador perfil)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        Guid empresa;
        if (perfil == PerfilDoUtilizador.Administrador)
        {
            empresa = await host.CriarEmpresaAsync(utilizador.Id);
        }
        else
        {
            var administrador = await host.CriarUtilizadorAsync();
            empresa = await host.CriarEmpresaAsync(administrador.Id);
            await host.DarAcessoAsync(empresa, administrador.Id, utilizador.Id, perfil == PerfilDoUtilizador.ComPermissao ? ["Teste.Ler"] : []);
        }

        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/permissao", acesso, empresa.ToString());

        if (perfil == PerfilDoUtilizador.SemPermissao)
        {
            await HostApi.ConferirProblemaAsync(resposta, 403, "O seu perfil nesta empresa não tem a permissão «Teste.Ler».");
        }
        else
        {
            // O Administrador não tem linhas de Teste.Ler: passa por ser Administrador.
            Assert.Equal(200, (int)resposta.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Autorizacao_PoliticaRecusada_Responde403EmProblemDetails(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/politica-recusada", acesso);

        await HostApi.ConferirProblemaAsync(resposta, 403, "Não tem permissão para este pedido.");
    }

    [Theory]
    [MemberData(nameof(CasosMarca))]
    public async Task ExigeAdministradorInstalacao_PorMarca_Responde403Ou200(string sgbd, Marca marca)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync(administradorInstalacao: marca == Marca.ComMarca);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/instalacao", acesso);

        if (marca == Marca.ComMarca)
        {
            Assert.Equal(200, (int)resposta.StatusCode);
        }
        else
        {
            await HostApi.ConferirProblemaAsync(resposta, 403, "Só um administrador da instalação pode fazer este pedido.");
        }
    }

    [Theory]
    [MemberData(nameof(CasosQueries))]
    public async Task Pedido_PorCaso_FazAsQueriesEsperadasAntesDoEndpoint(string sgbd, Caso caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        host.Comandos.Zerar();

        using var resposta = caso switch
        {
            Caso.Anonimo => await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado"),
            Caso.SemEmpresa => await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", acesso),
            _ => await host.PedidoAsync(HttpMethod.Get, "/v1/teste/empresa", acesso, empresa.ToString()),
        };

        Assert.Equal(caso == Caso.Anonimo ? 401 : 200, (int)resposta.StatusCode);
        Assert.Equal(caso switch { Caso.Anonimo => 0, Caso.SemEmpresa => 1, _ => 2 }, host.Comandos.Total);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Exigencia_ForaDoGrupoV1_ExigeAutenticacao(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/teste-fora");

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemSemSessao);
    }

    [Theory]
    [MemberData(nameof(CasosOutroEsquema))]
    public async Task Exigencia_PoliticaComOutroEsquema_LancaInvalidOperationException(string sgbd, OutroEsquema caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        string? acesso = null;
        if (caso != OutroEsquema.SoOutroEsquema)
        {
            var utilizador = await host.CriarUtilizadorAsync();
            (acesso, _) = await host.ObterTokensAsync(utilizador);
        }

        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/v1/teste/outro-esquema");
        if (acesso is not null)
        {
            pedido.Headers.Authorization = new("Bearer", acesso);
        }

        if (caso != OutroEsquema.SoBearer)
        {
            pedido.Headers.Add(EsquemaTeste.Cabecalho, "1");
        }

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => host.Cliente.SendAsync(pedido, TestContext.Current.CancellationToken));

        Assert.Contains("só o esquema bearer do siGestão é aceite", excepcao.Message);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Exigencia_SemTokenNumEndpointSemOutroEsquema_Responde401(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/permissao");

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemSemSessao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Exigencia_PoliticaPorOmissaoPersonalizada_Responde403(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            servicos => servicos.PostConfigure<AuthorizationOptions>(o =>
                o.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim("claim-que-o-token-nao-tem").Build()));
        var utilizador = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/permissao", acesso, empresa.ToString());

        await HostApi.ConferirProblemaAsync(resposta, 403, "Não tem permissão para este pedido.");
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RotaInexistente_PalavraPasseTemporaria_Responde403(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/rota-que-nao-existe", acesso);

        await HostApi.ConferirProblemaAsync(resposta, 403, "Tem de mudar a palavra-passe antes de continuar.");
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RotaInexistente_ComToken_Responde404(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/rota-que-nao-existe", acesso);

        Assert.Equal(404, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Exigencia_OutroEsquemaPorOmissao_LancaInvalidOperationException(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            servicos => servicos.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = EsquemaTeste.Nome;
                o.DefaultAuthenticateScheme = EsquemaTeste.Nome;
            }));
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => host.PedidoAsync(HttpMethod.Get, "/v1/teste/permissao", acesso));

        Assert.Contains("o esquema de autenticação por omissão não é o bearer do siGestão", excepcao.Message);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemExigencias_OutroEsquemaPorOmissao_LancaInvalidOperationException(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            servicos => servicos.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = EsquemaTeste.Nome;
                o.DefaultAuthenticateScheme = EsquemaTeste.Nome;
            }));

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado"));

        Assert.Contains("o esquema de autenticação por omissão não é o bearer do siGestão", excepcao.Message);
    }
}

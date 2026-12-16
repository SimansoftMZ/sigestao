using System.Text;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class AcessosTests(ContentoresSgbd contentores)
{
    public enum Operacao
    {
        Listar,
        Dar,
        Mudar,
        Retirar,
        Redefinir,
    }

    public enum Capitalizacao
    {
        MesmaCapitalizacao,
        OutraCapitalizacao,
    }

    public enum CasoDar
    {
        EmailNulo,
        EmailDesconhecido,
        EmailComNulo,
        PerfilInexistente,
        PerfilDeOutraEmpresa,
        JaTemAcesso,
    }

    public enum CasoMudar
    {
        Inexistente,
        OutraEmpresa,
        PerfilInexistente,
        VersaoAntiga,
        UltimoAdministrador,
    }

    public enum CasoRetirar
    {
        Inexistente,
        OutraEmpresa,
        UltimoAdministrador,
    }

    public enum Escalada
    {
        DarAdministrador,
        DarPerfilComOutraPermissao,
        MudarParaAdministrador,
        MudarOProprioParaAdministrador,
        MudarAcessoDeAdministrador,
        RetirarAdministrador,
    }

    public enum Cabe
    {
        Dar,
        Mudar,
        Retirar,
    }

    public enum Excepcao
    {
        InvalidOperation,
        UnauthorizedAccess,
    }

    public enum SemCampo
    {
        DarSemPerfil,
        MudarSemPerfil,
        MudarSemVersao,
    }

    private const string Rota = "/v1/seguranca/acessos";
    private const string MensagemNaoCabe = "O perfil não cabe nas suas permissões.";
    private const string MensagemAcessoInexistente = "O acesso não existe.";
    private const string MensagemPerfilInexistente = "O perfil não existe.";
    private const string MensagemSemUtilizador = "Não existe um utilizador com este email.";
    private const string MensagemJaTemAcesso = "O utilizador já tem acesso a esta empresa.";
    private const string MensagemVersao = "O acesso foi alterado entretanto; leia-o de novo.";
    private const string MensagemUltimoAdministrador = "A empresa tem de ficar com pelo menos um acesso com o perfil Administrador.";
    private const string MensagemCorpoIlegivel = "O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros.";
    private const string MensagemFalhaSimulada = "Falha simulada pelo teste.";

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosOperacao =>
        Sgbds.Com(Operacao.Listar, Operacao.Dar, Operacao.Mudar, Operacao.Retirar, Operacao.Redefinir);

    public static IEnumerable<TheoryDataRow<string, Capitalizacao>> CasosCapitalizacao => Sgbds.Com(Capitalizacao.MesmaCapitalizacao, Capitalizacao.OutraCapitalizacao);

    public static IEnumerable<TheoryDataRow<string, CasoDar>> CasosDar =>
        Sgbds.Com(CasoDar.EmailNulo, CasoDar.EmailDesconhecido, CasoDar.EmailComNulo, CasoDar.PerfilInexistente, CasoDar.PerfilDeOutraEmpresa, CasoDar.JaTemAcesso);

    public static IEnumerable<TheoryDataRow<string, CasoMudar>> CasosMudar =>
        Sgbds.Com(CasoMudar.Inexistente, CasoMudar.OutraEmpresa, CasoMudar.PerfilInexistente, CasoMudar.VersaoAntiga, CasoMudar.UltimoAdministrador);

    public static IEnumerable<TheoryDataRow<string, CasoRetirar>> CasosRetirar =>
        Sgbds.Com(CasoRetirar.Inexistente, CasoRetirar.OutraEmpresa, CasoRetirar.UltimoAdministrador);

    public static IEnumerable<TheoryDataRow<string, Escalada>> CasosEscalada =>
        Sgbds.Com(
            Escalada.DarAdministrador,
            Escalada.DarPerfilComOutraPermissao,
            Escalada.MudarParaAdministrador,
            Escalada.MudarOProprioParaAdministrador,
            Escalada.MudarAcessoDeAdministrador,
            Escalada.RetirarAdministrador);

    public static IEnumerable<TheoryDataRow<string, Cabe>> CasosCabe => Sgbds.Com(Cabe.Dar, Cabe.Mudar, Cabe.Retirar);

    public static IEnumerable<TheoryDataRow<string, Excepcao>> CasosExcepcao => Sgbds.Com(Excepcao.InvalidOperation, Excepcao.UnauthorizedAccess);

    public static IEnumerable<TheoryDataRow<string, SemCampo>> CasosSemCampo => Sgbds.Com(SemCampo.DarSemPerfil, SemCampo.MudarSemPerfil, SemCampo.MudarSemVersao);

    /// <summary>Empresa com o Administrador A, o utilizador I com o perfil «IT» (<c>Acessos.Gerir</c> e <c>Utilizadores.RedefinirPalavraPasse</c>) e o utilizador C com o perfil «Consulta» (sem permissões).</summary>
    internal sealed record Cenario(
        Guid Empresa,
        Utilizador Administrador,
        string TokenAdministrador,
        Utilizador It,
        string TokenIt,
        Perfil PerfilIt,
        Utilizador Consulta,
        Perfil PerfilConsulta);

    internal static async Task<Cenario> PrepararAsync(HostApi host)
    {
        var administrador = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(administrador.Id);
        var it = await host.CriarUtilizadorAsync();
        var perfilIt = await host.DarAcessoAsync(empresa, administrador.Id, it.Id, "Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse");
        var consulta = await host.CriarUtilizadorAsync();
        var perfilConsulta = await host.DarAcessoAsync(empresa, administrador.Id, consulta.Id);
        var (tokenAdministrador, _) = await host.ObterTokensAsync(administrador);
        var (tokenIt, _) = await host.ObterTokensAsync(it);
        return new(empresa, administrador, tokenAdministrador, it, tokenIt, perfilIt, consulta, perfilConsulta);
    }

    private static async Task<RespostaAcesso> LerRespostaAsync(HttpResponseMessage resposta) =>
        JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaAcesso)!;

    private static async Task<HostApi> CriarAsync(ContentoresSgbd contentores, string sgbd, AntesDeGravar interceptor) =>
        await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(interceptor));

    private static async Task RenomearAsync(HostApi host, Guid utilizadorId, string nome)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>()
            .Where(u => u.Id == utilizadorId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Nome, nome), TestContext.Current.CancellationToken);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ListarAcessos_ComAcessosGerir_DevolveUtilizadoresComPerfil(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        await RenomearAsync(host, c.Consulta.Id, "Ana");
        await RenomearAsync(host, c.Administrador.Id, "Bruno");
        await RenomearAsync(host, c.It.Id, "Carlos");
        var outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
        var deOutra = await host.CriarUtilizadorAsync();
        await RenomearAsync(host, deOutra.Id, "Aaa");
        await host.DarAcessoAsync(outraEmpresa, c.Administrador.Id, deOutra.Id);
        var perfilAdministrador = await host.PerfilAdministradorAsync(c.Empresa);

        // O autor é o «IT»: o Administrador não cabe nas suas permissões e a lista mostra-o na mesma.
        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, c.TokenIt, c.Empresa.ToString());

        Assert.Equal(200, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var lista = JsonSerializer.Deserialize(texto, SiGestaoJsonContext.Default.IReadOnlyListRespostaAcesso)!;
        using var documento = JsonDocument.Parse(texto);
        Assert.All(documento.RootElement.EnumerateArray(), e => Assert.Equal(8, e.EnumerateObject().Count()));
        Assert.Equal(["Ana", "Bruno", "Carlos"], lista.Select(a => a.Nome));
        Assert.Equal([c.Consulta.Id, c.Administrador.Id, c.It.Id], lista.Select(a => a.UtilizadorId));
        Assert.Equal([c.Consulta.Email, c.Administrador.Email, c.It.Email], lista.Select(a => a.Email));
        Assert.Equal([c.PerfilConsulta.Id, perfilAdministrador.Id, c.PerfilIt.Id], lista.Select(a => a.PerfilId));
        Assert.Equal([c.PerfilConsulta.Nome, "Administrador", c.PerfilIt.Nome], lista.Select(a => a.Perfil));
        Assert.Equal([false, true, false], lista.Select(a => a.Administrador));
        var acessos = await host.LerAcessosAsync(c.Empresa);
        Assert.Equal(3, acessos.Count);
        foreach (var r in lista)
        {
            Assert.Contains(acessos, a => a.Id == r.Id && a.UtilizadorId == r.UtilizadorId && a.PerfilId == r.PerfilId && a.Versao == r.Versao);
        }
    }

    [Theory]
    [MemberData(nameof(CasosOperacao))]
    public async Task Acessos_SemPermissao_Responde403(string sgbd, Operacao operacao)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var (tokenConsulta, _) = await host.ObterTokensAsync(c.Consulta);
        var acessoIt = await host.LerAcessoAsync(c.Empresa, c.It.Id);
        var antes = await host.InstantaneoDosAcessosAsync(c.Empresa);
        var hashAntes = (await host.LerUtilizadorAsync(c.It.Id))!.HashPalavraPasse;
        var (verbo, rota, corpo, permissao) = operacao switch
        {
            Operacao.Listar => (HttpMethod.Get, Rota, (JsonContent?)null, "Acessos.Gerir"),
            Operacao.Dar => (HttpMethod.Post, Rota, HostApi.CorpoDarAcesso(c.It.Email, c.PerfilConsulta.Id), "Acessos.Gerir"),
            Operacao.Mudar => (HttpMethod.Put, $"{Rota}/{acessoIt.Id}", HostApi.CorpoMudarAcesso(c.PerfilConsulta.Id, acessoIt.Versao), "Acessos.Gerir"),
            Operacao.Retirar => (HttpMethod.Delete, $"{Rota}/{acessoIt.Id}", null, "Acessos.Gerir"),
            _ => (HttpMethod.Put, $"{Rota}/{acessoIt.Id}/palavra-passe", HostApi.CorpoRedefinirPalavraPasse("palavra-passe-temporaria-1"), "Utilizadores.RedefinirPalavraPasse"),
        };

        using var resposta = await host.PedidoAsync(verbo, rota, tokenConsulta, c.Empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, 403, $"O seu perfil nesta empresa não tem a permissão «{permissao}».");
        Assert.Equal(antes, await host.InstantaneoDosAcessosAsync(c.Empresa));
        Assert.Equal(hashAntes, (await host.LerUtilizadorAsync(c.It.Id))!.HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(CasosCapitalizacao))]
    public async Task DarAcesso_PorEmail_GravaEResponde201(string sgbd, Capitalizacao caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var novo = await host.CriarUtilizadorAsync();
        var email = caso == Capitalizacao.MesmaCapitalizacao ? novo.Email : novo.Email.ToUpperInvariant();

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(email, c.PerfilConsulta.Id));

        Assert.Equal(201, (int)resposta.StatusCode);
        var criado = await LerRespostaAsync(resposta);
        Assert.NotEqual(Guid.Empty, criado.Id);
        Assert.Equal(novo.Id, criado.UtilizadorId);
        Assert.Equal(novo.Nome, criado.Nome);
        Assert.Equal(novo.Email, criado.Email);
        Assert.Equal(c.PerfilConsulta.Id, criado.PerfilId);
        Assert.Equal(c.PerfilConsulta.Nome, criado.Perfil);
        Assert.False(criado.Administrador);
        Assert.Equal(1, criado.Versao);
        var gravado = await host.LerAcessoAsync(c.Empresa, novo.Id);
        Assert.Equal(criado.Id, gravado.Id);
        Assert.Equal(c.PerfilConsulta.Id, gravado.PerfilId);
        Assert.Equal(1, gravado.Versao);
        var (tokenNovo, _) = await host.ObterTokensAsync(novo);
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", tokenNovo);
        var dados = JsonSerializer.Deserialize(await eu.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEu)!;
        var empresa = Assert.Single(dados.Empresas, e => e.Id == c.Empresa);
        Assert.Equal(c.PerfilConsulta.Nome, empresa.Perfil);
        Assert.False(empresa.Administrador);
    }

    [Theory]
    [MemberData(nameof(CasosDar))]
    public async Task DarAcesso_PorCaso_Responde4xxENaoGrava(string sgbd, CasoDar caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var novo = await host.CriarUtilizadorAsync();
        var outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
        var perfilDeOutra = await host.CriarPerfilAsync(outraEmpresa, "Contas");
        var emailDesconhecido = $"{Guid.NewGuid():N}@exemplo.test";
        var antes = await host.InstantaneoDosAcessosAsync(c.Empresa);
        var antesOutra = await host.InstantaneoDosAcessosAsync(outraEmpresa);
        var (corpo, estado, mensagem) = caso switch
        {
            CasoDar.EmailNulo => (HostApi.CorpoDarAcesso(null, c.PerfilConsulta.Id), 400, "Indique o email e o perfil."),
            CasoDar.EmailDesconhecido => (HostApi.CorpoDarAcesso(emailDesconhecido, c.PerfilConsulta.Id), 404, MensagemSemUtilizador),
            CasoDar.EmailComNulo => (HostApi.CorpoDarAcesso("a\0@exemplo.test", c.PerfilConsulta.Id), 404, MensagemSemUtilizador),
            CasoDar.PerfilInexistente => (HostApi.CorpoDarAcesso(novo.Email, Guid.NewGuid()), 404, MensagemPerfilInexistente),
            CasoDar.PerfilDeOutraEmpresa => (HostApi.CorpoDarAcesso(novo.Email, perfilDeOutra.Id), 404, MensagemPerfilInexistente),
            _ => (HostApi.CorpoDarAcesso(c.Consulta.Email, c.PerfilIt.Id), 409, MensagemJaTemAcesso),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, c.TokenAdministrador, c.Empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, estado, mensagem);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(emailDesconhecido, texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(antes, await host.InstantaneoDosAcessosAsync(c.Empresa));
        Assert.Equal(antesOutra, await host.InstantaneoDosAcessosAsync(outraEmpresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DarAcesso_EmSimultaneo_UmCriaEOutroResponde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var novo = await host.CriarUtilizadorAsync();

        var respostas = await Task.WhenAll(
            host.PedidoAsync(HttpMethod.Post, Rota, c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(novo.Email, c.PerfilConsulta.Id)),
            host.PedidoAsync(HttpMethod.Post, Rota, c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(novo.Email, c.PerfilConsulta.Id)));
        try
        {
            Assert.Equal([201, 409], respostas.Select(r => (int)r.StatusCode).Order().ToList());
            Assert.Equal(1, (await host.LerAcessosAsync(c.Empresa)).Count(a => a.UtilizadorId == novo.Id));
        }
        finally
        {
            foreach (var resposta in respostas)
            {
                resposta.Dispose();
            }
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarAcesso_ComVersao_MudaOPerfil(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var acesso = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{acesso.Id}", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoMudarAcesso(c.PerfilIt.Id, acesso.Versao));

        Assert.Equal(200, (int)resposta.StatusCode);
        var alterado = await LerRespostaAsync(resposta);
        Assert.Equal(acesso.Id, alterado.Id);
        Assert.Equal(c.Consulta.Id, alterado.UtilizadorId);
        Assert.Equal(c.PerfilIt.Id, alterado.PerfilId);
        Assert.Equal(c.PerfilIt.Nome, alterado.Perfil);
        Assert.False(alterado.Administrador);
        Assert.Equal(acesso.Versao + 1, alterado.Versao);
        var gravado = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        Assert.Equal(c.PerfilIt.Id, gravado.PerfilId);
        Assert.Equal(acesso.Versao + 1, gravado.Versao);
    }

    [Theory]
    [MemberData(nameof(CasosMudar))]
    public async Task MudarAcesso_PorCaso_Responde4xxENaoMuda(string sgbd, CasoMudar caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
        var deOutra = await host.CriarUtilizadorAsync();
        await host.DarAcessoAsync(outraEmpresa, c.Administrador.Id, deOutra.Id);
        var acessoDeOutra = await host.LerAcessoAsync(outraEmpresa, deOutra.Id);
        var acessoConsulta = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        var acessoAdministrador = await host.LerAcessoAsync(c.Empresa, c.Administrador.Id);
        var antes = await host.InstantaneoDosAcessosAsync(c.Empresa);
        var antesOutra = await host.InstantaneoDosAcessosAsync(outraEmpresa);
        var (id, corpo, estado, mensagem) = caso switch
        {
            CasoMudar.Inexistente => (Guid.NewGuid(), HostApi.CorpoMudarAcesso(c.PerfilIt.Id, 1), 404, MensagemAcessoInexistente),
            CasoMudar.OutraEmpresa => (acessoDeOutra.Id, HostApi.CorpoMudarAcesso(c.PerfilIt.Id, acessoDeOutra.Versao), 404, MensagemAcessoInexistente),
            CasoMudar.PerfilInexistente => (acessoConsulta.Id, HostApi.CorpoMudarAcesso(Guid.NewGuid(), acessoConsulta.Versao), 404, MensagemPerfilInexistente),
            CasoMudar.VersaoAntiga => (acessoConsulta.Id, HostApi.CorpoMudarAcesso(c.PerfilIt.Id, acessoConsulta.Versao - 1), 409, MensagemVersao),
            _ => (acessoAdministrador.Id, HostApi.CorpoMudarAcesso(c.PerfilConsulta.Id, acessoAdministrador.Versao), 409, MensagemUltimoAdministrador),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{id}", c.TokenAdministrador, c.Empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, estado, mensagem);
        Assert.Equal(antes, await host.InstantaneoDosAcessosAsync(c.Empresa));
        Assert.Equal(antesOutra, await host.InstantaneoDosAcessosAsync(outraEmpresa));
    }

    [Theory(Timeout = 120_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarAcesso_AlteradoEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var c = await PrepararAsync(host);
        var acesso = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        interceptor.Armar<Acesso>(EntityState.Modified, async _ =>
        {
            // Entre a leitura e a gravação, outro contexto soma 1 à versão do acesso.
            await using var ambito = host.Servicos.CreateAsyncScope();
            ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(c.Empresa);
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Acesso>()
                .Where(a => a.Id == acesso.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Versao, a => a.Versao + 1), TestContext.Current.CancellationToken);
        });

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{acesso.Id}", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoMudarAcesso(c.PerfilIt.Id, acesso.Versao));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemVersao);
        var gravado = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        Assert.Equal(c.PerfilConsulta.Id, gravado.PerfilId);
        Assert.Equal(acesso.Versao + 1, gravado.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarAcesso_PerfilQueCabe_Responde204(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var acesso = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        var (tokenConsulta, _) = await host.ObterTokensAsync(c.Consulta);

        // O «IT» retira um acesso cujo perfil (sem permissões) cabe nas suas permissões.
        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{acesso.Id}", c.TokenIt, c.Empresa.ToString());

        Assert.Equal(204, (int)resposta.StatusCode);
        Assert.Empty(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var acessos = await host.LerAcessosAsync(c.Empresa);
        Assert.DoesNotContain(acessos, a => a.Id == acesso.Id);
        Assert.Equal(2, acessos.Count);
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", tokenConsulta);
        var dados = JsonSerializer.Deserialize(await eu.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEu)!;
        Assert.DoesNotContain(dados.Empresas, e => e.Id == c.Empresa);
    }

    [Theory]
    [MemberData(nameof(CasosRetirar))]
    public async Task RetirarAcesso_PorCaso_Responde404Ou409(string sgbd, CasoRetirar caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
        var deOutra = await host.CriarUtilizadorAsync();
        await host.DarAcessoAsync(outraEmpresa, c.Administrador.Id, deOutra.Id);
        var acessoDeOutra = await host.LerAcessoAsync(outraEmpresa, deOutra.Id);
        var acessoAdministrador = await host.LerAcessoAsync(c.Empresa, c.Administrador.Id);
        var antes = await host.InstantaneoDosAcessosAsync(c.Empresa);
        var antesOutra = await host.InstantaneoDosAcessosAsync(outraEmpresa);
        var (id, estado, mensagem) = caso switch
        {
            CasoRetirar.Inexistente => (Guid.NewGuid(), 404, MensagemAcessoInexistente),
            CasoRetirar.OutraEmpresa => (acessoDeOutra.Id, 404, MensagemAcessoInexistente),
            _ => (acessoAdministrador.Id, 409, MensagemUltimoAdministrador),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{id}", c.TokenAdministrador, c.Empresa.ToString());

        await HostApi.ConferirProblemaAsync(resposta, estado, mensagem);
        Assert.Equal(antes, await host.InstantaneoDosAcessosAsync(c.Empresa));
        Assert.Equal(antesOutra, await host.InstantaneoDosAcessosAsync(outraEmpresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarAcesso_DoisAdministradoresRetiramSeEmSimultaneo_FicaUm(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var perfilAdministrador = await host.PerfilAdministradorAsync(c.Empresa);
        var segundo = await host.CriarUtilizadorAsync();
        await host.DarAcessoComPerfilAsync(c.Empresa, c.Administrador.Id, segundo.Id, perfilAdministrador.Id);
        var (tokenSegundo, _) = await host.ObterTokensAsync(segundo);
        var acessoPrimeiro = await host.LerAcessoAsync(c.Empresa, c.Administrador.Id);
        var acessoSegundo = await host.LerAcessoAsync(c.Empresa, segundo.Id);

        var respostas = await Task.WhenAll(
            host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{acessoPrimeiro.Id}", c.TokenAdministrador, c.Empresa.ToString()),
            host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{acessoSegundo.Id}", tokenSegundo, c.Empresa.ToString()));
        try
        {
            Assert.Equal([204, 409], respostas.Select(r => (int)r.StatusCode).Order().ToList());
            Assert.Equal(1, (await host.LerAcessosAsync(c.Empresa)).Count(a => a.PerfilId == perfilAdministrador.Id));
        }
        finally
        {
            foreach (var resposta in respostas)
            {
                resposta.Dispose();
            }
        }
    }

    [Theory]
    [MemberData(nameof(CasosEscalada))]
    public async Task Acessos_SemEscalada_Responde403ENaoMuda(string sgbd, Escalada caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var perfilAdministrador = await host.PerfilAdministradorAsync(c.Empresa);
        var perfilOutro = await host.CriarPerfilAsync(c.Empresa, "Outro", "Empresa.Alterar");
        var novo = await host.CriarUtilizadorAsync();
        var acessoAdministrador = await host.LerAcessoAsync(c.Empresa, c.Administrador.Id);
        var acessoIt = await host.LerAcessoAsync(c.Empresa, c.It.Id);
        var acessoConsulta = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        var antes = await host.InstantaneoDosAcessosAsync(c.Empresa);
        var (verbo, rota, corpo) = caso switch
        {
            Escalada.DarAdministrador => (HttpMethod.Post, Rota, HostApi.CorpoDarAcesso(novo.Email, perfilAdministrador.Id)),
            Escalada.DarPerfilComOutraPermissao => (HttpMethod.Post, Rota, HostApi.CorpoDarAcesso(novo.Email, perfilOutro.Id)),
            Escalada.MudarParaAdministrador => (HttpMethod.Put, $"{Rota}/{acessoConsulta.Id}", HostApi.CorpoMudarAcesso(perfilAdministrador.Id, acessoConsulta.Versao)),
            Escalada.MudarOProprioParaAdministrador => (HttpMethod.Put, $"{Rota}/{acessoIt.Id}", HostApi.CorpoMudarAcesso(perfilAdministrador.Id, acessoIt.Versao)),
            Escalada.MudarAcessoDeAdministrador => (HttpMethod.Put, $"{Rota}/{acessoAdministrador.Id}", HostApi.CorpoMudarAcesso(c.PerfilConsulta.Id, acessoAdministrador.Versao)),
            _ => (HttpMethod.Delete, $"{Rota}/{acessoAdministrador.Id}", (JsonContent?)null),
        };

        using var resposta = await host.PedidoAsync(verbo, rota, c.TokenIt, c.Empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemNaoCabe);
        Assert.Equal(antes, await host.InstantaneoDosAcessosAsync(c.Empresa));
    }

    [Theory]
    [MemberData(nameof(CasosCabe))]
    public async Task Acessos_PerfilQueCabeNoAutor_Passa(string sgbd, Cabe caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var soGerir = await host.CriarPerfilAsync(c.Empresa, "SoGerir", "Acessos.Gerir");
        var novo = await host.CriarUtilizadorAsync();
        var acessoConsulta = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        var (verbo, rota, corpo, estado) = caso switch
        {
            Cabe.Dar => (HttpMethod.Post, Rota, HostApi.CorpoDarAcesso(novo.Email, c.PerfilConsulta.Id), 201),
            Cabe.Mudar => (HttpMethod.Put, $"{Rota}/{acessoConsulta.Id}", HostApi.CorpoMudarAcesso(soGerir.Id, acessoConsulta.Versao), 200),
            _ => (HttpMethod.Delete, $"{Rota}/{acessoConsulta.Id}", (JsonContent?)null, 204),
        };

        using var resposta = await host.PedidoAsync(verbo, rota, c.TokenIt, c.Empresa.ToString(), corpo);

        Assert.Equal(estado, (int)resposta.StatusCode);
        var acessos = await host.LerAcessosAsync(c.Empresa);
        switch (caso)
        {
            case Cabe.Dar:
                Assert.Equal(c.PerfilConsulta.Id, Assert.Single(acessos, a => a.UtilizadorId == novo.Id).PerfilId);
                break;
            case Cabe.Mudar:
                Assert.Equal(soGerir.Id, Assert.Single(acessos, a => a.UtilizadorId == c.Consulta.Id).PerfilId);
                break;
            default:
                Assert.DoesNotContain(acessos, a => a.UtilizadorId == c.Consulta.Id);
                break;
        }
    }

    [Theory]
    [MemberData(nameof(CasosCabe))]
    public async Task Acessos_RepeticaoAutomatica_GravaDentroDaEstrategia(string sgbd, Cabe caso)
    {
        // Com a repetição automática, uma transacção aberta fora da estratégia de execução é recusada pelo EF Core.
        await using var host = await HostApi.CriarAsync(contentores, sgbd, repeticao: true);
        var c = await PrepararAsync(host);
        var novo = await host.CriarUtilizadorAsync();
        var acessoConsulta = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        var (verbo, rota, corpo, estado) = caso switch
        {
            Cabe.Dar => (HttpMethod.Post, Rota, HostApi.CorpoDarAcesso(novo.Email, c.PerfilConsulta.Id), 201),
            Cabe.Mudar => (HttpMethod.Put, $"{Rota}/{acessoConsulta.Id}", HostApi.CorpoMudarAcesso(c.PerfilIt.Id, acessoConsulta.Versao), 200),
            _ => (HttpMethod.Delete, $"{Rota}/{acessoConsulta.Id}", (JsonContent?)null, 204),
        };

        using var resposta = await host.PedidoAsync(verbo, rota, c.TokenAdministrador, c.Empresa.ToString(), corpo);

        Assert.Equal(estado, (int)resposta.StatusCode);
        var acessos = await host.LerAcessosAsync(c.Empresa);
        switch (caso)
        {
            case Cabe.Dar:
                Assert.Single(acessos, a => a.UtilizadorId == novo.Id);
                break;
            case Cabe.Mudar:
                Assert.Equal(c.PerfilIt.Id, Assert.Single(acessos, a => a.UtilizadorId == c.Consulta.Id).PerfilId);
                break;
            default:
                Assert.DoesNotContain(acessos, a => a.UtilizadorId == c.Consulta.Id);
                break;
        }
    }

    [Theory]
    [MemberData(nameof(CasosExcepcao))]
    public async Task Acessos_ExcepcaoDeOutraOrigem_Sobe(string sgbd, Excepcao caso)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var c = await PrepararAsync(host);
        var novo = await host.CriarUtilizadorAsync();
        var antes = await host.InstantaneoDosAcessosAsync(c.Empresa);
        Exception esperada = caso == Excepcao.InvalidOperation
            ? new InvalidOperationException(MensagemFalhaSimulada)
            : new UnauthorizedAccessException(MensagemFalhaSimulada);
        interceptor.Armar<Acesso>(EntityState.Added, _ => throw esperada);

        // Só as mensagens do GestorAcessos são 403 ou 409; outra excepção é um defeito e sobe (num host real seria um 500).
        var lancada = await Assert.ThrowsAnyAsync<Exception>(() =>
            host.PedidoAsync(HttpMethod.Post, Rota, c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(novo.Email, c.PerfilConsulta.Id)));

        Assert.IsType(esperada.GetType(), lancada);
        Assert.Equal(MensagemFalhaSimulada, lancada.Message);
        Assert.Equal(antes, await host.InstantaneoDosAcessosAsync(c.Empresa));
    }

    [Theory]
    [MemberData(nameof(CasosSemCampo))]
    public async Task PedidosDeAcesso_SemCamposObrigatorios_Responde400(string sgbd, SemCampo caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await PrepararAsync(host);
        var acessoConsulta = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        var antes = await host.InstantaneoDosAcessosAsync(c.Empresa);
        var (verbo, rota, json) = caso switch
        {
            SemCampo.DarSemPerfil => (HttpMethod.Post, Rota, $"{{\"email\":\"{c.Consulta.Email}\"}}"),
            SemCampo.MudarSemPerfil => (HttpMethod.Put, $"{Rota}/{acessoConsulta.Id}", $"{{\"versao\":{acessoConsulta.Versao}}}"),
            _ => (HttpMethod.Put, $"{Rota}/{acessoConsulta.Id}", $"{{\"perfilId\":\"{c.PerfilIt.Id}\"}}"),
        };
        using var corpo = new StringContent(json, Encoding.UTF8, "application/json");

        using var resposta = await host.PedidoAsync(verbo, rota, c.TokenAdministrador, c.Empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemCorpoIlegivel);
        Assert.Equal(antes, await host.InstantaneoDosAcessosAsync(c.Empresa));
    }
}

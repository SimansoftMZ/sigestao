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

public class PerfisTests(ContentoresSgbd contentores)
{
    public enum Metodo
    {
        Get,
        Post,
        Put,
        Delete,
    }

    public enum Gravacao
    {
        SemPermissoes,
        ComPermissoes,
    }

    public enum Pedido
    {
        CampoNulo,
        ForaDoCatalogo,
        Repetida,
        NomeReservado,
        NomeVazio,
        NomeComNulo,
    }

    public enum Alteracao
    {
        NomeEPermissoes,
        SoPermissoes,
    }

    public enum CasoAlterar
    {
        Inexistente,
        OutraEmpresa,
        Administrador,
        NomeRepetido,
        ForaDoCatalogo,
        CampoNulo,
    }

    public enum CasoApagar
    {
        Inexistente,
        OutraEmpresa,
        Administrador,
        EmUso,
    }

    public enum Escalada
    {
        CriarComOutra,
        AlterarQueNaoCabe,
        AcrescentarQueNaoTem,
        AcrescentarAoProprio,
        ApagarQueNaoCabe,
    }

    public enum Cabe
    {
        Criar,
        Alterar,
        RetirarDoProprio,
        Apagar,
    }

    public enum SemVersao
    {
        EmpresaActual,
        Perfil,
    }

    private const string Rota = "/v1/seguranca/perfis";
    private const string RotaPermissoes = "/v1/seguranca/permissoes";
    private const string MensagemNome = "O nome do perfil deve ter entre 1 e 100 caracteres, sem espaços no início nem no fim.";
    private const string MensagemNomeRepetido = "Já existe um perfil com este nome nesta empresa.";
    private const string MensagemVersao = "O perfil foi alterado entretanto; leia-o de novo.";
    private const string MensagemAdministrador = "O perfil Administrador não se altera nem se apaga.";
    private const string MensagemNaoCabe = "O perfil não cabe nas suas permissões.";
    private const string MensagemEmUso = "O perfil está em uso: mude ou retire os acessos que o usam antes de o apagar.";
    private const string MensagemCorpoIlegivel = "O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros.";

    public static IEnumerable<TheoryDataRow<string, Metodo>> CasosMetodo => Sgbds.Com(Metodo.Get, Metodo.Post, Metodo.Put, Metodo.Delete);

    public static IEnumerable<TheoryDataRow<string, Gravacao>> CasosGravacao => Sgbds.Com(Gravacao.SemPermissoes, Gravacao.ComPermissoes);

    public static IEnumerable<TheoryDataRow<string, Pedido>> CasosPedido =>
        Sgbds.Com(Pedido.CampoNulo, Pedido.ForaDoCatalogo, Pedido.Repetida, Pedido.NomeReservado, Pedido.NomeVazio, Pedido.NomeComNulo);

    public static IEnumerable<TheoryDataRow<string, Alteracao>> CasosAlteracao => Sgbds.Com(Alteracao.NomeEPermissoes, Alteracao.SoPermissoes);

    public static IEnumerable<TheoryDataRow<string, CasoAlterar>> CasosAlterar =>
        Sgbds.Com(CasoAlterar.Inexistente, CasoAlterar.OutraEmpresa, CasoAlterar.Administrador, CasoAlterar.NomeRepetido, CasoAlterar.ForaDoCatalogo, CasoAlterar.CampoNulo);

    public static IEnumerable<TheoryDataRow<string, CasoApagar>> CasosApagar =>
        Sgbds.Com(CasoApagar.Inexistente, CasoApagar.OutraEmpresa, CasoApagar.Administrador, CasoApagar.EmUso);

    public static IEnumerable<TheoryDataRow<string, Escalada>> CasosEscalada =>
        Sgbds.Com(Escalada.CriarComOutra, Escalada.AlterarQueNaoCabe, Escalada.AcrescentarQueNaoTem, Escalada.AcrescentarAoProprio, Escalada.ApagarQueNaoCabe);

    public static IEnumerable<TheoryDataRow<string, Cabe>> CasosCabe => Sgbds.Com(Cabe.Criar, Cabe.Alterar, Cabe.RetirarDoProprio, Cabe.Apagar);

    public static IEnumerable<TheoryDataRow<string, SemVersao>> CasosSemVersao => Sgbds.Com(SemVersao.EmpresaActual, SemVersao.Perfil);

    private static async Task<RespostaPerfil> LerRespostaAsync(HttpResponseMessage resposta) =>
        JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaPerfil)!;

    private static async Task<HostApi> CriarAsync(ContentoresSgbd contentores, string sgbd, AntesDeGravar interceptor) =>
        await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(interceptor));

    /// <summary>Empresa nova com o seu Administrador, que já entrou.</summary>
    private static async Task<(Guid Empresa, Utilizador Administrador, string Acesso)> PrepararAsync(HostApi host)
    {
        var administrador = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(administrador.Id);
        var (acesso, _) = await host.ObterTokensAsync(administrador);
        return (empresa, administrador, acesso);
    }

    /// <summary>Dá a um utilizador novo, na empresa, um perfil novo com as permissões indicadas; devolve o perfil e o token.</summary>
    private static async Task<(Perfil Perfil, string Acesso)> PrepararAutorAsync(HostApi host, Guid empresa, Utilizador administrador, params string[] permissoes)
    {
        var autor = await host.CriarUtilizadorAsync();
        var perfil = await host.DarAcessoAsync(empresa, administrador.Id, autor.Id, permissoes);
        var (acesso, _) = await host.ObterTokensAsync(autor);
        return (perfil, acesso);
    }

    private static async Task DarAcessoDeRivalAsync(HostApi host, Guid empresa, Guid administradorId, Guid utilizadorId, Guid perfilId)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var ambito = host.Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
        await GestorAcessos.DarAcessoAsync(contexto, administradorId, utilizadorId, perfilId, ct);
        await transaccao.CommitAsync(ct);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ListarPermissoes_ComEmpresa_DevolveOCatalogo(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, administrador, _) = await PrepararAsync(host);
        var (_, acesso) = await PrepararAutorAsync(host, empresa, administrador);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, RotaPermissoes, acesso, empresa.ToString());

        Assert.Equal(200, (int)resposta.StatusCode);
        var lista = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.IReadOnlyListRespostaPermissao)!;
        Assert.Equal(
            [
                (PermissoesBase.EmpresaAlterar.Codigo, PermissoesBase.EmpresaAlterar.Descricao),
                (PermissoesBase.PerfisGerir.Codigo, PermissoesBase.PerfisGerir.Descricao),
                (PermissoesBase.AcessosGerir.Codigo, PermissoesBase.AcessosGerir.Descricao),
                (PermissoesBase.UtilizadoresRedefinirPalavraPasse.Codigo, PermissoesBase.UtilizadoresRedefinirPalavraPasse.Descricao),
                ("Teste.Ler", "Ler os dados de teste"),
            ],
            lista.Select(p => (p.Codigo, p.Descricao)));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ListarPerfis_ComPerfisGerir_DevolvePerfisComPermissoes(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var beta = await host.CriarPerfilAsync(empresa, "Beta", "Perfis.Gerir", "Acessos.Gerir");
        var alfa = await host.CriarPerfilAsync(empresa, "Alfa", "Teste.Ler", "Empresa.Alterar");

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso, empresa.ToString());

        Assert.Equal(200, (int)resposta.StatusCode);
        var lista = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.IReadOnlyListRespostaPerfil)!;
        Assert.Equal(["Administrador", "Alfa", "Beta"], lista.Select(p => p.Nome));
        Assert.Equal([true, false, false], lista.Select(p => p.Administrador));
        Assert.Equal(
            ["Acessos.Gerir", "Empresa.Alterar", "Perfis.Gerir", "Teste.Ler", "Utilizadores.RedefinirPalavraPasse"],
            lista[0].Permissoes);
        Assert.Equal(alfa.Id, lista[1].Id);
        Assert.Equal(["Empresa.Alterar", "Teste.Ler"], lista[1].Permissoes);
        Assert.Equal(beta.Id, lista[2].Id);
        Assert.Equal(["Acessos.Gerir", "Perfis.Gerir"], lista[2].Permissoes);
        Assert.Equal((await host.LerPerfisAsync(empresa)).Select(p => p.Versao), lista.Select(p => p.Versao));
    }

    [Theory]
    [MemberData(nameof(CasosMetodo))]
    public async Task Perfis_SemPerfisGerir_Responde403(string sgbd, Metodo metodo)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, administrador, _) = await PrepararAsync(host);
        var (_, acesso) = await PrepararAutorAsync(host, empresa, administrador, "Empresa.Alterar");
        var antes = await host.InstantaneoDosPerfisAsync(empresa);
        var (verbo, rota, corpo) = metodo switch
        {
            Metodo.Get => (HttpMethod.Get, Rota, (JsonContent?)null),
            Metodo.Post => (HttpMethod.Post, Rota, HostApi.CorpoCriarPerfil("Novo", [])),
            Metodo.Put => (HttpMethod.Put, $"{Rota}/{Guid.NewGuid()}", HostApi.CorpoAlterarPerfil("Novo", [], 1)),
            _ => (HttpMethod.Delete, $"{Rota}/{Guid.NewGuid()}", null),
        };

        using var resposta = await host.PedidoAsync(verbo, rota, acesso, empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, 403, "O seu perfil nesta empresa não tem a permissão «Perfis.Gerir».");
        Assert.Equal(antes, await host.InstantaneoDosPerfisAsync(empresa));
    }

    [Theory]
    [MemberData(nameof(CasosGravacao))]
    public async Task CriarPerfil_Valido_GravaComPermissoes(string sgbd, Gravacao caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host);
        string[] permissoes = caso == Gravacao.SemPermissoes ? [] : ["Perfis.Gerir", "Empresa.Alterar"];

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, empresa.ToString(), HostApi.CorpoCriarPerfil("Contabilidade", permissoes));

        Assert.Equal(201, (int)resposta.StatusCode);
        var criado = await LerRespostaAsync(resposta);
        Assert.NotEqual(Guid.Empty, criado.Id);
        Assert.Equal("Contabilidade", criado.Nome);
        Assert.False(criado.Administrador);
        Assert.Equal(permissoes.Order(StringComparer.Ordinal), criado.Permissoes);
        Assert.Equal(1, criado.Versao);
        Assert.Equal(permissoes.Order(StringComparer.Ordinal), await host.LerPermissoesDoPerfilAsync(empresa, criado.Id));

        using var lista = await host.PedidoAsync(HttpMethod.Get, Rota, acesso, empresa.ToString());
        var perfis = JsonSerializer.Deserialize(await lista.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.IReadOnlyListRespostaPerfil)!;
        var visto = Assert.Single(perfis, p => p.Id == criado.Id);
        Assert.Equal(criado.Permissoes, visto.Permissoes);
        Assert.Equal(criado.Versao, visto.Versao);
    }

    [Theory]
    [MemberData(nameof(CasosPedido))]
    public async Task CriarPerfil_PedidoInvalido_Responde400ENaoGrava(string sgbd, Pedido caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var antes = await host.InstantaneoDosPerfisAsync(empresa);
        var (corpo, mensagem) = caso switch
        {
            Pedido.CampoNulo => (HostApi.CorpoCriarPerfil(null, []), "Indique o nome e as permissões."),
            Pedido.ForaDoCatalogo => (HostApi.CorpoCriarPerfil("Novo", ["Vendas.Emitir"]), "A permissão «Vendas.Emitir» não existe no catálogo."),
            Pedido.Repetida => (HostApi.CorpoCriarPerfil("Novo", ["Perfis.Gerir", "Perfis.Gerir"]), "A permissão «Perfis.Gerir» está repetida no perfil."),
            Pedido.NomeReservado => (HostApi.CorpoCriarPerfil("administrador", []), "O nome «Administrador» está reservado ao perfil Administrador."),
            Pedido.NomeVazio => (HostApi.CorpoCriarPerfil(string.Empty, []), MensagemNome),
            _ => (HostApi.CorpoCriarPerfil("I\0T", []), MensagemNome),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, empresa.ToString(), corpo);

        // O detalhe exacto não tem o sufixo « (Parameter '…')» da ArgumentException.
        await HostApi.ConferirProblemaAsync(resposta, 400, mensagem);
        Assert.Equal(antes, await host.InstantaneoDosPerfisAsync(empresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarPerfil_NomeRepetido_Responde409EOutraEmpresaAceita(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, administrador, acesso) = await PrepararAsync(host);
        var outraEmpresa = await host.CriarEmpresaAsync(administrador.Id);
        using var primeiro = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, empresa.ToString(), HostApi.CorpoCriarPerfil("Contas", ["Perfis.Gerir"]));
        Assert.Equal(201, (int)primeiro.StatusCode);

        using var repetido = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, empresa.ToString(), HostApi.CorpoCriarPerfil("Contas", []));
        using var noutraEmpresa = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, outraEmpresa.ToString(), HostApi.CorpoCriarPerfil("Contas", []));

        await HostApi.ConferirProblemaAsync(repetido, 409, MensagemNomeRepetido);
        Assert.Equal(201, (int)noutraEmpresa.StatusCode);
        Assert.Equal(1, (await host.LerPerfisAsync(empresa)).Count(p => p.Nome == "Contas"));
        Assert.Equal(1, (await host.LerPerfisAsync(outraEmpresa)).Count(p => p.Nome == "Contas"));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarPerfil_RivalGravadoAntesDaGravacao_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (empresa, _, acesso) = await PrepararAsync(host);

        // Passa a leitura prévia; o rival entra por outra ligação mesmo antes do INSERT desta.
        interceptor.Armar<Perfil>(EntityState.Added, async _ => await host.CriarPerfilAsync(empresa, "Contas"));

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, empresa.ToString(), HostApi.CorpoCriarPerfil("Contas", ["Perfis.Gerir"]));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemNomeRepetido);
        var gravado = Assert.Single(await host.LerPerfisAsync(empresa), p => p.Nome == "Contas");
        Assert.Empty(await host.LerPermissoesDoPerfilAsync(empresa, gravado.Id));
    }

    [Theory]
    [MemberData(nameof(CasosAlteracao))]
    public async Task AlterarPerfil_ComVersao_AlteraEDevolveVersaoNova(string sgbd, Alteracao caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var perfil = await host.CriarPerfilAsync(empresa, "Contas", "Empresa.Alterar", "Perfis.Gerir");
        var versao = (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id).Versao;
        var nome = caso == Alteracao.NomeEPermissoes ? "Contas novas" : "Contas";
        string[] permissoes = caso == Alteracao.NomeEPermissoes ? ["Perfis.Gerir", "Acessos.Gerir"] : ["Acessos.Gerir"];

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{perfil.Id}", acesso, empresa.ToString(), HostApi.CorpoAlterarPerfil(nome, permissoes, versao));

        Assert.Equal(200, (int)resposta.StatusCode);
        var alterado = await LerRespostaAsync(resposta);
        Assert.Equal(perfil.Id, alterado.Id);
        Assert.Equal(nome, alterado.Nome);
        Assert.False(alterado.Administrador);
        Assert.Equal(permissoes.Order(StringComparer.Ordinal), alterado.Permissoes);
        Assert.Equal(versao + 1, alterado.Versao);
        var gravado = (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id);
        Assert.Equal(nome, gravado.Nome);
        Assert.Equal(versao + 1, gravado.Versao);
        Assert.Equal(permissoes.Order(StringComparer.Ordinal), await host.LerPermissoesDoPerfilAsync(empresa, perfil.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarPerfil_VersaoAntiga_Responde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var perfil = await host.CriarPerfilAsync(empresa, "Contas", "Perfis.Gerir");
        var versao = (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id).Versao;
        using var primeira = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{perfil.Id}", acesso, empresa.ToString(), HostApi.CorpoAlterarPerfil("Primeiro", ["Acessos.Gerir"], versao));
        Assert.Equal(200, (int)primeira.StatusCode);
        var antes = await host.InstantaneoDosPerfisAsync(empresa);

        using var segunda = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{perfil.Id}", acesso, empresa.ToString(), HostApi.CorpoAlterarPerfil("Segundo", ["Empresa.Alterar"], versao));

        await HostApi.ConferirProblemaAsync(segunda, 409, MensagemVersao);
        Assert.Equal(antes, await host.InstantaneoDosPerfisAsync(empresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarPerfil_AlteradoEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var perfil = await host.CriarPerfilAsync(empresa, "Contas", "Perfis.Gerir");
        var versao = (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id).Versao;
        interceptor.Armar<Perfil>(EntityState.Modified, async _ =>
        {
            // Entre a leitura e a gravação, outro contexto soma 1 à versão do perfil.
            await using var ambito = host.Servicos.CreateAsyncScope();
            ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa);
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Perfil>()
                .Where(p => p.Id == perfil.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Versao, p => p.Versao + 1), TestContext.Current.CancellationToken);
        });

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{perfil.Id}", acesso, empresa.ToString(), HostApi.CorpoAlterarPerfil("Contas novas", ["Acessos.Gerir"], versao));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemVersao);
        var gravado = (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id);
        Assert.Equal("Contas", gravado.Nome);
        Assert.Equal(versao + 1, gravado.Versao);
        Assert.Equal(["Perfis.Gerir"], await host.LerPermissoesDoPerfilAsync(empresa, perfil.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarPerfil_NomeGravadoPorRivalAntesDaGravacao_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var perfil = await host.CriarPerfilAsync(empresa, "Contas", "Perfis.Gerir");
        var versao = (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id).Versao;
        // Passa a verificação do nome; o rival grava o mesmo nome mesmo antes do UPDATE.
        interceptor.Armar<Perfil>(EntityState.Modified, async _ => await host.CriarPerfilAsync(empresa, "Contas novas"));

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{perfil.Id}", acesso, empresa.ToString(), HostApi.CorpoAlterarPerfil("Contas novas", ["Acessos.Gerir"], versao));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemNomeRepetido);
        var gravado = (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id);
        Assert.Equal("Contas", gravado.Nome);
        Assert.Equal(versao, gravado.Versao);
        Assert.Equal(["Perfis.Gerir"], await host.LerPermissoesDoPerfilAsync(empresa, perfil.Id));
    }

    [Theory]
    [MemberData(nameof(CasosAlterar))]
    public async Task AlterarPerfil_PorCaso_Responde4xx(string sgbd, CasoAlterar caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, administrador, acesso) = await PrepararAsync(host);
        var alvo = await host.CriarPerfilAsync(empresa, "Contas", "Perfis.Gerir");
        await host.CriarPerfilAsync(empresa, "Outro");
        var outraEmpresa = await host.CriarEmpresaAsync(administrador.Id);
        var deOutraEmpresa = await host.CriarPerfilAsync(outraEmpresa, "Contas", "Perfis.Gerir");
        var perfis = await host.LerPerfisAsync(empresa);
        var administradorPerfil = perfis.Single(p => p.Administrador);
        var versao = perfis.Single(p => p.Id == alvo.Id).Versao;
        var antes = await host.InstantaneoDosPerfisAsync(empresa);
        var antesOutra = await host.InstantaneoDosPerfisAsync(outraEmpresa);
        var (id, corpo, estado, mensagem) = caso switch
        {
            CasoAlterar.Inexistente => (Guid.NewGuid(), HostApi.CorpoAlterarPerfil("Contas", [], 1), 404, "O perfil não existe."),
            CasoAlterar.OutraEmpresa => (deOutraEmpresa.Id, HostApi.CorpoAlterarPerfil("Contas", [], 1), 404, "O perfil não existe."),
            CasoAlterar.Administrador => (administradorPerfil.Id, HostApi.CorpoAlterarPerfil("Administrador", [], administradorPerfil.Versao), 409, MensagemAdministrador),
            CasoAlterar.NomeRepetido => (alvo.Id, HostApi.CorpoAlterarPerfil("Outro", ["Perfis.Gerir"], versao), 409, MensagemNomeRepetido),
            CasoAlterar.ForaDoCatalogo => (alvo.Id, HostApi.CorpoAlterarPerfil("Contas", ["Vendas.Emitir"], versao), 400, "A permissão «Vendas.Emitir» não existe no catálogo."),
            _ => (alvo.Id, HostApi.CorpoAlterarPerfil(null, null, versao), 400, "Indique o nome e as permissões."),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{id}", acesso, empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, estado, mensagem);
        Assert.Equal(antes, await host.InstantaneoDosPerfisAsync(empresa));
        Assert.Equal(antesOutra, await host.InstantaneoDosPerfisAsync(outraEmpresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ApagarPerfil_SemUso_ApagaComAsPermissoes(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var perfil = await host.CriarPerfilAsync(empresa, "Contas", "Perfis.Gerir", "Acessos.Gerir");
        var outro = await host.CriarPerfilAsync(empresa, "Outro", "Perfis.Gerir");

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{perfil.Id}", acesso, empresa.ToString());

        Assert.Equal(204, (int)resposta.StatusCode);
        Assert.Empty(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain(await host.LerPerfisAsync(empresa), p => p.Id == perfil.Id);
        Assert.Empty(await host.LerPermissoesDoPerfilAsync(empresa, perfil.Id));
        Assert.Contains(await host.LerPerfisAsync(empresa), p => p.Id == outro.Id);
        Assert.Equal(["Perfis.Gerir"], await host.LerPermissoesDoPerfilAsync(empresa, outro.Id));
    }

    [Theory]
    [MemberData(nameof(CasosApagar))]
    public async Task ApagarPerfil_PorCaso_Responde404Ou409(string sgbd, CasoApagar caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, administrador, acesso) = await PrepararAsync(host);
        var emUso = await host.DarAcessoAsync(empresa, administrador.Id, (await host.CriarUtilizadorAsync()).Id, "Perfis.Gerir");
        var outraEmpresa = await host.CriarEmpresaAsync(administrador.Id);
        var deOutraEmpresa = await host.CriarPerfilAsync(outraEmpresa, "Contas", "Perfis.Gerir");
        var administradorPerfil = (await host.LerPerfisAsync(empresa)).Single(p => p.Administrador);
        var antes = await host.InstantaneoDosPerfisAsync(empresa);
        var antesOutra = await host.InstantaneoDosPerfisAsync(outraEmpresa);
        var (id, estado, mensagem) = caso switch
        {
            CasoApagar.Inexistente => (Guid.NewGuid(), 404, "O perfil não existe."),
            CasoApagar.OutraEmpresa => (deOutraEmpresa.Id, 404, "O perfil não existe."),
            CasoApagar.Administrador => (administradorPerfil.Id, 409, MensagemAdministrador),
            _ => (emUso.Id, 409, MensagemEmUso),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{id}", acesso, empresa.ToString());

        await HostApi.ConferirProblemaAsync(resposta, estado, mensagem);
        Assert.Equal(antes, await host.InstantaneoDosPerfisAsync(empresa));
        Assert.Equal(antesOutra, await host.InstantaneoDosPerfisAsync(outraEmpresa));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ApagarPerfil_AcessoDadoAntesDaGravacao_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (empresa, administrador, acesso) = await PrepararAsync(host);
        var perfil = await host.CriarPerfilAsync(empresa, "Contas", "Perfis.Gerir");
        var utilizador = await host.CriarUtilizadorAsync();
        var antes = await host.InstantaneoDosPerfisAsync(empresa);
        interceptor.Armar<Perfil>(EntityState.Deleted, _ => DarAcessoDeRivalAsync(host, empresa, administrador.Id, utilizador.Id, perfil.Id));

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{perfil.Id}", acesso, empresa.ToString());

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemEmUso);
        // O acesso do rival sobe a versão do Administrador (bloqueio do GestorAcessos); os outros perfis ficam iguais.
        Assert.Equal(SemAdministrador(antes), SemAdministrador(await host.InstantaneoDosPerfisAsync(empresa)));
    }

    private static IEnumerable<string> SemAdministrador(List<string> instantaneo) =>
        instantaneo.Where(l => !l.Contains("|Administrador|", StringComparison.Ordinal));

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ApagarPerfil_AlteradoEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(contentores, sgbd, interceptor);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var perfil = await host.CriarPerfilAsync(empresa, "Contas", "Perfis.Gerir");
        var versao = (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id).Versao;
        interceptor.Armar<Perfil>(EntityState.Deleted, async _ =>
        {
            // Entre a leitura e o DELETE, outro contexto soma 1 à versão do perfil.
            await using var ambito = host.Servicos.CreateAsyncScope();
            ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa);
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Perfil>()
                .Where(p => p.Id == perfil.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Versao, p => p.Versao + 1), TestContext.Current.CancellationToken);
        });

        using var resposta = await host.PedidoAsync(HttpMethod.Delete, $"{Rota}/{perfil.Id}", acesso, empresa.ToString());

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemVersao);
        Assert.Equal(versao + 1, (await host.LerPerfisAsync(empresa)).Single(p => p.Id == perfil.Id).Versao);
        Assert.Equal(["Perfis.Gerir"], await host.LerPermissoesDoPerfilAsync(empresa, perfil.Id));
    }

    [Theory]
    [MemberData(nameof(CasosEscalada))]
    public async Task Perfis_SemEscalada_Responde403ENaoMuda(string sgbd, Escalada caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, administrador, _) = await PrepararAsync(host);
        var (proprio, acesso) = await PrepararAutorAsync(host, empresa, administrador, "Perfis.Gerir", "Empresa.Alterar");
        var quePassaDoAutor = await host.CriarPerfilAsync(empresa, "Maior", "Acessos.Gerir");
        var queCabe = await host.CriarPerfilAsync(empresa, "Menor", "Empresa.Alterar");
        var antes = await host.InstantaneoDosPerfisAsync(empresa);
        var perfis = await host.LerPerfisAsync(empresa);
        var (verbo, rota, corpo) = caso switch
        {
            Escalada.CriarComOutra => (HttpMethod.Post, Rota, HostApi.CorpoCriarPerfil("Novo", ["Acessos.Gerir"])),
            Escalada.AlterarQueNaoCabe => (HttpMethod.Put, $"{Rota}/{quePassaDoAutor.Id}", HostApi.CorpoAlterarPerfil("Maior", ["Empresa.Alterar"], perfis.Single(p => p.Id == quePassaDoAutor.Id).Versao)),
            Escalada.AcrescentarQueNaoTem => (HttpMethod.Put, $"{Rota}/{queCabe.Id}", HostApi.CorpoAlterarPerfil("Menor", ["Empresa.Alterar", "Acessos.Gerir"], perfis.Single(p => p.Id == queCabe.Id).Versao)),
            Escalada.AcrescentarAoProprio => (HttpMethod.Put, $"{Rota}/{proprio.Id}", HostApi.CorpoAlterarPerfil(proprio.Nome, ["Perfis.Gerir", "Empresa.Alterar", "Acessos.Gerir"], perfis.Single(p => p.Id == proprio.Id).Versao)),
            _ => (HttpMethod.Delete, $"{Rota}/{quePassaDoAutor.Id}", (JsonContent?)null),
        };

        using var resposta = await host.PedidoAsync(verbo, rota, acesso, empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemNaoCabe);
        Assert.Equal(antes, await host.InstantaneoDosPerfisAsync(empresa));
    }

    [Theory]
    [MemberData(nameof(CasosCabe))]
    public async Task Perfis_CabeNoAutor_Passa(string sgbd, Cabe caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, administrador, _) = await PrepararAsync(host);
        var (proprio, acesso) = await PrepararAutorAsync(host, empresa, administrador, "Perfis.Gerir", "Empresa.Alterar");
        var alvo = await host.CriarPerfilAsync(empresa, "Menor", "Empresa.Alterar");
        var perfis = await host.LerPerfisAsync(empresa);
        var (verbo, rota, corpo, estado) = caso switch
        {
            Cabe.Criar => (HttpMethod.Post, Rota, HostApi.CorpoCriarPerfil("Novo", ["Empresa.Alterar"]), 201),
            Cabe.Alterar => (HttpMethod.Put, $"{Rota}/{alvo.Id}", HostApi.CorpoAlterarPerfil("Menor", ["Perfis.Gerir"], perfis.Single(p => p.Id == alvo.Id).Versao), 200),
            Cabe.RetirarDoProprio => (HttpMethod.Put, $"{Rota}/{proprio.Id}", HostApi.CorpoAlterarPerfil(proprio.Nome, ["Perfis.Gerir"], perfis.Single(p => p.Id == proprio.Id).Versao), 200),
            _ => (HttpMethod.Delete, $"{Rota}/{alvo.Id}", (JsonContent?)null, 204),
        };

        using var resposta = await host.PedidoAsync(verbo, rota, acesso, empresa.ToString(), corpo);

        Assert.Equal(estado, (int)resposta.StatusCode);
        switch (caso)
        {
            case Cabe.Criar:
                Assert.Equal(["Empresa.Alterar"], await host.LerPermissoesDoPerfilAsync(empresa, (await LerRespostaAsync(resposta)).Id));
                break;
            case Cabe.Alterar:
                Assert.Equal(["Perfis.Gerir"], await host.LerPermissoesDoPerfilAsync(empresa, alvo.Id));
                break;
            case Cabe.RetirarDoProprio:
                Assert.Equal(["Perfis.Gerir"], await host.LerPermissoesDoPerfilAsync(empresa, proprio.Id));
                break;
            default:
                Assert.DoesNotContain(await host.LerPerfisAsync(empresa), p => p.Id == alvo.Id);
                break;
        }
    }

    [Theory]
    [MemberData(nameof(CasosSemVersao))]
    public async Task PedidosDeAlteracao_SemVersao_Responde400(string sgbd, SemVersao caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var perfil = await host.CriarPerfilAsync(empresa, "Contas", "Perfis.Gerir");
        var empresaAntes = await host.LerEmpresaAsync(empresa);
        var antes = await host.InstantaneoDosPerfisAsync(empresa);
        var (rota, json) = caso == SemVersao.EmpresaActual
            ? ("/v1/seguranca/empresas/actual", "{\"nome\":\"Nome novo\",\"fuso\":\"Europe/Lisbon\"}")
            : ($"{Rota}/{perfil.Id}", "{\"nome\":\"Contas novas\",\"permissoes\":[\"Acessos.Gerir\"]}");
        using var corpo = new StringContent(json, Encoding.UTF8, "application/json");

        using var resposta = await host.PedidoAsync(HttpMethod.Put, rota, acesso, empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemCorpoIlegivel);
        Assert.Equal(antes, await host.InstantaneoDosPerfisAsync(empresa));
        var empresaDepois = await host.LerEmpresaAsync(empresa);
        Assert.Equal(empresaAntes.Nome, empresaDepois.Nome);
        Assert.Equal(empresaAntes.Versao, empresaDepois.Versao);
    }
}

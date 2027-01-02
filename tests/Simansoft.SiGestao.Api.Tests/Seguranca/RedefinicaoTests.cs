using System.Text.Json;

using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class RedefinicaoTests(ContentoresSgbd contentores)
{
    public enum Cabe
    {
        ITSobreConsulta,
        AdministradorSobreAdministrador,
        OutraEmpresaOndeOAutorPode,
        AlvoBloqueado,
    }

    public enum Escalada
    {
        ITSobreAdministrador,
        ITSobreAdministradorComAActual,
        OutraEmpresaSemAcessoDoAutor,
        OutraEmpresaSemPermissao,
        OutraEmpresaPerfilQueNaoCabe,
        AdministradorInstalacao,
    }

    public enum Recusa
    {
        Nula,
        Curta,
        IgualAActual,
        AcessoInexistente,
        AcessoDeOutraEmpresa,
    }

    private const string Rota = "/v1/seguranca/acessos";
    private const string PalavraPasseTemporaria = "palavra-passe-temporaria-1";
    private const string MensagemSessaoTerminada = "A sessão terminou. Entre de novo.";
    private const string MensagemNaoPode = "Não pode redefinir a palavra-passe deste utilizador.";

    public static IEnumerable<TheoryDataRow<string, Cabe>> CasosCabe =>
        Sgbds.Com(Cabe.ITSobreConsulta, Cabe.AdministradorSobreAdministrador, Cabe.OutraEmpresaOndeOAutorPode, Cabe.AlvoBloqueado);

    public static IEnumerable<TheoryDataRow<string, Escalada>> CasosEscalada =>
        Sgbds.Com(
            Escalada.ITSobreAdministrador,
            Escalada.ITSobreAdministradorComAActual,
            Escalada.OutraEmpresaSemAcessoDoAutor,
            Escalada.OutraEmpresaSemPermissao,
            Escalada.OutraEmpresaPerfilQueNaoCabe,
            Escalada.AdministradorInstalacao);

    public static IEnumerable<TheoryDataRow<string, Recusa>> CasosRecusa =>
        Sgbds.Com(Recusa.Nula, Recusa.Curta, Recusa.IgualAActual, Recusa.AcessoInexistente, Recusa.AcessoDeOutraEmpresa);

    /// <summary>Estado do utilizador que a redefinição não pode tocar quando recusa.</summary>
    private static async Task<(string? Hash, string Carimbo, int Tentativas, DateTime? BloqueadoAte, bool MudarPalavraPasse, int Versao)> EstadoAsync(HostApi host, Guid id)
    {
        var u = (await host.LerUtilizadorAsync(id))!;
        return (u.HashPalavraPasse, u.CarimboSeguranca, u.TentativasFalhadas, u.BloqueadoAte, u.MudarPalavraPasse, u.Versao);
    }

    [Theory]
    [MemberData(nameof(CasosCabe))]
    public async Task RedefinirPalavraPasse_CabeEmTodasAsEmpresas_FicaTemporariaETerminaSessoes(string sgbd, Cabe caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var perfilAdministrador = await host.PerfilAdministradorAsync(c.Empresa);
        var (autor, token, alvo) = (c.It, c.TokenIt, c.Consulta);
        switch (caso)
        {
            case Cabe.AdministradorSobreAdministrador:
                alvo = await host.CriarUtilizadorAsync();
                await host.DarAcessoComPerfilAsync(c.Empresa, c.Administrador.Id, alvo.Id, perfilAdministrador.Id);
                (autor, token) = (c.Administrador, c.TokenAdministrador);
                break;
            case Cabe.OutraEmpresaOndeOAutorPode:
                // Na outra empresa o «IT» também pode redefinir e o perfil do alvo cabe nas suas permissões.
                var outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
                await host.DarAcessoAsync(outraEmpresa, c.Administrador.Id, c.It.Id, "Utilizadores.RedefinirPalavraPasse", "Empresa.Alterar");
                await host.DarAcessoAsync(outraEmpresa, c.Administrador.Id, alvo.Id, "Empresa.Alterar");
                break;
            default:
                break;
        }

        var acessoAlvo = await host.LerAcessoAsync(c.Empresa, alvo.Id);
        var (acessoAntigo, _) = await host.ObterTokensAsync(alvo);
        if (caso == Cabe.AlvoBloqueado)
        {
            await host.BloquearAsync(alvo.Id);
        }

        var antes = await EstadoAsync(host, alvo.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{acessoAlvo.Id}/palavra-passe", token, c.Empresa.ToString(), HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        Assert.NotEqual(autor.Id, alvo.Id);
        Assert.Equal(204, (int)resposta.StatusCode);
        Assert.Empty(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var depois = await EstadoAsync(host, alvo.Id);
        Assert.NotEqual(antes.Hash, depois.Hash);
        Assert.NotEqual(antes.Carimbo, depois.Carimbo);
        Assert.True(depois.MudarPalavraPasse);
        Assert.Equal(0, depois.Tentativas);
        Assert.Null(depois.BloqueadoAte);
        using var antigo = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoAntigo);
        await HostApi.ConferirProblemaAsync(antigo, 401, MensagemSessaoTerminada);
        using var entradaNova = await host.EntrarAsync(alvo.Email, PalavraPasseTemporaria);
        using var entradaAntiga = await host.EntrarAsync(alvo.Email, HostApi.PalavraPasseDeTeste);
        Assert.Equal(200, (int)entradaNova.StatusCode);
        Assert.Equal(401, (int)entradaAntiga.StatusCode);
        Assert.DoesNotContain(host.Logs.Registos, r => r.Mensagem.Contains(PalavraPasseTemporaria, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(CasosEscalada))]
    public async Task RedefinirPalavraPasse_SemEscalada_Responde403ENaoMuda(string sgbd, Escalada caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var alvo = c.Consulta;
        Guid? outraEmpresa = null;
        var palavraPasse = PalavraPasseTemporaria;
        switch (caso)
        {
            case Escalada.ITSobreAdministrador:
            case Escalada.ITSobreAdministradorComAActual:
                alvo = await host.CriarUtilizadorAsync();
                await host.DarAcessoComPerfilAsync(c.Empresa, c.Administrador.Id, alvo.Id, (await host.PerfilAdministradorAsync(c.Empresa)).Id);
                palavraPasse = caso == Escalada.ITSobreAdministradorComAActual ? HostApi.PalavraPasseDeTeste : palavraPasse;
                break;
            case Escalada.OutraEmpresaSemAcessoDoAutor:
                outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
                await host.DarAcessoAsync(outraEmpresa.Value, c.Administrador.Id, alvo.Id);
                break;
            case Escalada.OutraEmpresaSemPermissao:
                outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
                await host.DarAcessoAsync(outraEmpresa.Value, c.Administrador.Id, c.It.Id, "Acessos.Gerir");
                await host.DarAcessoAsync(outraEmpresa.Value, c.Administrador.Id, alvo.Id);
                break;
            case Escalada.OutraEmpresaPerfilQueNaoCabe:
                outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
                await host.DarAcessoAsync(outraEmpresa.Value, c.Administrador.Id, c.It.Id, "Utilizadores.RedefinirPalavraPasse");
                await host.DarAcessoAsync(outraEmpresa.Value, c.Administrador.Id, alvo.Id, "Empresa.Alterar");
                break;
            default:
                alvo = await host.CriarUtilizadorAsync(administradorInstalacao: true);
                await host.DarAcessoComPerfilAsync(c.Empresa, c.Administrador.Id, alvo.Id, c.PerfilConsulta.Id);
                break;
        }

        var acessoAlvo = await host.LerAcessoAsync(c.Empresa, alvo.Id);
        await host.BloquearAsync(alvo.Id);
        var antes = await EstadoAsync(host, alvo.Id);
        var acessosAntes = await host.InstantaneoDosAcessosAsync(c.Empresa);
        var acessosOutraAntes = outraEmpresa is { } o ? await host.InstantaneoDosAcessosAsync(o) : new List<string>();

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{acessoAlvo.Id}/palavra-passe", c.TokenIt, c.Empresa.ToString(), HostApi.CorpoRedefinirPalavraPasse(palavraPasse));

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemNaoPode);
        Assert.Equal(antes, await EstadoAsync(host, alvo.Id));
        Assert.Equal(acessosAntes, await host.InstantaneoDosAcessosAsync(c.Empresa));
        if (outraEmpresa is { } outra)
        {
            Assert.Equal(acessosOutraAntes, await host.InstantaneoDosAcessosAsync(outra));
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RedefinirPalavraPasse_PropriaConta_Responde403(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var acessoProprio = await host.LerAcessoAsync(c.Empresa, c.It.Id);
        var antes = await EstadoAsync(host, c.It.Id);
        var acessosAntes = await host.InstantaneoDosAcessosAsync(c.Empresa);

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{acessoProprio.Id}/palavra-passe", c.TokenIt, c.Empresa.ToString(), HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        await HostApi.ConferirProblemaAsync(resposta, 403, "Para mudar a sua palavra-passe use POST /v1/seguranca/eu/palavra-passe.");
        Assert.Equal(antes, await EstadoAsync(host, c.It.Id));
        Assert.Equal(acessosAntes, await host.InstantaneoDosAcessosAsync(c.Empresa));
    }

    [Theory]
    [MemberData(nameof(CasosRecusa))]
    public async Task RedefinirPalavraPasse_PorCaso_Responde400Ou404ENaoMuda(string sgbd, Recusa caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var acessoAlvo = await host.LerAcessoAsync(c.Empresa, c.Consulta.Id);
        var acessoDeOutra = acessoAlvo;
        if (caso == Recusa.AcessoDeOutraEmpresa)
        {
            // Só neste caso o alvo tem acesso a uma empresa do autor sem acesso: nos outros, a recusa 403 viria antes da validação.
            var outraEmpresa = await host.CriarEmpresaAsync(c.Administrador.Id);
            await host.DarAcessoAsync(outraEmpresa, c.Administrador.Id, c.Consulta.Id);
            acessoDeOutra = await host.LerAcessoAsync(outraEmpresa, c.Consulta.Id);
        }

        // A palavra-passe igual à actual não pode contar como tentativa falhada.
        await host.BloquearAsync(c.Consulta.Id);
        var antes = await EstadoAsync(host, c.Consulta.Id);
        var (id, palavraPasse, estado, mensagem) = caso switch
        {
            Recusa.Nula => (acessoAlvo.Id, (string?)null, 400, "Indique a palavra-passe."),
            Recusa.Curta => (acessoAlvo.Id, "curta", 400, "A palavra-passe deve ter pelo menos 12 caracteres."),
            Recusa.IgualAActual => (acessoAlvo.Id, HostApi.PalavraPasseDeTeste, 400, "A palavra-passe nova tem de ser diferente da actual."),
            Recusa.AcessoInexistente => (Guid.NewGuid(), PalavraPasseTemporaria, 404, "O acesso não existe."),
            _ => (acessoDeOutra.Id, PalavraPasseTemporaria, 404, "O acesso não existe."),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{id}/palavra-passe", c.TokenIt, c.Empresa.ToString(), HostApi.CorpoRedefinirPalavraPasse(palavraPasse));

        await HostApi.ConferirProblemaAsync(resposta, estado, mensagem);
        Assert.Equal(antes, await EstadoAsync(host, c.Consulta.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RedefinirPalavraPasse_PeloIT_EventoNaEmpresaEAlteracaoSemEmpresa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var c = await AcessosTests.PrepararAsync(host);
        var alvo = c.Consulta;
        var acessoAlvo = await host.LerAcessoAsync(c.Empresa, alvo.Id);
        var antes = await EstadoAsync(host, alvo.Id);
        host.Cliente.DefaultRequestHeaders.Add(IpTeste.Cabecalho, "203.0.113.24");

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{acessoAlvo.Id}/palavra-passe", c.TokenIt, c.Empresa.ToString(), HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        Assert.Equal(204, (int)resposta.StatusCode);
        var depois = await EstadoAsync(host, alvo.Id);
        var evento = Assert.Single(await host.LerRegistosAsync(r => r.Accao == "Seguranca.PalavraPasseRedefinida" && r.AfectadoId == alvo.Id));
        var registos = await host.LerRegistosAsync(r => r.Correlacao == evento.Correlacao);
        Assert.Equal(2, registos.Count);
        var alteracao = Assert.Single(registos, r => r.Accao == "Alteracao");

        // Antes de qualquer asserção que mostre os Dados; a mensagem não leva os segredos.
        string?[] segredos = [PalavraPasseTemporaria, HostApi.PalavraPasseDeTeste, antes.Hash, depois.Hash, antes.Carimbo, depois.Carimbo];
        Assert.False(
            registos.SelectMany(r => Textos(r.Dados)).Any(texto => segredos.Any(s => texto.Contains(s!, StringComparison.Ordinal))),
            "Os Dados de um registo têm um segredo.");

        Assert.All(registos, r => Assert.Equal(((Guid?)c.It.Id, (Guid?)alvo.Id, "203.0.113.24"), (r.AutorId, r.AfectadoId, r.Ip)));
        Assert.Equal(("Utilizador", (Guid?)alvo.Id, (Guid?)null), (alteracao.Entidade, alteracao.EntidadeId, alteracao.EmpresaId));
        Assert.Equal(((Guid?)c.Empresa, (string?)null, (Guid?)null), (evento.EmpresaId, evento.Entidade, evento.EntidadeId));
        Assert.Equal(alteracao.Momento, evento.Momento);
        Assert.Equal("{}", evento.Dados);
    }

    // Os textos do JSON já sem os escapes: um «+» de um hash vem escrito como \u002B.
    private static List<string> Textos(string json)
    {
        using var documento = JsonDocument.Parse(json);
        return [.. Percorrer(documento.RootElement)];

        static IEnumerable<string> Percorrer(JsonElement elemento) => elemento.ValueKind switch
        {
            JsonValueKind.String => [elemento.GetString()!],
            JsonValueKind.Object => elemento.EnumerateObject().SelectMany(p => Percorrer(p.Value)),
            JsonValueKind.Array => elemento.EnumerateArray().SelectMany(Percorrer),
            _ => [],
        };
    }
}

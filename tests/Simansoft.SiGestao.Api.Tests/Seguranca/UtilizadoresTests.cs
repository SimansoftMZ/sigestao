using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class UtilizadoresTests(ContentoresSgbd contentores)
{
    public enum Tipo
    {
        Comum,
        AdministradorInstalacao,
    }

    public enum Pedido
    {
        CampoNulo,
        PalavraPasseCurta,
        EmailSemArroba,
        EmailComNulo,
        NomeComNulo,
    }

    public enum Retirada
    {
        Desactivar,
        RetirarMarca,
    }

    public enum Caso
    {
        Inexistente,
        NomeVazio,
        NomeComNulo,
    }

    public enum CampoOmitido
    {
        Activo,
        AdministradorInstalacao,
        Versao,
    }

    public enum Alvo
    {
        SemEmpresa,
        AdministradorDeEmpresa,
        Bloqueado,
    }

    public enum PalavraPasseRecusada
    {
        Nula,
        Curta,
        Inexistente,
    }

    private const string Rota = "/v1/seguranca/utilizadores";
    private const string PalavraPasseTemporaria = "palavra-passe-temporaria-1";
    private const string MensagemNome = "O nome deve ter entre 1 e 200 caracteres.";
    private const string MensagemSessaoTerminada = "A sessão terminou. Entre de novo.";
    private const string MensagemVersaoAntiga = "O utilizador foi alterado entretanto; leia-o de novo.";

    public static IEnumerable<TheoryDataRow<string, bool>> CasosComEmpresa => Sgbds.Com(false, true);

    public static IEnumerable<TheoryDataRow<string, Tipo>> CasosTipo => Sgbds.Com(Tipo.Comum, Tipo.AdministradorInstalacao);

    public static IEnumerable<TheoryDataRow<string, Pedido>> CasosPedido =>
        Sgbds.Com(Pedido.CampoNulo, Pedido.PalavraPasseCurta, Pedido.EmailSemArroba, Pedido.EmailComNulo, Pedido.NomeComNulo);

    public static IEnumerable<TheoryDataRow<string, Retirada>> CasosRetirada => Sgbds.Com(Retirada.Desactivar, Retirada.RetirarMarca);

    public static IEnumerable<TheoryDataRow<string, Caso>> CasosAlterar => Sgbds.Com(Caso.Inexistente, Caso.NomeVazio, Caso.NomeComNulo);

    public static IEnumerable<TheoryDataRow<string, CampoOmitido>> CasosCampoOmitido =>
        Sgbds.Com(CampoOmitido.Activo, CampoOmitido.AdministradorInstalacao, CampoOmitido.Versao);

    public static IEnumerable<TheoryDataRow<string, Alvo>> CasosAlvo => Sgbds.Com(Alvo.SemEmpresa, Alvo.AdministradorDeEmpresa, Alvo.Bloqueado);

    public static IEnumerable<TheoryDataRow<string, PalavraPasseRecusada>> CasosPalavraPasse =>
        Sgbds.Com(PalavraPasseRecusada.Nula, PalavraPasseRecusada.Curta, PalavraPasseRecusada.Inexistente);

    private static async Task<RespostaUtilizador> LerRespostaAsync(HttpResponseMessage resposta) =>
        JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaUtilizador)!;

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ListarUtilizadores_Administrador_DevolveSemSegredos(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var outro = await host.CriarUtilizadorAsync();

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var lista = JsonSerializer.Deserialize(texto, SiGestaoJsonContext.Default.IReadOnlyListRespostaUtilizador)!;
        var doAdministrador = Assert.Single(lista, u => u.Id == administrador.Id);
        var doOutro = Assert.Single(lista, u => u.Id == outro.Id);
        Assert.True(doAdministrador.AdministradorInstalacao);
        Assert.False(doOutro.AdministradorInstalacao);
        Assert.True(doOutro.Activo);
        Assert.Equal(outro.Email, doOutro.Email);
        Assert.Equal(outro.Nome, doOutro.Nome);
        using var documento = JsonDocument.Parse(texto);
        Assert.All(documento.RootElement.EnumerateArray(), e => Assert.Equal(7, e.EnumerateObject().Count()));
        Assert.DoesNotContain("hash", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("carimbo", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tentativas", texto, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(CasosTipo))]
    public async Task CriarUtilizador_Valido_FicaComPalavraPasseTemporaria(string sgbd, Tipo tipo)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var email = $"{Guid.NewGuid():N}@exemplo.test";

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarUtilizador("Ana", email, PalavraPasseTemporaria, tipo == Tipo.AdministradorInstalacao));

        Assert.Equal(201, (int)resposta.StatusCode);
        var criado = await LerRespostaAsync(resposta);
        Assert.NotEqual(Guid.Empty, criado.Id);
        Assert.Equal("Ana", criado.Nome);
        Assert.Equal(email, criado.Email);
        Assert.True(criado.Activo);
        Assert.True(criado.MudarPalavraPasse);
        Assert.Equal(tipo == Tipo.AdministradorInstalacao, criado.AdministradorInstalacao);

        using var entrada = await host.EntrarAsync(email, PalavraPasseTemporaria);
        Assert.Equal(200, (int)entrada.StatusCode);
        using var corpo = await HostApi.LerAsync(entrada);
        using var autenticado = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/autenticado", corpo.RootElement.GetProperty("accessToken").GetString());
        await HostApi.ConferirProblemaAsync(autenticado, 403, "Tem de mudar a palavra-passe antes de continuar.");
        Assert.DoesNotContain(host.Logs.Registos, r => r.Mensagem.Contains(PalavraPasseTemporaria, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarUtilizador_EmailRepetido_Responde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var existente = await host.CriarUtilizadorAsync();

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarUtilizador("Ana", existente.Email.ToUpperInvariant(), PalavraPasseTemporaria));

        await HostApi.ConferirProblemaAsync(resposta, 409, "Já existe um utilizador com este email.");
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(existente.Email, texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await host.ContarUtilizadoresAsync(existente.Email));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarUtilizador_EmSimultaneo_UmCriaEOutroResponde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var email = $"{Guid.NewGuid():N}@exemplo.test";

        var respostas = await Task.WhenAll(
            host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarUtilizador("Primeiro", email, PalavraPasseTemporaria)),
            host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarUtilizador("Segundo", email, PalavraPasseTemporaria)));
        try
        {
            Assert.Equal([201, 409], respostas.Select(r => (int)r.StatusCode).Order().ToList());
            Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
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
    [MemberData(nameof(CasosPedido))]
    public async Task CriarUtilizador_PedidoInvalido_Responde400ENaoGrava(string sgbd, Pedido caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var email = $"{Guid.NewGuid():N}@exemplo.test";
        var (corpo, mensagem) = caso switch
        {
            Pedido.CampoNulo => (HostApi.CorpoCriarUtilizador("Ana", email, null), "Indique o nome, o email e a palavra-passe."),
            Pedido.PalavraPasseCurta => (HostApi.CorpoCriarUtilizador("Ana", email, "curta"), "A palavra-passe deve ter pelo menos 12 caracteres."),
            Pedido.EmailSemArroba => (HostApi.CorpoCriarUtilizador("Ana", "semarroba", PalavraPasseTemporaria), "O email é inválido."),
            Pedido.EmailComNulo => (HostApi.CorpoCriarUtilizador("Ana", "a\0@exemplo.test", PalavraPasseTemporaria), "O email é obrigatório, com até 256 caracteres e sem espaços no início nem no fim."),
            _ => (HostApi.CorpoCriarUtilizador("Ana\0", email, PalavraPasseTemporaria), MensagemNome),
        };

        // O email com U+0000 dava 500 no PostgreSQL; agora o Core recusa-o antes da base.
        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: corpo);

        await HostApi.ConferirProblemaAsync(resposta, 400, mensagem);
        Assert.Equal(0, await host.ContarUtilizadoresAsync(email));
        if (caso == Pedido.EmailSemArroba)
        {
            Assert.Equal(0, await host.ContarUtilizadoresAsync("semarroba"));
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizador_ComVersao_AlteraEDevolveVersaoNova(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var versao = (await host.LerUtilizadorAsync(alvo.Id))!.Versao;

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}", acesso, corpo: HostApi.CorpoAlterarUtilizador("Nome novo", true, true, versao));

        Assert.Equal(200, (int)resposta.StatusCode);
        var alterado = await LerRespostaAsync(resposta);
        Assert.Equal(alvo.Id, alterado.Id);
        Assert.Equal("Nome novo", alterado.Nome);
        Assert.True(alterado.Activo);
        Assert.True(alterado.AdministradorInstalacao);
        Assert.True(alterado.Versao > versao);
        var gravado = (await host.LerUtilizadorAsync(alvo.Id))!;
        Assert.Equal("Nome novo", gravado.Nome);
        Assert.True(gravado.AdministradorInstalacao);
        Assert.Equal(gravado.Versao, alterado.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizador_VersaoAntiga_Responde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var versao = (await host.LerUtilizadorAsync(alvo.Id))!.Versao;
        using var primeira = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}", acesso, corpo: HostApi.CorpoAlterarUtilizador("Primeiro", true, false, versao));
        Assert.Equal(200, (int)primeira.StatusCode);

        using var segunda = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}", acesso, corpo: HostApi.CorpoAlterarUtilizador("Segundo", false, true, versao));

        await HostApi.ConferirProblemaAsync(segunda, 409, MensagemVersaoAntiga);
        var gravado = (await host.LerUtilizadorAsync(alvo.Id))!;
        Assert.Equal("Primeiro", gravado.Nome);
        Assert.True(gravado.Activo);
        Assert.False(gravado.AdministradorInstalacao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizador_Desactivar_TerminaSessoesNoPedidoSeguinte(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acessoAdministrador) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var (acessoAlvo, _) = await host.ObterTokensAsync(alvo);
        using var antes = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoAlvo);
        Assert.Equal(200, (int)antes.StatusCode);
        var versao = (await host.LerUtilizadorAsync(alvo.Id))!.Versao;

        using var desactivado = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}", acessoAdministrador, corpo: HostApi.CorpoAlterarUtilizador(alvo.Nome, false, false, versao));

        Assert.Equal(200, (int)desactivado.StatusCode);
        Assert.False((await LerRespostaAsync(desactivado)).Activo);
        using var depois = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoAlvo);
        Assert.Equal(401, (int)depois.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosRetirada))]
    public async Task AlterarUtilizador_UltimoAdministradorInstalacao_Responde409(string sgbd, Retirada retirada)
    {
        // Base própria: na partilhada há outros administradores activos.
        await using var host = await HostApi.CriarAsync(contentores, sgbd, baseNova: true);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var versao = (await host.LerUtilizadorAsync(administrador.Id))!.Versao;

        using var resposta = await host.PedidoAsync(
            HttpMethod.Put,
            $"{Rota}/{administrador.Id}",
            acesso,
            corpo: HostApi.CorpoAlterarUtilizador(administrador.Nome, retirada != Retirada.Desactivar, retirada != Retirada.RetirarMarca, versao));

        await HostApi.ConferirProblemaAsync(resposta, 409, "A instalação tem de ficar com pelo menos um administrador activo.");
        var gravado = (await host.LerUtilizadorAsync(administrador.Id))!;
        Assert.True(gravado.Activo);
        Assert.True(gravado.AdministradorInstalacao);
    }

    [Theory]
    [MemberData(nameof(CasosAlterar))]
    public async Task AlterarUtilizador_PorCaso_Responde404Ou400(string sgbd, Caso caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var versao = (await host.LerUtilizadorAsync(alvo.Id))!.Versao;
        var (id, nome, estado, mensagem) = caso switch
        {
            Caso.Inexistente => (Guid.NewGuid(), "Ana", 404, "O utilizador não existe."),
            Caso.NomeVazio => (alvo.Id, string.Empty, 400, MensagemNome),
            _ => (alvo.Id, "Ana\0", 400, MensagemNome),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{id}", acesso, corpo: HostApi.CorpoAlterarUtilizador(nome, true, false, versao));

        await HostApi.ConferirProblemaAsync(resposta, estado, mensagem);
        Assert.Equal(alvo.Nome, (await host.LerUtilizadorAsync(alvo.Id))!.Nome);
    }

    [Theory]
    [MemberData(nameof(CasosCampoOmitido))]
    public async Task AlterarUtilizador_CampoObrigatorioOmitido_Responde400ENaoAltera(string sgbd, CampoOmitido omitido)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var antes = (await host.LerUtilizadorAsync(alvo.Id))!;
        var campos = new Dictionary<CampoOmitido, string>
        {
            [CampoOmitido.Activo] = "\"activo\":true",
            [CampoOmitido.AdministradorInstalacao] = "\"administradorInstalacao\":false",
            [CampoOmitido.Versao] = $"\"versao\":{antes.Versao}",
        };
        var json = $"{{\"nome\":\"Nome novo\",{string.Join(',', campos.Where(c => c.Key != omitido).Select(c => c.Value))}}}";
        using var corpo = new StringContent(json, Encoding.UTF8, "application/json");

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}", acesso, corpo: corpo);

        await HostApi.ConferirProblemaAsync(resposta, 400, "O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros.");
        var depois = (await host.LerUtilizadorAsync(alvo.Id))!;
        Assert.Equal(antes.Nome, depois.Nome);
        Assert.True(depois.Activo);
        Assert.False(depois.AdministradorInstalacao);
        Assert.Equal(antes.Versao, depois.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RedefinirPalavraPasse_IgualAActual_Responde400ENaoMuda(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync(PalavraPasseTemporaria);
        await host.BloquearAsync(alvo.Id);
        var antes = (await host.LerUtilizadorAsync(alvo.Id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}/palavra-passe", acesso, corpo: HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        await HostApi.ConferirProblemaAsync(resposta, 400, "A palavra-passe nova tem de ser diferente da actual.");
        var depois = (await host.LerUtilizadorAsync(alvo.Id))!;
        Assert.Equal(antes.HashPalavraPasse, depois.HashPalavraPasse);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
        Assert.Equal(antes.MudarPalavraPasse, depois.MudarPalavraPasse);
        Assert.Equal(antes.BloqueadoAte, depois.BloqueadoAte);
        Assert.Equal(antes.TentativasFalhadas, depois.TentativasFalhadas);
        Assert.Equal(antes.Versao, depois.Versao);
    }

    [Theory]
    [MemberData(nameof(CasosAlvo))]
    public async Task RedefinirPalavraPasse_QualquerUtilizador_FicaTemporariaETerminaSessoes(string sgbd, Alvo caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acessoAdministrador) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        if (caso == Alvo.AdministradorDeEmpresa)
        {
            await host.CriarEmpresaAsync(alvo.Id);
        }

        var (acessoAntigo, _) = await host.ObterTokensAsync(alvo);
        if (caso == Alvo.Bloqueado)
        {
            await host.BloquearAsync(alvo.Id);
        }

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}/palavra-passe", acessoAdministrador, corpo: HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        Assert.Equal(200, (int)resposta.StatusCode);
        var redefinido = await LerRespostaAsync(resposta);
        Assert.Equal(alvo.Id, redefinido.Id);
        Assert.True(redefinido.MudarPalavraPasse);
        using var antigo = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoAntigo);
        await HostApi.ConferirProblemaAsync(antigo, 401, MensagemSessaoTerminada);
        using var entradaNova = await host.EntrarAsync(alvo.Email, PalavraPasseTemporaria);
        using var entradaAntiga = await host.EntrarAsync(alvo.Email, HostApi.PalavraPasseDeTeste);
        Assert.Equal(200, (int)entradaNova.StatusCode);
        Assert.Equal(401, (int)entradaAntiga.StatusCode);
        Assert.DoesNotContain(host.Logs.Registos, r => r.Mensagem.Contains(PalavraPasseTemporaria, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(CasosPalavraPasse))]
    public async Task RedefinirPalavraPasse_PorCaso_Responde400Ou404(string sgbd, PalavraPasseRecusada caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var antes = (await host.LerUtilizadorAsync(alvo.Id))!;
        var (id, palavraPasse) = caso switch
        {
            PalavraPasseRecusada.Nula => (alvo.Id, (string?)null),
            PalavraPasseRecusada.Curta => (alvo.Id, "curta"),
            _ => (Guid.NewGuid(), PalavraPasseTemporaria),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{id}/palavra-passe", acesso, corpo: HostApi.CorpoRedefinirPalavraPasse(palavraPasse));

        if (caso == PalavraPasseRecusada.Inexistente)
        {
            Assert.Equal(404, (int)resposta.StatusCode);
        }
        else
        {
            await HostApi.ConferirProblemaAsync(resposta, 400, caso == PalavraPasseRecusada.Nula ? "Indique a palavra-passe." : "A palavra-passe deve ter pelo menos 12 caracteres.");
        }

        var depois = (await host.LerUtilizadorAsync(alvo.Id))!;
        Assert.Equal(antes.HashPalavraPasse, depois.HashPalavraPasse);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(CasosComEmpresa))]
    public async Task RedefinirPalavraPasse_PeloAdministradorInstalacao_EventoSemEmpresa(string sgbd, bool comEmpresa)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var empresa = comEmpresa ? (await host.CriarEmpresaAsync(administrador.Id)).ToString() : null;
        var alvo = await host.CriarUtilizadorAsync();

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}/palavra-passe", acesso, empresa, HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        Assert.Equal(200, (int)resposta.StatusCode);
        var evento = Assert.Single(await host.LerRegistosAsync(r => r.Accao == "Seguranca.PalavraPasseRedefinida" && r.AfectadoId == alvo.Id));
        var registos = await host.LerRegistosAsync(r => r.Correlacao == evento.Correlacao);
        Assert.Equal(2, registos.Count);
        var alteracao = Assert.Single(registos, r => r.Accao == "Alteracao");
        Assert.Equal(((Guid?)alvo.Id, (Guid?)null, (Guid?)administrador.Id), (alteracao.EntidadeId, alteracao.EmpresaId, alteracao.AutorId));
        Assert.Equal(((Guid?)null, (Guid?)administrador.Id, alteracao.Momento), (evento.EmpresaId, evento.AutorId, evento.Momento));
        Assert.Equal("{}", evento.Dados);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RedefinirPalavraPasse_RecusadaPeloIdentity_NadaPorGravar(string sgbd)
    {
        var fim = new GravarNoFim();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IStartupFilter>(fim));
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var alvo = await host.CriarUtilizadorAsync();
        var semArroba = $"{Guid.NewGuid():N}.exemplo.test";
        await host.AlterarNaBaseAsync<Utilizador>(alvo.Id, u =>
        {
            u.Property(x => x.Email).CurrentValue = semArroba;
            u.Property(x => x.EmailNormalizado).CurrentValue = semArroba.ToUpperInvariant();
        });
        var antes = (await host.LerUtilizadorAsync(alvo.Id))!;

        using var resposta = await host.PedidoAsync(HttpMethod.Put, $"{Rota}/{alvo.Id}/palavra-passe", acesso, corpo: HostApi.CorpoRedefinirPalavraPasse(PalavraPasseTemporaria));

        Assert.Equal(400, (int)resposta.StatusCode);
        fim.ExigirSemFalha();
        var depois = (await host.LerUtilizadorAsync(alvo.Id))!;

        // Sem Assert.Equal: a mensagem de falha mostraria o hash e o carimbo.
        Assert.True(antes.HashPalavraPasse == depois.HashPalavraPasse, "A palavra-passe recusada foi gravada: o hash mudou.");
        Assert.True(antes.CarimboSeguranca == depois.CarimboSeguranca, "A redefinição recusada foi gravada: o carimbo mudou.");
        Assert.Equal(antes.Versao, depois.Versao);
        Assert.Empty(await host.LerRegistosAsync(r => r.Accao == "Seguranca.PalavraPasseRedefinida" && r.AfectadoId == alvo.Id));
    }
}

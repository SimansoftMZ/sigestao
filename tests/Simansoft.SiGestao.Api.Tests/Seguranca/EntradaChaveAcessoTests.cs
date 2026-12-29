using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Passkeys;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class EntradaChaveAcessoTests(ContentoresSgbd contentores)
{
    public enum Operacao
    {
        Opcoes,
        Entrar,
    }

    public enum EstadoMau
    {
        Reutilizado,
        Expirado,
        Alterado,
        DoRegisto,
    }

    public enum Desconhecida
    {
        NuncaRegistada,
        Apagada,
    }

    public enum Contadores
    {
        Igual,
        Menor,
        Zero,
    }

    public enum Copia
    {
        ApenasElegivel,
        ElegivelECopiada,
    }

    public enum Incompleto
    {
        SemCredencial,
        SemEstado,
    }

    public enum Mal
    {
        SemResponse,
        ResponseNaoObjecto,
        AssinaturaNaoBase64Url,
        AssinaturaComprimentoErrado,
        DadosAutenticadorTruncados,
        ClientDataNaoJson,
        RawIdNaoBase64Url,
        RawIdGrande,
    }

    private const string Origem = "https://app.exemplo.co.mz";
    private const string RotaOpcoes = "/v1/seguranca/autenticacao/chave-acesso/opcoes";
    private const string RotaChaves = "/v1/seguranca/eu/chaves-acesso";
    private const string RotaPalavraPasse = "/v1/seguranca/eu/palavra-passe";
    private const string RotaSessaoRecente = "/v1/teste/sessao-recente";
    private const string MensagemForma = "Esta forma de entrar não está configurada nesta instalação.";
    private const string MensagemIncompleto = "Indique a credencial e o estado.";
    private const string UltimaForma = "A conta tem de ficar com pelo menos uma forma de entrar.";
    private const string Ip = "203.0.113.60";

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosOperacao => Sgbds.Com(Operacao.Opcoes, Operacao.Entrar);

    public static IEnumerable<TheoryDataRow<string, EstadoMau>> CasosEstadoMau => Sgbds.Com(EstadoMau.Reutilizado, EstadoMau.Expirado, EstadoMau.Alterado, EstadoMau.DoRegisto);

    public static IEnumerable<TheoryDataRow<string, Desconhecida>> CasosDesconhecida => Sgbds.Com(Desconhecida.NuncaRegistada, Desconhecida.Apagada);

    public static IEnumerable<TheoryDataRow<string, Contadores>> CasosContador => Sgbds.Com(Contadores.Igual, Contadores.Menor, Contadores.Zero);

    public static IEnumerable<TheoryDataRow<string, Copia>> CasosCopia => Sgbds.Com(Copia.ApenasElegivel, Copia.ElegivelECopiada);

    public static IEnumerable<TheoryDataRow<string, Incompleto>> CasosIncompleto => Sgbds.Com(Incompleto.SemCredencial, Incompleto.SemEstado);

    public static IEnumerable<TheoryDataRow<string, Mal>> CasosMal => Sgbds.Com(Enum.GetValues<Mal>());

    // Estado de entrada forjado com o propósito da entrada e o tempo dado (negativo = já expirado); não mexe no relógio do host (#143).
    private static string Forjar(HostApi host, TimeSpan validade) =>
        host.Servicos.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector(AutenticacaoEndpoints.PropositoEntradaChaveAcesso).ToTimeLimitedDataProtector()
            .Protect("estado-forjado", DateTimeOffset.UtcNow.Add(validade));

    private Task<HostApi> CriarAsync(string sgbd, IReadOnlyDictionary<string, string?>? configuracao = null) =>
        HostApi.CriarAsync(contentores, sgbd, configuracao: configuracao ?? HostApi.ConfiguracaoFormasEntrada);

    // Cria o utilizador, entra com a palavra-passe e regista uma chave com o contador dado.
    private static async Task<Conta> RegistarAsync(HostApi host, long contador = 5, bool elegivel = false)
    {
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var autenticador = new AutenticadorPasskeyFalso(Origem) { Contador = contador, ElegivelCopia = elegivel };
        using var resposta = await host.RegistarChaveAcessoAsync(acesso, autenticador, "Chave");
        Assert.Equal(201, (int)resposta.StatusCode);
        var chave = Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id));
        return new Conta(utilizador, acesso, autenticador, chave.Id);
    }

    private static readonly string[] Categorias =
    [
        "credencial mal formada", "estado inválido", "asserção recusada", "origem recusada",
        "estado já usado", "conta que não pode entrar", "contador que não sobe", "corrida",
    ];

    // Desde «antes», um só registo com categoria, com o nível dado e uma das categorias esperadas.
    private static void ConferirRegisto(HostApi host, int antes, LogLevel nivel, params string[] esperadas)
    {
        var registo = Assert.Single(host.Logs.PorNivel.Skip(antes), r => Categorias.Any(c => r.Mensagem.Contains(c, StringComparison.Ordinal)));
        Assert.Equal(nivel, registo.Nivel);
        Assert.Contains(esperadas, c => registo.Mensagem.Contains(c, StringComparison.Ordinal));
    }

    private static async Task ConferirNaoAceiteAsync(HttpResponseMessage resposta) =>
        await HostApi.ConferirProblemaAsync(resposta, 401, ChavesAcessoEndpoints.MensagemNaoAceite);

    private static string AdulterarMeio(string texto)
    {
        var meio = texto.Length / 2;
        return texto[..meio] + (texto[meio] == 'A' ? 'B' : 'A') + texto[(meio + 1)..];
    }

    // Troca um carácter do meio da assinatura por outro.
    private static string AdulterarAssinatura(string assercao)
    {
        var raiz = JsonNode.Parse(assercao)!.AsObject();
        var resposta = raiz["response"]!.AsObject();
        resposta["signature"] = AdulterarMeio(resposta["signature"]!.GetValue<string>());
        return raiz.ToJsonString();
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Opcoes_Anonimo_DevolveOpcoesSemCredenciais(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);

        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync();

        using var documento = JsonDocument.Parse(opcoes);
        var raiz = documento.RootElement;
        Assert.Equal("exemplo.co.mz", raiz.GetProperty("rpId").GetString());
        Assert.False(string.IsNullOrEmpty(raiz.GetProperty("challenge").GetString()));
        Assert.Equal("required", raiz.GetProperty("userVerification").GetString());
        Assert.True(!raiz.TryGetProperty("allowCredentials", out var permitidas) || permitidas.GetArrayLength() == 0);
        Assert.Equal(300000, raiz.GetProperty("timeout").GetInt32());
        Assert.False(string.IsNullOrEmpty(estado));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Opcoes_OnzePedidosNoMinuto_Passam(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);

        for (var i = 0; i < 11; i++)
        {
            using var resposta = await host.OpcoesEntradaChaveAcessoAsync(Ip);
            Assert.Equal(200, (int)resposta.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(CasosOperacao))]
    public async Task ChaveAcesso_SemConfiguracao_Responde404(string sgbd, Operacao operacao)
    {
        await using var host = await CriarAsync(sgbd, new Dictionary<string, string?>());

        using var resposta = operacao == Operacao.Opcoes
            ? await host.OpcoesEntradaChaveAcessoAsync()
            : await host.EntrarChaveAcessoAsync("{}", "estado");

        await HostApi.ConferirProblemaAsync(resposta, 404, MensagemForma);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_AssercaoValida_DevolveTokensEActualizaChave(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host, contador: 5, elegivel: true);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        autenticador.Copiada = true;

        using var resposta = await host.EntrarChaveAcessoAsync(autenticador);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var tokens = await HostApi.LerAsync(resposta);
        var acesso = tokens.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(tokens.RootElement.GetProperty("refreshToken").GetString()));
        var chave = Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id));
        Assert.Equal(conta.ChaveId, chave.Id);
        Assert.Equal(6, chave.Contador);
        Assert.True(chave.ComCopia);
        Assert.True(chave.UtilizadorVerificado);
        Assert.NotNull(chave.UltimaUtilizacaoEm);
        Assert.True(Math.Abs((chave.UltimaUtilizacaoEm.Value - host.Relogio.Agora.UtcDateTime).TotalSeconds) < 1);
        using var recente = await host.PedidoAsync(HttpMethod.Get, RotaSessaoRecente, acesso);
        Assert.Equal(200, (int)recente.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosEstadoMau))]
    public async Task Entrar_EstadoInvalido_Responde401EConta(string sgbd, EstadoMau caso)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        var (opcoes, real) = await host.ObterOpcoesEntradaChaveAcessoAsync();
        var estado = caso switch
        {
            EstadoMau.Expirado => Forjar(host, TimeSpan.FromMinutes(-1)),
            EstadoMau.Alterado => AdulterarMeio(real),
            EstadoMau.DoRegisto => (await host.OpcoesChaveAcessoAsync(conta.Acesso)).Estado,
            _ => real,
        };
        if (caso == EstadoMau.Reutilizado)
        {
            using var primeira = await host.EntrarChaveAcessoAsync(autenticador.CriarAssercao(opcoes), estado);
            Assert.Equal(200, (int)primeira.StatusCode);
            autenticador.Contador = 7;
        }

        var antes = host.Logs.PorNivel.Count;
        using var resposta = await host.EntrarChaveAcessoAsync(autenticador.CriarAssercao(opcoes), estado);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Information, caso == EstadoMau.Reutilizado ? "estado já usado" : "estado inválido");
        Assert.Equal(caso == EstadoMau.Reutilizado ? 6 : 5, Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id)).Contador);
    }

    [Theory]
    [MemberData(nameof(CasosDesconhecida))]
    public async Task Entrar_CredencialDesconhecida_Responde401EConta(string sgbd, Desconhecida caso)
    {
        await using var host = await CriarAsync(sgbd);
        Conta conta;
        if (caso == Desconhecida.Apagada)
        {
            conta = await RegistarAsync(host);
            using var apagada = await host.PedidoAsync(HttpMethod.Delete, $"{RotaChaves}/{conta.ChaveId}", conta.Acesso);
            Assert.Equal(200, (int)apagada.StatusCode);
        }
        else
        {
            var utilizador = await host.CriarUtilizadorAsync();
            var (acesso, _) = await host.ObterTokensAsync(utilizador);
            var autenticador = new AutenticadorPasskeyFalso(Origem);
            autenticador.CriarCredencial((await host.OpcoesChaveAcessoAsync(acesso)).Opcoes);
            conta = new Conta(utilizador, acesso, autenticador, Guid.Empty);
        }

        using var autenticadorUsado = conta.Autenticador;
        autenticadorUsado.Contador = 6;

        var antes = host.Logs.PorNivel.Count;
        using var resposta = await host.EntrarChaveAcessoAsync(autenticadorUsado);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Information, "asserção recusada");
        Assert.Empty(await host.LerChavesAcessoAsync(conta.Utilizador.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_AssinaturaAlterada_Responde401EConta(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync();

        var antes = host.Logs.PorNivel.Count;
        using var resposta = await host.EntrarChaveAcessoAsync(AdulterarAssinatura(autenticador.CriarAssercao(opcoes)), estado);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Information, "asserção recusada");
        Assert.Equal(5, Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id)).Contador);
    }

    private static string Deformar(string assercao, Mal caso)
    {
        var raiz = JsonNode.Parse(assercao)!.AsObject();
        var resposta = raiz["response"]!.AsObject();
        switch (caso)
        {
            case Mal.SemResponse:
                raiz.Remove("response");
                break;
            case Mal.ResponseNaoObjecto:
                raiz["response"] = "texto";
                break;
            case Mal.AssinaturaNaoBase64Url:
                resposta["signature"] = "@@@não é base64url!!!";
                break;
            case Mal.AssinaturaComprimentoErrado:
                // Corta bytes e volta a codificar: cortar o texto deixa muitas vezes de dar base64url válido.
                resposta["signature"] = Base64Url.EncodeToString(Base64Url.DecodeFromChars(resposta["signature"]!.GetValue<string>()).AsSpan()[..^3]);
                break;
            case Mal.DadosAutenticadorTruncados:
                resposta["authenticatorData"] = Base64Url.EncodeToString(Base64Url.DecodeFromChars(resposta["authenticatorData"]!.GetValue<string>()).AsSpan(0, 10));
                break;
            case Mal.ClientDataNaoJson:
                resposta["clientDataJSON"] = Base64Url.EncodeToString("isto não é JSON"u8);
                break;
            case Mal.RawIdNaoBase64Url:
                raiz["rawId"] = "@@@não é base64url!!!";
                break;
            default:
                raiz["rawId"] = Base64Url.EncodeToString(new byte[1025]);
                break;
        }

        return raiz.ToJsonString();
    }

    // Põe 19 falhas no contador do IP; a próxima falha real é a 20.ª e a seguinte já responde 429.
    private static void PorDezanoveFalhas(HostApi host)
    {
        var contador = host.Servicos.GetRequiredService<LimitesPedidos>().FalhasEntrada;
        for (var i = 0; i < 19; i++)
        {
            contador.Reservar(ChaveIp.De(IPAddress.Parse(Ip)), out _)!.Contar();
        }
    }

    private static async Task ConferirContouAsync(HostApi host)
    {
        using var seguinte = await host.EntrarChaveAcessoAsync("{}", "estado-invalido", Ip);
        Assert.Equal(429, (int)seguinte.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosMal))]
    public async Task Entrar_CredencialMalFormada_Responde401EConta(string sgbd, Mal caso)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync(Ip);
        var assercao = Deformar(autenticador.CriarAssercao(opcoes), caso);
        PorDezanoveFalhas(host);

        var antes = host.Logs.PorNivel.Count;
        using var resposta = await host.EntrarChaveAcessoAsync(assercao, estado, Ip);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Information, caso is Mal.AssinaturaComprimentoErrado or Mal.DadosAutenticadorTruncados or Mal.ClientDataNaoJson ? "asserção recusada" : "credencial mal formada");
        await ConferirContouAsync(host);
        Assert.Equal(5, Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id)).Contador);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_RpIdErrado_Responde401EConta(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync(Ip);
        var raiz = JsonNode.Parse(opcoes)!.AsObject();
        raiz["rpId"] = "outro.co.mz";
        var assercao = autenticador.CriarAssercao(raiz.ToJsonString());
        PorDezanoveFalhas(host);

        var antes = host.Logs.PorNivel.Count;
        using var resposta = await host.EntrarChaveAcessoAsync(assercao, estado, Ip);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Information, "asserção recusada");
        await ConferirContouAsync(host);
        Assert.Equal(5, Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id)).Contador);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_CredencialDeOutroUtilizador_Responde401EConta(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var a = await RegistarAsync(host);
        var b = await RegistarAsync(host);
        using var autenticadorA = a.Autenticador;
        using var autenticadorB = b.Autenticador;
        autenticadorA.Contador = 6;
        autenticadorB.Contador = 6;
        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync(Ip);
        var assercaoA = JsonNode.Parse(autenticadorA.CriarAssercao(opcoes))!.AsObject();
        var handleB = JsonNode.Parse(autenticadorB.CriarAssercao(opcoes))!["response"]!["userHandle"]!.GetValue<string>();
        assercaoA["response"]!["userHandle"] = handleB;
        PorDezanoveFalhas(host);

        using var resposta = await host.EntrarChaveAcessoAsync(assercaoA.ToJsonString(), estado, Ip);

        await ConferirNaoAceiteAsync(resposta);
        await ConferirContouAsync(host);
        Assert.Equal(5, Assert.Single(await host.LerChavesAcessoAsync(a.Utilizador.Id)).Contador);
        Assert.Equal(5, Assert.Single(await host.LerChavesAcessoAsync(b.Utilizador.Id)).Contador);
    }

    [Theory]
    [MemberData(nameof(CasosContador))]
    public async Task Entrar_ContadorNaoSobe_Responde401ENaoActualiza(string sgbd, Contadores caso)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host, contador: 5);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = caso switch
        {
            Contadores.Igual => 5,
            Contadores.Menor => 4,
            _ => 0,
        };

        var antes = host.Logs.PorNivel.Count;
        using var resposta = await host.EntrarChaveAcessoAsync(autenticador);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Information, "asserção recusada");
        var chave = Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id));
        Assert.Equal(5, chave.Contador);
        Assert.Null(chave.UltimaUtilizacaoEm);
    }

    [Theory]
    [MemberData(nameof(CasosCopia))]
    public async Task Entrar_ContadorZeroSincronizada_EntraDuasVezes(string sgbd, Copia caso)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host, contador: 0, elegivel: true);
        using var autenticador = conta.Autenticador;
        autenticador.Copiada = caso == Copia.ElegivelECopiada;

        for (var i = 0; i < 2; i++)
        {
            using var resposta = await host.EntrarChaveAcessoAsync(autenticador);
            Assert.Equal(200, (int)resposta.StatusCode);
        }

        var chave = Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id));
        Assert.Equal(0, chave.Contador);
        Assert.Equal(caso == Copia.ElegivelECopiada, chave.ComCopia);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_UtilizadorInactivo_Responde401EConta(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        await host.DesactivarAsync(conta.Utilizador.Id);
        autenticador.Contador = 6;

        var antes = host.Logs.PorNivel.Count;
        using var resposta = await host.EntrarChaveAcessoAsync(autenticador);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Information, "conta que não pode entrar");
        Assert.Equal(5, Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id)).Contador);
    }

    [Theory]
    [MemberData(nameof(CasosIncompleto))]
    public async Task Entrar_CorpoIncompleto_Responde400SemContar(string sgbd, Incompleto caso)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync(Ip);
        var assercao = autenticador.CriarAssercao(opcoes);

        for (var i = 0; i < 20; i++)
        {
            using var incompleta = caso == Incompleto.SemCredencial
                ? await host.EntrarChaveAcessoAsync(null, estado, Ip)
                : await host.EntrarChaveAcessoAsync(assercao, null, Ip);
            await HostApi.ConferirProblemaAsync(incompleta, 400, MensagemIncompleto);
        }

        using var valida = await host.EntrarChaveAcessoAsync(assercao, estado, Ip);
        Assert.Equal(200, (int)valida.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_ContaBloqueada_EntraSemMexerNoBloqueio(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        await host.BloquearAsync(conta.Utilizador.Id);
        var antes = (await host.LerUtilizadorAsync(conta.Utilizador.Id))!;
        autenticador.Contador = 6;

        using var resposta = await host.EntrarChaveAcessoAsync(autenticador);

        Assert.Equal(200, (int)resposta.StatusCode);
        var depois = (await host.LerUtilizadorAsync(conta.Utilizador.Id))!;
        Assert.NotNull(antes.BloqueadoAte);
        Assert.Equal(antes.BloqueadoAte, depois.BloqueadoAte);
        Assert.Equal(5, depois.TentativasFalhadas);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_FalhasComChaveDoUtilizador_NaoBloqueiamConta(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        for (var i = 0; i < 5; i++)
        {
            var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync();
            using var falha = await host.EntrarChaveAcessoAsync(AdulterarAssinatura(autenticador.CriarAssercao(opcoes)), estado);
            await ConferirNaoAceiteAsync(falha);
        }

        var lido = (await host.LerUtilizadorAsync(conta.Utilizador.Id))!;
        Assert.Equal(0, lido.TentativasFalhadas);
        Assert.Null(lido.BloqueadoAte);
        using var certa = await host.EntrarAsync(conta.Utilizador.Email, HostApi.PalavraPasseDeTeste);
        Assert.Equal(200, (int)certa.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_PalavraPasseTemporaria_SoValeNoQuePermite(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        await host.LigarMudarPalavraPasseAsync(conta.Utilizador.Id);
        autenticador.Contador = 6;

        using var resposta = await host.EntrarChaveAcessoAsync(autenticador);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var tokens = await HostApi.LerAsync(resposta);
        var acesso = tokens.RootElement.GetProperty("accessToken").GetString()!;
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        using var chaves = await host.PedidoAsync(HttpMethod.Get, RotaChaves, acesso);
        Assert.Equal(200, (int)eu.StatusCode);
        Assert.Equal(403, (int)chaves.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_DuasAssercoesSimultaneasComMesmoContador_SoUmaEntra(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host, contador: 5);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        var (opcoesA, estadoA) = await host.ObterOpcoesEntradaChaveAcessoAsync();
        var (opcoesB, estadoB) = await host.ObterOpcoesEntradaChaveAcessoAsync();
        var assercaoA = autenticador.CriarAssercao(opcoesA);
        var assercaoB = autenticador.CriarAssercao(opcoesB);
        var antes = host.Logs.PorNivel.Count;

        var estados = await Task.WhenAll(
            Task.Run(async () =>
            {
                using var r = await host.EntrarChaveAcessoAsync(assercaoA, estadoA);
                return (int)r.StatusCode;
            }),
            Task.Run(async () =>
            {
                using var r = await host.EntrarChaveAcessoAsync(assercaoB, estadoB);
                return (int)r.StatusCode;
            }));

        Assert.Equal(1, estados.Count(e => e == 200));
        Assert.Equal(1, estados.Count(e => e == 401));
        ConferirRegisto(host, antes, LogLevel.Information, "asserção recusada", "contador que não sobe", "corrida");
        Assert.Equal(6, Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id)).Contador);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_OrigemForaDaLista_Responde401ContaEAvisa(string sgbd)
    {
        // A chave regista-se num host; a entrada faz-se noutro, na mesma base, que não aceita essa origem.
        await using var registo = await CriarAsync(sgbd);
        var conta = await RegistarAsync(registo);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        var configuracao = HostApi.ConfiguracaoFormasEntrada
            .Where(p => !p.Key.StartsWith("Identidade:Passkeys:Origens:", StringComparison.Ordinal))
            .ToDictionary(p => p.Key, p => p.Value);
        configuracao["Identidade:Passkeys:Origens:0"] = "https://outra.exemplo.co.mz";
        await using var host = await CriarAsync(sgbd, configuracao);
        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync(Ip);
        var assercao = autenticador.CriarAssercao(opcoes);
        PorDezanoveFalhas(host);
        var antes = host.Logs.PorNivel.Count;

        using var resposta = await host.EntrarChaveAcessoAsync(assercao, estado, Ip);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Warning, "origem recusada");
        Assert.Single(host.Logs.AvisosDesde(antes));
        Assert.All(host.Logs.PorNivel.Skip(antes), r => Assert.DoesNotContain(Origem, r.Mensagem, StringComparison.Ordinal));
        await ConferirContouAsync(host);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_ChaveAlteradaAntesDeGravar_RegistaCorrida(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            s => s.AddSingleton<IInterceptor>(interceptor),
            configuracao: HostApi.ConfiguracaoFormasEntrada);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        autenticador.Contador = 6;
        // Entre a leitura e a gravação da entrada, o dono renomeia a chave: a Versao muda.
        interceptor.Armar<ChaveAcesso>(EntityState.Modified, async _ =>
        {
            using var renomear = await host.PedidoAsync(HttpMethod.Put, $"{RotaChaves}/{conta.ChaveId}", conta.Acesso, corpo: HostApi.CorpoRenomearChaveAcesso("Outro nome"));
            Assert.Equal(200, (int)renomear.StatusCode);
        });
        var antes = host.Logs.PorNivel.Count;

        using var resposta = await host.EntrarChaveAcessoAsync(autenticador);

        await ConferirNaoAceiteAsync(resposta);
        ConferirRegisto(host, antes, LogLevel.Information, "corrida");
        var chave = Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id));
        Assert.Equal("Outro nome", chave.Nome);
        Assert.Equal(5, chave.Contador);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_Logs_SemEstadoNemAssercao(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        var segredos = new List<string>();
        autenticador.Contador = 6;
        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync();
        var assercao = autenticador.CriarAssercao(opcoes);
        segredos.Add(estado);
        using (var documento = JsonDocument.Parse(assercao))
        {
            var resposta = documento.RootElement.GetProperty("response");
            segredos.Add(resposta.GetProperty("clientDataJSON").GetString()!);
            segredos.Add(resposta.GetProperty("authenticatorData").GetString()!);
            segredos.Add(resposta.GetProperty("signature").GetString()!);
        }

        using (var entrou = await host.EntrarChaveAcessoAsync(assercao, estado))
        {
            Assert.Equal(200, (int)entrou.StatusCode);
        }

        using (var repetida = await host.EntrarChaveAcessoAsync(assercao, estado))
        {
            Assert.Equal(401, (int)repetida.StatusCode);
        }

        autenticador.Contador = 7;
        var (opcoes2, estado2) = await host.ObterOpcoesEntradaChaveAcessoAsync();
        var adulterada = AdulterarAssinatura(autenticador.CriarAssercao(opcoes2));
        segredos.Add(estado2);
        using (var recusada = await host.EntrarChaveAcessoAsync(adulterada, estado2))
        {
            Assert.Equal(401, (int)recusada.StatusCode);
        }

        using (var documento = JsonDocument.Parse(adulterada))
        {
            segredos.Add(documento.RootElement.GetProperty("response").GetProperty("signature").GetString()!);
        }

        Assert.NotEmpty(host.Logs.Registos);
        foreach (var (mensagem, excepcao) in host.Logs.Registos)
        {
            var texto = $"{mensagem} {excepcao}";
            Assert.All(segredos, s => Assert.DoesNotContain(s, texto, StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task FormasEntrada_SoChaveAcesso_EntraEApagarDa409(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var conta = await RegistarAsync(host);
        using var autenticador = conta.Autenticador;
        using (var retirada = await host.PedidoAsync(
            HttpMethod.Delete,
            RotaPalavraPasse,
            conta.Acesso,
            corpo: JsonContent.Create(new PedidoRetirarPalavraPasse(HostApi.PalavraPasseDeTeste), SiGestaoJsonContext.Default.PedidoRetirarPalavraPasse)))
        {
            Assert.Equal(200, (int)retirada.StatusCode);
        }

        using (var comPalavraPasse = await host.EntrarAsync(conta.Utilizador.Email, HostApi.PalavraPasseDeTeste))
        {
            Assert.Equal(401, (int)comPalavraPasse.StatusCode);
        }

        autenticador.Contador = 6;
        using var entrou = await host.EntrarChaveAcessoAsync(autenticador);
        Assert.Equal(200, (int)entrou.StatusCode);
        using var tokens = await HostApi.LerAsync(entrou);
        var acesso = tokens.RootElement.GetProperty("accessToken").GetString()!;

        using var apagar = await host.PedidoAsync(HttpMethod.Delete, $"{RotaChaves}/{conta.ChaveId}", acesso);

        await HostApi.ConferirProblemaAsync(apagar, 409, UltimaForma);
        Assert.Equal(conta.ChaveId, Assert.Single(await host.LerChavesAcessoAsync(conta.Utilizador.Id)).Id);
    }

    private sealed record Conta(Utilizador Utilizador, string Acesso, AutenticadorPasskeyFalso Autenticador, Guid ChaveId);
}

public class ContadorAceiteTests
{
    [Theory]
    [InlineData(0u, 0L, true)]
    [InlineData(1u, 0L, true)]
    [InlineData(6u, 5L, true)]
    [InlineData(5u, 5L, false)]
    [InlineData(4u, 5L, false)]
    [InlineData(0u, 5L, false)]
    public void ContadorAceite_Casos_SegueARegraDaSeccao6(uint novo, long guardado, bool esperado) =>
        Assert.Equal(esperado, AutenticacaoEndpoints.ContadorAceite(novo, guardado));
}

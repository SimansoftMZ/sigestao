using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class RegistoExternoTests(ContentoresSgbd contentores)
{
    public enum SemDireito
    {
        GoogleOutroDominioSemHd,
        MicrosoftSemXmsEdov,
        ContaPorConfirmar,
        LoginRemovido,
    }

    public enum Nomes
    {
        SoNoToken,
        SoNoPedido,
        NosDois,
        Nenhum,
    }

    public enum ParExistente
    {
        ActivoDeOutraConta,
        Removido,
    }

    public enum TokenMau
    {
        Alterado,
        Expirado,
        PropositoDoNonce,
    }

    private const string RotaConcluir = "/v1/seguranca/registo/concluir";
    private const string MensagemNaoAssociada = "Esta conta externa não está associada. Entre de outra forma e associe-a, ou registe-se.";
    private const string MensagemCampos = "Indique o fornecedor, o token e o nonce.";
    private const string MensagemTokenInvalido = "O link de registo é inválido ou expirou.";
    private const string MensagemPalavraPasse = "O registo com um fornecedor não leva palavra-passe.";
    private const string MensagemIncompleto = "Indique o nome e os dados da empresa (nome, país, número fiscal e fuso).";
    private const string MensagemLoginExistente = "Esta conta externa já foi associada a uma conta. Entre de outra forma.";
    private const string MensagemContaExistente = "Já existe uma conta com este email: entre, ou recupere a palavra-passe.";
    private const string IpFalhas = "203.0.113.70";

    private static int _contadorIp;

    public static IEnumerable<TheoryDataRow<string, string>> CasosFornecedor => Sgbds.Com("Google", "Apple", "Microsoft");

    public static IEnumerable<TheoryDataRow<string, SemDireito>> CasosSemDireito =>
        Sgbds.Com(SemDireito.GoogleOutroDominioSemHd, SemDireito.MicrosoftSemXmsEdov, SemDireito.ContaPorConfirmar, SemDireito.LoginRemovido);

    public static IEnumerable<TheoryDataRow<string, Nomes>> CasosNomes => Sgbds.Com(Nomes.SoNoToken, Nomes.SoNoPedido, Nomes.NosDois, Nomes.Nenhum);

    public static IEnumerable<TheoryDataRow<string, ParExistente>> CasosParExistente => Sgbds.Com(ParExistente.ActivoDeOutraConta, ParExistente.Removido);

    public static IEnumerable<TheoryDataRow<string, TokenMau>> CasosTokenMau => Sgbds.Com(TokenMau.Alterado, TokenMau.Expirado, TokenMau.PropositoDoNonce);

    private sealed record Conta(string Fornecedor, string Chave, string Sub, Dictionary<string, object> Afirmacoes);

    // Conta de um fornecedor com email garantido; a Microsoft leva a chave «{tid}:{oid}».
    private static Conta NovaConta(string fornecedor, params (string Nome, object Valor)[] afirmacoes)
    {
        var extras = afirmacoes.ToDictionary(a => a.Nome, a => a.Valor);
        if (fornecedor != "Microsoft")
        {
            var sub = Guid.NewGuid().ToString("N");
            return new Conta(fornecedor, sub, sub, extras);
        }

        var oid = Guid.NewGuid().ToString("D");
        extras["oid"] = oid;
        return new Conta(fornecedor, $"{HostApi.InquilinoMicrosoftDeTeste}:{oid}", Guid.NewGuid().ToString("N"), extras);
    }

    private static Conta ContaGarantida(string fornecedor) => fornecedor switch
    {
        "Google" => NovaConta(fornecedor, ("email_verified", true)),
        "Apple" => NovaConta(fornecedor, ("email_verified", "true")),
        _ => NovaConta(fornecedor, ("xms_edov", true)),
    };

    // Todos os `sub` e emails são novos: a base é partilhada entre hosts da mesma classe.
    private static string Gmail() => $"{Guid.NewGuid():N}@gmail.com";

    private static string NovoIp()
    {
        var n = Interlocked.Increment(ref _contadorIp);
        return $"198.52.{n / 250 % 250}.{n % 250 + 1}";
    }

    private static Dictionary<string, string?> Configuracao(bool semGoogle = false)
    {
        var chaves = HostApi.ConfiguracaoFormasEntrada
            .Where(p => !semGoogle || !p.Key.StartsWith("Identidade:Externos:Google:", StringComparison.Ordinal))
            .ToDictionary(p => p.Key, p => p.Value);
        chaves["Identidade:AutoRegisto"] = "true";
        return chaves;
    }

    private Task<HostApi> CriarAsync(string sgbd, bool semGoogle = false, IInterceptor? interceptor = null) =>
        HostApi.CriarAsync(
            contentores,
            sgbd,
            interceptor is null ? null : s => s.AddSingleton(interceptor),
            configuracao: Configuracao(semGoogle));

    // Pede um nonce, emite o token do fornecedor com ele e envia a entrada.
    private static async Task<HttpResponseMessage> EntrarAsync(HostApi host, Conta conta, string? email, string? nome = null, string? ip = null)
    {
        var nonce = await host.NonceAsync();
        return await host.EntrarExternoAsync(conta.Fornecedor, host.TokenOidc(conta.Fornecedor, nonce, conta.Sub, email, conta.Afirmacoes), nonce, ip ?? NovoIp(), nome);
    }

    private static void PorFalhas(HostApi host, int vezes)
    {
        var contador = host.Servicos.GetRequiredService<LimitesPedidos>().FalhasEntrada;
        for (var i = 0; i < vezes; i++)
        {
            contador.Reservar(ChaveIp.De(IPAddress.Parse(IpFalhas)), out _)!.Contar();
        }
    }

    // Com 19 falhas postas, uma falha que contou é a 20.ª e o pedido seguinte responde 429; uma que não contou deixa-o passar (401).
    private static async Task<bool> ContouAsync(HostApi host)
    {
        using var seguinte = await host.EntrarExternoAsync("Google", "token-invalido", "nonce-invalido", IpFalhas);
        Assert.True(seguinte.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests, $"Estado inesperado: {(int)seguinte.StatusCode}");
        return seguinte.StatusCode == HttpStatusCode.TooManyRequests;
    }

    private static async Task<RespostaRegistoExterno> LerRegistoAsync(HttpResponseMessage resposta)
    {
        Assert.Equal(202, (int)resposta.StatusCode);
        return JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaRegistoExterno)!;
    }

    private static Task<HttpResponseMessage> ConcluirAsync(HostApi host, PedidoConcluirRegisto pedido, string? ip = null)
    {
        var mensagem = new HttpRequestMessage(HttpMethod.Post, RotaConcluir) { Content = JsonContent.Create(pedido, SiGestaoJsonContext.Default.PedidoConcluirRegisto) };
        mensagem.Headers.Add(IpTeste.Cabecalho, ip ?? NovoIp());
        return host.Cliente.SendAsync(mensagem, TestContext.Current.CancellationToken);
    }

    // O token do fornecedor leva só o nome da empresa e o número fiscal do pedido; sem palavra-passe.
    private static PedidoConcluirRegisto Pedido(string token, string? nome = null, string? numeroFiscal = null, string? palavraPasse = null) =>
        new(token, nome, palavraPasse, "Empresa Nova", "PT", numeroFiscal ?? HostApi.NovoNumeroFiscal(), "Africa/Maputo");

    // Token que a entrada emitiria, sem passar pela entrada; o expirado forja-se com uma validade no passado.
    private static string Forjar(HostApi host, string email, string chave, string? nome = null, string fornecedor = "Google", TimeSpan? validade = null, string proposito = RegistoEndpoints.PropositoTokenExterno)
    {
        var json = JsonSerializer.Serialize(new DadosRegistoExterno(email, fornecedor, chave, nome), ApiJsonContext.Default.DadosRegistoExterno);
        return host.Servicos.GetRequiredService<IDataProtectionProvider>().CreateProtector(proposito).ToTimeLimitedDataProtector()
            .Protect(json, DateTimeOffset.UtcNow.Add(validade ?? TimeSpan.FromHours(24)));
    }

    private static string Alterar(string token) => token[..10] + (token[10] == 'A' ? 'B' : 'A') + token[11..];

    private static async Task<Utilizador?> LerContaAsync(HostApi host, string email)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var normalizado = email.ToUpperInvariant();
        return await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>().AsNoTracking()
            .FirstOrDefaultAsync(u => u.EmailNormalizado == normalizado, TestContext.Current.CancellationToken);
    }

    private static async Task GravarParRivalAsync(HostApi host, Guid donoId, string chave)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        contexto.Add(new LoginExterno(donoId, "Google", chave, null, host.Relogio.GetUtcNow().UtcDateTime));
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // Nada novo: nem a conta, nem o login do par, nem a empresa.
    private static async Task ConferirSemNadaAsync(HostApi host, string email, string chave, string numeroFiscal, int logins = 0)
    {
        Assert.Null(await LerContaAsync(host, email));
        Assert.Equal(logins, (await host.LerLoginsExternosAsync("Google", chave)).Count);
        Assert.Empty(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
    }

    [Theory]
    [MemberData(nameof(CasosFornecedor))]
    public async Task EntrarExterno_SemContaComRegistoLigado_Responde202ComToken(string sgbd, string fornecedor)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var conta = ContaGarantida(fornecedor);
        PorFalhas(host, 19);

        using var resposta = await EntrarAsync(host, conta, email, "Ana Externa", IpFalhas);

        var corpo = await LerRegistoAsync(resposta);
        Assert.False(string.IsNullOrEmpty(corpo.Token));
        Assert.Equal(email, corpo.Email);
        Assert.Equal("Ana Externa", corpo.Nome);
        Assert.Null(await LerContaAsync(host, email));
        Assert.Empty(await host.LerLoginsExternosAsync(fornecedor, conta.Chave));
        Assert.False(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(CasosSemDireito))]
    public async Task EntrarExterno_RegistoLigadoSemDireito_Responde401(string sgbd, SemDireito caso)
    {
        await using var host = await CriarAsync(sgbd);
        var email = caso == SemDireito.GoogleOutroDominioSemHd ? $"{Guid.NewGuid():N}@empresa.test" : Gmail();
        var conta = caso == SemDireito.MicrosoftSemXmsEdov ? NovaConta("Microsoft") : NovaConta("Google", ("email_verified", true));
        if (caso == SemDireito.ContaPorConfirmar)
        {
            await host.CriarUtilizadorAsync(email: email);
        }

        if (caso == SemDireito.LoginRemovido)
        {
            var dono = await host.CriarUtilizadorAsync();
            await host.GravarLoginExternoAsync(dono.Id, "Google", removido: true, chave: conta.Chave);
        }

        PorFalhas(host, 19);

        using var resposta = await EntrarAsync(host, conta, email, ip: IpFalhas);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemNaoAssociada);
        Assert.Equal(caso == SemDireito.ContaPorConfirmar ? 1 : 0, await host.ContarUtilizadoresAsync(email));
        Assert.Equal(caso == SemDireito.LoginRemovido ? 1 : 0, (await host.LerLoginsExternosAsync(conta.Fornecedor, conta.Chave)).Count);
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_NomeGrande_Responde400SemContar(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var conta = ContaGarantida("Google");
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, conta.Sub, email, conta.Afirmacoes);
        PorFalhas(host, 19);

        using var resposta = await host.EntrarExternoAsync("Google", token, nonce, IpFalhas, new string('n', 201));

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemCampos);
        // Sem contar nem gastar o nonce: a repetição, com um nome normal, ainda passa o limite e responde 202.
        using var repetida = await host.EntrarExternoAsync("Google", token, nonce, IpFalhas, "Ana");
        Assert.Equal(202, (int)repetida.StatusCode);
        Assert.Null(await LerContaAsync(host, email));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_TokenExterno_CriaContaComLoginEDevolveTokens(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var conta = ContaGarantida("Google");
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        using var entrada = await EntrarAsync(host, conta, email, "Ana Externa");
        var registo = await LerRegistoAsync(entrada);

        using var resposta = await ConcluirAsync(host, Pedido(registo.Token, numeroFiscal: numeroFiscal));

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        var acesso = corpo.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("refreshToken").GetString()));
        var criada = (await LerContaAsync(host, email))!;
        Assert.Equal("Ana Externa", criada.Nome);
        Assert.Null(criada.HashPalavraPasse);
        Assert.True(criada.EmailConfirmado);
        var login = Assert.Single(await host.LerLoginsExternosAsync(criada.Id));
        Assert.Equal("Google", login.Fornecedor);
        Assert.Equal(conta.Chave, System.Text.Encoding.UTF8.GetString(login.ChaveFornecedor));
        Assert.Equal(email, login.Email);
        Assert.Null(login.RemovidoEm);
        var empresa = Assert.Single(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
        var administrador = await host.PerfilAdministradorAsync(empresa.Id);
        Assert.Equal(administrador.Id, (await host.LerAcessoAsync(empresa.Id, criada.Id)).PerfilId);
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        Assert.Equal(200, (int)eu.StatusCode);
        // Com um nonce novo, o par já gravado entra pelo caso 2.
        using var seguinte = await EntrarAsync(host, conta, email);
        Assert.Equal(200, (int)seguinte.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosNomes))]
    public async Task Concluir_TokenExterno_NomeDoPedidoOuDoToken(string sgbd, Nomes caso)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var chave = Guid.NewGuid().ToString("N");
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var nomeToken = caso is Nomes.SoNoToken or Nomes.NosDois ? "Ana Token" : null;
        var nomePedido = caso is Nomes.SoNoPedido or Nomes.NosDois ? "Ana Pedido" : null;

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email, chave, nomeToken), nomePedido, numeroFiscal));

        if (caso == Nomes.Nenhum)
        {
            await HostApi.ConferirProblemaAsync(resposta, 400, MensagemIncompleto);
            await ConferirSemNadaAsync(host, email, chave, numeroFiscal);
            return;
        }

        Assert.Equal(200, (int)resposta.StatusCode);
        Assert.Equal(caso == Nomes.SoNoToken ? "Ana Token" : "Ana Pedido", (await LerContaAsync(host, email))!.Nome);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_TokenExternoComPalavraPasse_Responde400(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var chave = Guid.NewGuid().ToString("N");
        var numeroFiscal = HostApi.NovoNumeroFiscal();

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email, chave, "Ana"), numeroFiscal: numeroFiscal, palavraPasse: "palavra-passe-nova-123"));

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemPalavraPasse);
        await ConferirSemNadaAsync(host, email, chave, numeroFiscal);
    }

    [Theory]
    [MemberData(nameof(CasosParExistente))]
    public async Task Concluir_TokenExternoParExistente_Responde409(string sgbd, ParExistente caso)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var chave = Guid.NewGuid().ToString("N");
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var dono = await host.CriarUtilizadorAsync();
        var existente = await host.GravarLoginExternoAsync(dono.Id, "Google", removido: caso == ParExistente.Removido, chave: chave);

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email, chave, "Ana"), numeroFiscal: numeroFiscal));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemLoginExistente);
        await ConferirSemNadaAsync(host, email, chave, numeroFiscal, logins: 1);
        // A linha fica como estava: com o dono antigo e, se removida, removida.
        var linha = Assert.Single(await host.LerLoginsExternosAsync("Google", chave));
        Assert.Equal(existente.Id, linha.Id);
        Assert.Equal(dono.Id, linha.UtilizadorId);
        Assert.Equal(caso == ParExistente.Removido, linha.RemovidoEm is not null);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_TokenExternoParGravadoEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarAsync(sgbd, interceptor: interceptor);
        var email = Gmail();
        var chave = Guid.NewGuid().ToString("N");
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var rival = await host.CriarUtilizadorAsync();
        // Depois de criar a conta e antes de gravar o login, outro pedido grava o mesmo par.
        interceptor.Armar<Utilizador>(EntityState.Added, _ => GravarParRivalAsync(host, rival.Id, chave));

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email, chave, "Ana"), numeroFiscal: numeroFiscal));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemLoginExistente);
        await ConferirSemNadaAsync(host, email, chave, numeroFiscal, logins: 1);
        Assert.Equal(rival.Id, Assert.Single(await host.LerLoginsExternosAsync("Google", chave)).UtilizadorId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_TokenExternoEmailQueGanhouConta_Responde409(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var chave = Guid.NewGuid().ToString("N");
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        await host.CriarUtilizadorAsync(email: email);

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email, chave, "Ana"), numeroFiscal: numeroFiscal));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemContaExistente);
        Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
        Assert.Empty(await host.LerLoginsExternosAsync("Google", chave));
        Assert.Empty(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_TokenExternoFornecedorDesligado_Responde404(string sgbd)
    {
        await using var host = await CriarAsync(sgbd, semGoogle: true);
        var email = Gmail();
        var chave = Guid.NewGuid().ToString("N");
        var numeroFiscal = HostApi.NovoNumeroFiscal();

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email, chave, "Ana"), numeroFiscal: numeroFiscal));

        await HostApi.ConferirProblemaAsync(resposta, 404, ExigenciaFormaEntrada.Mensagem);
        await ConferirSemNadaAsync(host, email, chave, numeroFiscal);
    }

    [Theory]
    [MemberData(nameof(CasosTokenMau))]
    public async Task Concluir_TokenExternoInvalido_Responde400(string sgbd, TokenMau caso)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var chave = Guid.NewGuid().ToString("N");
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var token = caso switch
        {
            TokenMau.Alterado => Alterar(Forjar(host, email, chave, "Ana")),
            TokenMau.Expirado => Forjar(host, email, chave, "Ana", validade: TimeSpan.FromMinutes(-1)),
            _ => Forjar(host, email, chave, "Ana", proposito: ValidadorTokensExternos.PropositoNonce),
        };

        using var resposta = await ConcluirAsync(host, Pedido(token, numeroFiscal: numeroFiscal));

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemTokenInvalido);
        await ConferirSemNadaAsync(host, email, chave, numeroFiscal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_TokenExternoSextoDoIp_Responde429(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var ip = NovoIp();
        for (var i = 0; i < 5; i++)
        {
            using var ok = await ConcluirAsync(host, Pedido(Forjar(host, Gmail(), Guid.NewGuid().ToString("N"), "Ana")), ip);
            Assert.Equal(200, (int)ok.StatusCode);
        }

        var email = Gmail();
        var chave = Guid.NewGuid().ToString("N");
        var numeroFiscal = HostApi.NovoNumeroFiscal();

        using var recusado = await ConcluirAsync(host, Pedido(Forjar(host, email, chave, "Ana"), numeroFiscal: numeroFiscal), ip);

        Assert.Equal(429, (int)recusado.StatusCode);
        Assert.True(recusado.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        await ConferirSemNadaAsync(host, email, chave, numeroFiscal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RegistoExterno_Logs_SemTokensNonceChaveNemEmail(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var email = Gmail();
        var conta = ContaGarantida("Google");
        var nonce = await host.NonceAsync();
        var tokenOidc = host.TokenOidc("Google", nonce, conta.Sub, email, conta.Afirmacoes);
        using var entrada = await host.EntrarExternoAsync("Google", tokenOidc, nonce, NovoIp(), "Ana Externa");
        var registo = await LerRegistoAsync(entrada);
        var ip = NovoIp();
        using var alterado = await ConcluirAsync(host, Pedido(Alterar(registo.Token)), ip);
        using var ok = await ConcluirAsync(host, Pedido(registo.Token), ip);
        using var repetido = await ConcluirAsync(host, Pedido(registo.Token), ip);
        Assert.Equal([400, 200, 409], new[] { alterado, ok, repetido }.Select(r => (int)r.StatusCode));

        string[] proibidos =
        [
            registo.Token, Uri.EscapeDataString(registo.Token), tokenOidc, nonce, conta.Chave,
            Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(conta.Chave)), Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(conta.Chave)),
            email, email.ToUpperInvariant(),
        ];
        Assert.NotEmpty(host.Logs.Registos);
        Assert.All(host.Logs.Registos, r =>
        {
            var texto = $"{r.Mensagem} {r.Excepcao}";
            Assert.All(proibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
        });
    }
}

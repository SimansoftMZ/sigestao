using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public partial class RegistoTests(ContentoresSgbd contentores)
{
    public enum PedidoMauRegisto
    {
        SemEmail,
        EmailInvalido,
    }

    public enum CorridaRegisto
    {
        Email,
        NumeroFiscal,
    }

    public enum TokenMau
    {
        SemToken,
        Alterado,
        Expirado,
        DeConvite,
    }

    public enum PedidoMauConcluir
    {
        SemNome,
        SemPalavraPasse,
        PalavraPasseCurta,
        SemEmpresa,
        FusoInvalido,
    }

    private const string RotaRegisto = "/v1/seguranca/registo";
    private const string RotaConcluir = "/v1/seguranca/registo/concluir";
    private const string RotaRecuperar = "/v1/seguranca/autenticacao/recuperar";
    private const string PalavraPasseNova = "palavra-passe-nova-123";
    private const string MensagemContaExistente = "Já existe uma conta com este email: entre, ou recupere a palavra-passe.";
    private const string MensagemEmpresaRepetida = "Já existe uma empresa com este número fiscal neste país.";
    private const string MensagemTokenInvalido = "O link de registo é inválido ou expirou.";
    private const string MensagemPedidoIncompleto = "Indique o nome, a palavra-passe e os dados da empresa (nome, país, número fiscal e fuso).";

    private static int _contadorIp;

    public static IEnumerable<TheoryDataRow<string, PedidoMauRegisto>> CasosPedidoMauRegisto => Sgbds.Com(PedidoMauRegisto.SemEmail, PedidoMauRegisto.EmailInvalido);

    public static IEnumerable<TheoryDataRow<string, CorridaRegisto>> CasosCorrida => Sgbds.Com(CorridaRegisto.Email, CorridaRegisto.NumeroFiscal);

    public static IEnumerable<TheoryDataRow<string, TokenMau>> CasosTokenMau => Sgbds.Com(TokenMau.SemToken, TokenMau.Alterado, TokenMau.Expirado, TokenMau.DeConvite);

    public static IEnumerable<TheoryDataRow<string, PedidoMauConcluir>> CasosPedidoMauConcluir =>
        Sgbds.Com(PedidoMauConcluir.SemNome, PedidoMauConcluir.SemPalavraPasse, PedidoMauConcluir.PalavraPasseCurta, PedidoMauConcluir.SemEmpresa, PedidoMauConcluir.FusoInvalido);

    [GeneratedRegex(@"https://app\.exemplo\.test/registo/concluir\?token=(\S+)")]
    private static partial Regex PadraoLink();

    // O limite «publico» é de 10 pedidos por minuto por IP: cada passo usa o seu IP.
    private static string NovoIp()
    {
        var n = Interlocked.Increment(ref _contadorIp);
        return $"198.51.{n / 250 % 250}.{n % 250 + 1}";
    }

    private static string NovoEmail() => $"Ana-{Guid.NewGuid():N}@Exemplo.Test";

    private static Dictionary<string, string?> Configuracao(int? registosPorIpPorDia = null)
    {
        var chaves = new Dictionary<string, string?> { ["Identidade:AutoRegisto"] = "true" };
        if (registosPorIpPorDia is { } n)
        {
            chaves["Identidade:RegistosPorIpPorDia"] = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return chaves;
    }

    private Task<HostApi> CriarHostAsync(string sgbd, bool email = true, int? registosPorIpPorDia = null, bool repeticao = false, IInterceptor[]? interceptores = null) =>
        HostApi.CriarAsync(
            contentores,
            sgbd,
            s =>
            {
                foreach (var interceptor in interceptores ?? [])
                {
                    s.AddSingleton(interceptor);
                }
            },
            repeticao: repeticao,
            email: email,
            configuracao: Configuracao(registosPorIpPorDia));

    private static Task<HttpResponseMessage> PostarAsync(HostApi host, string rota, HttpContent corpo, string ip)
    {
        var pedido = new HttpRequestMessage(HttpMethod.Post, rota) { Content = corpo };
        pedido.Headers.Add(IpTeste.Cabecalho, ip);
        return host.Cliente.SendAsync(pedido, TestContext.Current.CancellationToken);
    }

    private static Task<HttpResponseMessage> RegistarAsync(HostApi host, string? email, string ip) =>
        PostarAsync(host, RotaRegisto, JsonContent.Create(new PedidoRegisto(email!), SiGestaoJsonContext.Default.PedidoRegisto), ip);

    private static Task<HttpResponseMessage> RecuperarAsync(HostApi host, string email, string ip) =>
        PostarAsync(host, RotaRecuperar, JsonContent.Create(new PedidoRecuperarPalavraPasse(email), SiGestaoJsonContext.Default.PedidoRecuperarPalavraPasse), ip);

    private static Task<HttpResponseMessage> ConcluirAsync(HostApi host, PedidoConcluirRegisto pedido, string ip) =>
        PostarAsync(host, RotaConcluir, JsonContent.Create(pedido, SiGestaoJsonContext.Default.PedidoConcluirRegisto), ip);

    private static PedidoConcluirRegisto Pedido(string token, string? numeroFiscal = null) =>
        new(token, "Ana Nova", PalavraPasseNova, "Empresa Nova", "PT", numeroFiscal ?? HostApi.NovoNumeroFiscal(), "Africa/Maputo");

    // Token que o link do passo 1 levaria, sem passar pelo passo 1; o expirado forja-se com uma validade no passado.
    private static string Forjar(HostApi host, string email, TimeSpan? validade = null, string proposito = RegistoEndpoints.PropositoToken) =>
        host.Servicos.GetRequiredService<IDataProtectionProvider>().CreateProtector(proposito).ToTimeLimitedDataProtector()
            .Protect(email, DateTimeOffset.UtcNow.Add(validade ?? TimeSpan.FromHours(24)));

    private static async Task<MensagemEmail> EsperarAsync(HostApi host)
    {
        var ct = TestContext.Current.CancellationToken;
        return await host.Email!.EsperarAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    private static async Task EsperarTotalAsync(HostApi host, int esperadas)
    {
        // A fila é assíncrona: dá-lhe tempo para entregar o que lá estiver.
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(esperadas, host.Email!.Mensagens.Count);
    }

    private static string LerToken(MensagemEmail mensagem)
    {
        var correspondencia = PadraoLink().Match(mensagem.Texto);
        Assert.True(correspondencia.Success, "A mensagem não tem o link do registo.");
        return Uri.UnescapeDataString(correspondencia.Groups[1].Value);
    }

    private static string Alterar(string token) => token[..10] + (token[10] == 'A' ? 'B' : 'A') + token[11..];

    private static async Task<Utilizador?> LerContaAsync(HostApi host, string email)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var normalizado = email.ToUpperInvariant();
        return await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>().AsNoTracking()
            .FirstOrDefaultAsync(u => u.EmailNormalizado == normalizado, TestContext.Current.CancellationToken);
    }

    private static Task<List<Empresa>> LerEmpresasAsync(HostApi host, string numeroFiscal) => host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant());

    private static async Task GravarContaRivalAsync(HostApi host, string email)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        contexto.Add(new Utilizador("Rival", email));
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task GravarEmpresaRivalAsync(HostApi host, string numeroFiscal)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        contexto.Add(new Empresa("Rival", "PT", numeroFiscal.ToUpperInvariant(), "Africa/Maputo"));
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registo_EmailSemConta_EnviaLink(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        var email = NovoEmail();

        using var resposta = await RegistarAsync(host, email, NovoIp());

        Assert.Equal(202, (int)resposta.StatusCode);
        var mensagem = await EsperarAsync(host);
        Assert.Equal("registo", mensagem.Tipo);
        Assert.Equal(email, mensagem.Destinatario);
        Assert.False(string.IsNullOrEmpty(LerToken(mensagem)));
        Assert.Null(await LerContaAsync(host, email));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registo_EmailComConta_EnviaAvisoSemToken(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        var existente = await host.CriarUtilizadorAsync();

        using var resposta = await RegistarAsync(host, existente.Email, NovoIp());

        Assert.Equal(202, (int)resposta.StatusCode);
        var mensagem = await EsperarAsync(host);
        Assert.Equal("conta-existente", mensagem.Tipo);
        Assert.Equal(existente.Email, mensagem.Destinatario);
        Assert.DoesNotContain("token=", mensagem.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("token=", mensagem.Html, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registo_QuartoEnvioNaHoraParaOEmail_Responde429(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        var existente = await host.CriarUtilizadorAsync();
        await host.ConfirmarEmailAsync(existente.Id);
        using var primeiro = await RegistarAsync(host, existente.Email, NovoIp());
        using var recuperar = await RecuperarAsync(host, existente.Email, NovoIp());
        using var segundo = await RegistarAsync(host, existente.Email, NovoIp());
        Assert.Equal([202, 202, 202], new[] { primeiro, recuperar, segundo }.Select(r => (int)r.StatusCode));

        using var quarto = await RegistarAsync(host, existente.Email, NovoIp());

        Assert.Equal(429, (int)quarto.StatusCode);
        Assert.True(quarto.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        await EsperarTotalAsync(host, 3);
    }

    [Theory]
    [MemberData(nameof(CasosPedidoMauRegisto))]
    public async Task Registo_PedidoInvalido_Responde400(string sgbd, PedidoMauRegisto caso)
    {
        await using var host = await CriarHostAsync(sgbd);

        using var resposta = await RegistarAsync(host, caso == PedidoMauRegisto.SemEmail ? string.Empty : "ana\0@exemplo.test", NovoIp());

        await HostApi.ConferirProblemaAsync(resposta, 400, caso == PedidoMauRegisto.SemEmail ? "Indique o email." : "O email é inválido.");
        await EsperarTotalAsync(host, 0);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_TokenValido_CriaTudoEDevolveTokens(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        var email = NovoEmail();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        using var registo = await RegistarAsync(host, email, NovoIp());
        var token = LerToken(await EsperarAsync(host));

        using var resposta = await ConcluirAsync(host, Pedido(token, numeroFiscal), NovoIp());

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        var acesso = corpo.RootElement.GetProperty("accessToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(corpo.RootElement.GetProperty("refreshToken").GetString()));
        var conta = (await LerContaAsync(host, email))!;
        Assert.Equal(email, conta.Email);
        Assert.Equal("Ana Nova", conta.Nome);
        Assert.True(conta.EmailConfirmado);
        Assert.False(conta.MudarPalavraPasse);
        var empresa = Assert.Single(await LerEmpresasAsync(host, numeroFiscal));
        Assert.Equal("Empresa Nova", empresa.Nome);
        var administrador = await host.PerfilAdministradorAsync(empresa.Id);
        Assert.Equal(administrador.Id, (await host.LerAcessoAsync(empresa.Id, conta.Id)).PerfilId);
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        Assert.Equal(200, (int)eu.StatusCode);
        var resposta200 = JsonSerializer.Deserialize(await eu.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEu)!;
        Assert.Equal(conta.Id, resposta200.Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_TokenValido_TokenTemMomentoEntrada(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        using var registo = await RegistarAsync(host, NovoEmail(), NovoIp());
        var token = LerToken(await EsperarAsync(host));
        using var concluido = await ConcluirAsync(host, Pedido(token), NovoIp());
        Assert.Equal(200, (int)concluido.StatusCode);
        using var corpo = await HostApi.LerAsync(concluido);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/sessao-recente", corpo.RootElement.GetProperty("accessToken").GetString()!);

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_EmailQueGanhouConta_Responde409(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        var email = NovoEmail();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var token = Forjar(host, email);
        await GravarContaRivalAsync(host, email);

        using var resposta = await ConcluirAsync(host, Pedido(token, numeroFiscal), NovoIp());

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemContaExistente);
        Assert.Empty(await LerEmpresasAsync(host, numeroFiscal));
        Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_NumeroFiscalRepetido_Responde409(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        await GravarEmpresaRivalAsync(host, numeroFiscal);
        var email = NovoEmail();

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email), numeroFiscal), NovoIp());

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemEmpresaRepetida);
        Assert.Null(await LerContaAsync(host, email));
        Assert.Single(await LerEmpresasAsync(host, numeroFiscal));
    }

    [Theory]
    [MemberData(nameof(CasosCorrida))]
    public async Task Concluir_CorridaNoIndice_Responde409(string sgbd, CorridaRegisto caso)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarHostAsync(sgbd, interceptores: [interceptor]);
        var email = NovoEmail();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        if (caso == CorridaRegisto.Email)
        {
            interceptor.Armar<Utilizador>(EntityState.Added, _ => GravarContaRivalAsync(host, email));
        }
        else
        {
            interceptor.Armar<Empresa>(EntityState.Added, _ => GravarEmpresaRivalAsync(host, numeroFiscal));
        }

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email), numeroFiscal), NovoIp());

        await HostApi.ConferirProblemaAsync(resposta, 409, caso == CorridaRegisto.Email ? MensagemContaExistente : MensagemEmpresaRepetida);
        if (caso == CorridaRegisto.Email)
        {
            Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
            Assert.Empty(await LerEmpresasAsync(host, numeroFiscal));
        }
        else
        {
            Assert.Equal(0, await host.ContarUtilizadoresAsync(email));
            Assert.Single(await LerEmpresasAsync(host, numeroFiscal));
        }
    }

    [Theory]
    [MemberData(nameof(CasosTokenMau))]
    public async Task Concluir_TokenInvalido_Responde400(string sgbd, TokenMau caso)
    {
        await using var host = await CriarHostAsync(sgbd);
        var email = NovoEmail();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var (token, detalhe) = caso switch
        {
            TokenMau.SemToken => (string.Empty, "Indique o token."),
            TokenMau.Alterado => (Alterar(Forjar(host, email)), MensagemTokenInvalido),
            TokenMau.Expirado => (Forjar(host, email, TimeSpan.FromMinutes(-1)), MensagemTokenInvalido),
            _ => (Forjar(host, email, proposito: ConvitesEndpoints.PropositoToken), MensagemTokenInvalido),
        };

        using var resposta = await ConcluirAsync(host, Pedido(token, numeroFiscal), NovoIp());

        await HostApi.ConferirProblemaAsync(resposta, 400, detalhe);
        Assert.Null(await LerContaAsync(host, email));
        Assert.Empty(await LerEmpresasAsync(host, numeroFiscal));
    }

    [Theory]
    [MemberData(nameof(CasosPedidoMauConcluir))]
    public async Task Concluir_PedidoInvalido_Responde400(string sgbd, PedidoMauConcluir caso)
    {
        await using var host = await CriarHostAsync(sgbd);
        var email = NovoEmail();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var pedido = Pedido(Forjar(host, email), numeroFiscal);
        pedido = caso switch
        {
            PedidoMauConcluir.SemNome => pedido with { Nome = null },
            PedidoMauConcluir.SemPalavraPasse => pedido with { PalavraPasse = null },
            PedidoMauConcluir.PalavraPasseCurta => pedido with { PalavraPasse = "curta" },
            PedidoMauConcluir.SemEmpresa => pedido with { NomeEmpresa = null },
            _ => pedido with { Fuso = "Nao/Existe" },
        };

        using var resposta = await ConcluirAsync(host, pedido, NovoIp());

        if (caso is PedidoMauConcluir.SemNome or PedidoMauConcluir.SemPalavraPasse or PedidoMauConcluir.SemEmpresa)
        {
            await HostApi.ConferirProblemaAsync(resposta, 400, MensagemPedidoIncompleto);
        }
        else
        {
            Assert.Equal(400, (int)resposta.StatusCode);
        }

        Assert.Null(await LerContaAsync(host, email));
        Assert.Empty(await LerEmpresasAsync(host, numeroFiscal));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_SextoRegistoDoIpEm24Horas_Responde429(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        var ip = NovoIp();
        for (var i = 0; i < 5; i++)
        {
            using var ok = await ConcluirAsync(host, Pedido(Forjar(host, NovoEmail())), ip);
            Assert.Equal(200, (int)ok.StatusCode);
        }

        var email = NovoEmail();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var sexto = Pedido(Forjar(host, email), numeroFiscal);

        using var recusado = await ConcluirAsync(host, sexto, ip);

        Assert.Equal(429, (int)recusado.StatusCode);
        Assert.True(recusado.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Null(await LerContaAsync(host, email));
        Assert.Empty(await LerEmpresasAsync(host, numeroFiscal));
        host.Relogio.Agora = host.Relogio.Agora.AddHours(24).AddSeconds(1);
        using var depois = await ConcluirAsync(host, sexto, ip);
        Assert.Equal(200, (int)depois.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_FalhadosNaoContam(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await CriarHostAsync(sgbd, interceptores: [interceptor]);
        var ip = NovoIp();
        using var invalido = await ConcluirAsync(host, Pedido("token-inventado"), ip);
        Assert.Equal(400, (int)invalido.StatusCode);
        var repetido = HostApi.NovoNumeroFiscal();
        await GravarEmpresaRivalAsync(host, repetido);
        using var conflito = await ConcluirAsync(host, Pedido(Forjar(host, NovoEmail()), repetido), ip);
        Assert.Equal(409, (int)conflito.StatusCode);
        interceptor.Armar<Utilizador>(EntityState.Added, _ => throw new InvalidOperationException("Falha simulada pelo teste."));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ConcluirAsync(host, Pedido(Forjar(host, NovoEmail())), ip));

        for (var i = 0; i < 5; i++)
        {
            using var ok = await ConcluirAsync(host, Pedido(Forjar(host, NovoEmail())), ip);
            Assert.Equal(200, (int)ok.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_LimiteConfigurado10_SextoPassa(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd, registosPorIpPorDia: 10);
        var ip = NovoIp();

        for (var i = 0; i < 6; i++)
        {
            using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, NovoEmail())), ip);
            Assert.Equal(200, (int)resposta.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_DezEmSimultaneoCom4Registos_SoUmCria(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd);
        var ip = NovoIp();
        var limites = host.Servicos.GetRequiredService<LimitesPedidos>();
        for (var i = 0; i < 4; i++)
        {
            limites.RegistosConcluidos.Reservar(ChaveIp.De(IPAddress.Parse(ip)), out _)!.Contar();
        }

        var casos = Enumerable.Range(0, 10).Select(_ => (Email: NovoEmail(), NumeroFiscal: HostApi.NovoNumeroFiscal())).ToList();
        var estados = await Task.WhenAll(casos.Select(async c =>
        {
            using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, c.Email), c.NumeroFiscal), ip);
            return (int)resposta.StatusCode;
        }));

        Assert.Equal([200, 429, 429, 429, 429, 429, 429, 429, 429, 429], estados.Order().ToList());
        var contas = 0;
        var empresas = 0;
        foreach (var c in casos)
        {
            contas += await host.ContarUtilizadoresAsync(c.Email);
            empresas += (await LerEmpresasAsync(host, c.NumeroFiscal)).Count;
        }

        Assert.Equal((1, 1), (contas, empresas));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Concluir_RepeticaoDepoisDoCommitFalhado_UmaContaEUmaEmpresa(string sgbd)
    {
        var falha = new FalhaNoCommit();
        await using var host = await CriarHostAsync(sgbd, repeticao: true, interceptores: [falha]);
        var email = NovoEmail();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        Exception transitoria = sgbd == ContentoresSgbd.PostgreSql
            ? new Npgsql.NpgsqlException("Falha simulada pelo teste.", new TimeoutException())
            : new TimeoutException("Falha simulada pelo teste.");
        falha.Armar(transitoria);

        var ip = NovoIp();

        using var resposta = await ConcluirAsync(host, Pedido(Forjar(host, email), numeroFiscal), ip);

        Assert.Equal(200, (int)resposta.StatusCode);
        Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
        var empresa = Assert.Single(await LerEmpresasAsync(host, numeroFiscal));
        var conta = (await LerContaAsync(host, email))!;
        Assert.Single(await host.LerAcessosAsync(empresa.Id), a => a.UtilizadorId == conta.Id);

        // A falha rebentou mesmo, logo houve repetição.
        Assert.False(falha.Armada);
        var daEmpresa = Assert.Single(await host.LerRegistosAsync(r => r.Entidade == "Empresa" && r.EntidadeId == empresa.Id));
        var registos = await host.LerRegistosAsync(r => r.Correlacao == daEmpresa.Correlacao);
        foreach (var entidade in new[] { "Empresa", "Utilizador", "Perfil", "Acesso" })
        {
            Assert.Single(registos, r => r.Entidade == entidade && r.Accao == "Criacao");
        }

        Assert.All(registos, r =>
        {
            Assert.Equal("Api", r.Origem);
            Assert.Equal(ip, r.Ip);
            Assert.Null(r.AutorId);
        });
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Desligado_RegistoEConcluir_Respondem404(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);

        using var registo = await RegistarAsync(host, NovoEmail(), NovoIp());
        using var concluir = await ConcluirAsync(host, Pedido("qualquer-token"), NovoIp());

        Assert.Equal([404, 404], new[] { registo, concluir }.Select(r => (int)r.StatusCode));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registo_SemEnvio_Responde503(string sgbd)
    {
        await using var host = await CriarHostAsync(sgbd, email: false);

        using var registo = await RegistarAsync(host, NovoEmail(), NovoIp());
        using var concluir = await ConcluirAsync(host, Pedido(Forjar(host, NovoEmail())), NovoIp());

        Assert.Equal(503, (int)registo.StatusCode);
        Assert.Equal(200, (int)concluir.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registo_Logs_SemTokenEmailNemPalavraPasse(string sgbd)
    {
        // Limite 1: o segundo concluir do IP chega ao limite e o contador regista-o.
        await using var host = await CriarHostAsync(sgbd, registosPorIpPorDia: 1);
        var email = NovoEmail();
        using var registo = await RegistarAsync(host, email, NovoIp());
        var token = LerToken(await EsperarAsync(host));
        var ip = NovoIp();
        using var alterado = await ConcluirAsync(host, Pedido(Alterar(token)), ip);
        using var ok = await ConcluirAsync(host, Pedido(token), ip);
        using var recusado = await ConcluirAsync(host, Pedido(token), ip);
        Assert.Equal([202, 400, 200, 429], new[] { registo, alterado, ok, recusado }.Select(r => (int)r.StatusCode));

        string[] proibidos = [token, Uri.EscapeDataString(token), email, email.ToUpperInvariant(), email.ToLowerInvariant(), PalavraPasseNova];
        Assert.All(host.Logs.Registos, r =>
        {
            var texto = $"{r.Mensagem} {r.Excepcao}";
            Assert.All(proibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
        });
    }
}

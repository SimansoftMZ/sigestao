using System.Net.Http.Json;

using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Passkeys;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class AvisosSegurancaTests(ContentoresSgbd contentores)
{
    public enum Via
    {
        Mudar,
        Definir,
        Retirar,
        Acessos,
        Utilizadores,
        RegistarChave,
        ApagarChave,
        AssociarLogin,
        RemoverLogin,
    }

    public enum SemAviso
    {
        PorConfirmar,
        LimiteEsgotado,
    }

    private const string NomeAutor = "Ana Autora";
    private const string ChaveGoogle = "sub-google-da-ana";
    private const string NomeChave = "Chave secreta da Ana";
    private const string PalavraPasseNova = "palavra-passe-nova-1";

    public static IEnumerable<TheoryDataRow<string, Via>> CasosAdministrador =>
        Sgbds.Com(Via.Acessos, Via.Utilizadores);

    public static IEnumerable<TheoryDataRow<string, Via>> CasosTodasAsVias =>
        Sgbds.Com(Via.Mudar, Via.Definir, Via.Retirar, Via.Acessos, Via.Utilizadores, Via.RegistarChave, Via.ApagarChave, Via.AssociarLogin, Via.RemoverLogin);

    public static IEnumerable<TheoryDataRow<string, SemAviso>> CasosSemAviso =>
        Sgbds.Com(SemAviso.PorConfirmar, SemAviso.LimiteEsgotado);

    private static async Task<MensagemEmail> EsperarAsync(HostApi host)
    {
        var ct = TestContext.Current.CancellationToken;
        return await host.Email!.EsperarAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    // Muda a palavra-passe do alvo pela via indicada e devolve o alvo; falha se a operação não correr bem.
    private static async Task<Utilizador> MudarAsync(HostApi host, Via via, bool confirmar)
    {
        HttpResponseMessage resposta;
        Utilizador alvo;
        if (via == Via.Mudar)
        {
            alvo = await host.CriarUtilizadorAsync();
            if (confirmar)
            {
                await host.ConfirmarEmailAsync(alvo.Id);
            }

            var (acesso, _) = await host.ObterTokensAsync(alvo);
            resposta = await host.PedidoAsync(
                HttpMethod.Post,
                "/v1/seguranca/eu/palavra-passe",
                acesso,
                corpo: JsonContent.Create(new PedidoMudarPalavraPasse(HostApi.PalavraPasseDeTeste, PalavraPasseNova), SiGestaoJsonContext.Default.PedidoMudarPalavraPasse));
        }
        else if (via is Via.RegistarChave or Via.ApagarChave)
        {
            alvo = await host.CriarUtilizadorAsync();
            if (confirmar)
            {
                await host.ConfirmarEmailAsync(alvo.Id);
            }

            var (acesso, _) = await host.ObterTokensAsync(alvo);
            if (via == Via.RegistarChave)
            {
                using var autenticador = new AutenticadorPasskeyFalso("https://app.exemplo.co.mz");
                resposta = await host.RegistarChaveAcessoAsync(acesso, autenticador, NomeChave);
            }
            else
            {
                var chave = await host.GravarChaveAcessoAsync(alvo.Id);
                resposta = await host.PedidoAsync(HttpMethod.Delete, $"/v1/seguranca/eu/chaves-acesso/{chave.Id}", acesso);
            }
        }
        else if (via is Via.AssociarLogin or Via.RemoverLogin)
        {
            alvo = await host.CriarUtilizadorAsync();
            if (confirmar)
            {
                await host.ConfirmarEmailAsync(alvo.Id);
            }

            var (acesso, _) = await host.ObterTokensAsync(alvo);
            if (via == Via.AssociarLogin)
            {
                var nonce = await host.NonceAsync();
                resposta = await host.AssociarLoginExternoAsync(acesso, "Google", host.TokenOidc("Google", nonce, $"{ChaveGoogle}-{Guid.NewGuid():N}", "ana@exemplo.test"), nonce);
            }
            else
            {
                var login = await host.GravarLoginExternoAsync(alvo.Id, "Google");
                resposta = await host.PedidoAsync(HttpMethod.Delete, $"/v1/seguranca/eu/logins-externos/{login.Id}", acesso);
            }
        }
        else if (via is Via.Definir or Via.Retirar)
        {
            alvo = await host.CriarUtilizadorAsync();
            if (confirmar)
            {
                await host.ConfirmarEmailAsync(alvo.Id);
            }

            var (acesso, _) = await host.ObterTokensAsync(alvo);
            if (via == Via.Definir)
            {
                await host.RetirarHashNaBaseAsync(alvo.Id);
                resposta = await host.PedidoAsync(
                    HttpMethod.Post,
                    "/v1/seguranca/eu/palavra-passe",
                    acesso,
                    corpo: JsonContent.Create(new PedidoMudarPalavraPasse(null, PalavraPasseNova), SiGestaoJsonContext.Default.PedidoMudarPalavraPasse));
            }
            else
            {
                await host.GravarChaveAcessoAsync(alvo.Id);
                resposta = await host.PedidoAsync(
                    HttpMethod.Delete,
                    "/v1/seguranca/eu/palavra-passe",
                    acesso,
                    corpo: JsonContent.Create(new PedidoRetirarPalavraPasse(HostApi.PalavraPasseDeTeste), SiGestaoJsonContext.Default.PedidoRetirarPalavraPasse));
            }
        }
        else
        {
            var autor = await host.CriarUtilizadorAsync(administradorInstalacao: via == Via.Utilizadores, nome: NomeAutor);
            alvo = await host.CriarUtilizadorAsync();
            if (confirmar)
            {
                await host.ConfirmarEmailAsync(alvo.Id);
            }

            if (via == Via.Utilizadores)
            {
                var (acesso, _) = await host.ObterTokensAsync(autor);
                resposta = await host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{alvo.Id}/palavra-passe", acesso, corpo: HostApi.CorpoRedefinirPalavraPasse(PalavraPasseNova));
            }
            else
            {
                var empresa = await host.CriarEmpresaAsync(autor.Id);
                await host.DarAcessoAsync(empresa, autor.Id, alvo.Id);
                var (acesso, _) = await host.ObterTokensAsync(autor);
                var acessoAlvo = await host.LerAcessoAsync(empresa, alvo.Id);
                resposta = await host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/acessos/{acessoAlvo.Id}/palavra-passe", acesso, empresa.ToString(), HostApi.CorpoRedefinirPalavraPasse(PalavraPasseNova));
            }
        }

        using (resposta)
        {
            Assert.True((int)resposta.StatusCode is 200 or 201 or 204, $"Estado {(int)resposta.StatusCode}.");
        }

        return alvo;
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarPalavraPasse_EmailConfirmado_Avisa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var utilizador = await MudarAsync(host, Via.Mudar, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("palavra-passe-mudada", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DefinirPalavraPasse_EmailConfirmado_Avisa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var utilizador = await MudarAsync(host, Via.Definir, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("palavra-passe-definida", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RetirarPalavraPasse_EmailConfirmado_Avisa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var utilizador = await MudarAsync(host, Via.Retirar, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("palavra-passe-retirada", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RegistarChave_EmailConfirmado_AvisaSemONomeDaChave(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var utilizador = await MudarAsync(host, Via.RegistarChave, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("chave-acesso-registada", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
        Assert.Contains("Foi registada uma chave de acesso na sua conta.", mensagem.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(NomeChave, mensagem.Texto + mensagem.Html + mensagem.Assunto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ApagarChave_EmailConfirmado_Avisa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var utilizador = await MudarAsync(host, Via.ApagarChave, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("chave-acesso-removida", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
        Assert.Contains("Foi removida uma chave de acesso da sua conta.", mensagem.Texto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AssociarLogin_EmailConfirmado_AvisaComOFornecedor(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var utilizador = await MudarAsync(host, Via.AssociarLogin, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("forma-entrada-associada", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
        Assert.Contains("Foi associada uma conta Google à sua conta.", mensagem.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(ChaveGoogle, mensagem.Texto + mensagem.Html + mensagem.Assunto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RemoverLogin_EmailConfirmado_AvisaComOFornecedor(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var utilizador = await MudarAsync(host, Via.RemoverLogin, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("forma-entrada-removida", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
        Assert.Contains("Foi removida a conta Google das formas de entrar da sua conta.", mensagem.Texto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(CasosAdministrador))]
    public async Task RedefinirPalavraPasse_PeloAdministrador_AvisaComAutor(string sgbd, Via via)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        var alvo = await MudarAsync(host, via, confirmar: true);
        var mensagem = await EsperarAsync(host);

        Assert.Equal("palavra-passe-redefinida", mensagem.Tipo);
        Assert.Equal(alvo.Email, mensagem.Destinatario);
        Assert.Contains(NomeAutor, mensagem.Texto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(CasosTodasAsVias))]
    public async Task Avisos_EmailPorConfirmar_NaoAvisa(string sgbd, Via via)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true, configuracao: HostApi.ConfiguracaoFormasEntrada);

        await MudarAsync(host, via, confirmar: false);

        // A fila é assíncrona: dá-lhe tempo para entregar o que lá estiver.
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Empty(host.Email!.Mensagens);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DarAcesso_ContaConfirmada_AvisaAcessoRecebido(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var conta = await host.CriarUtilizadorAsync();
        await host.ConfirmarEmailAsync(conta.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/acessos", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(conta.Email, c.PerfilConsulta.Id));

        Assert.Equal(201, (int)resposta.StatusCode);
        var mensagem = await EsperarAsync(host);
        Assert.Equal("acesso-recebido", mensagem.Tipo);
        Assert.Equal(conta.Email, mensagem.Destinatario);
        Assert.Contains((await host.LerEmpresaAsync(c.Empresa)).Nome, mensagem.Texto, StringComparison.Ordinal);
        Assert.Contains(c.PerfilConsulta.Nome, mensagem.Texto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(CasosSemAviso))]
    public async Task DarAcesso_PorConfirmarOuLimite_DaAcessoSemAviso(string sgbd, SemAviso caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var c = await AcessosTests.PrepararAsync(host);
        var conta = await host.CriarUtilizadorAsync();
        var limites = host.Servicos.GetRequiredService<LimitesPedidos>();
        var chave = $"{c.Empresa:N}:{conta.Email.ToUpperInvariant()}";
        if (caso == SemAviso.LimiteEsgotado)
        {
            await host.ConfirmarEmailAsync(conta.Id);
            for (var i = 0; i < 3; i++)
            {
                Assert.True(limites.TentarEnvioAutenticado(chave, out _));
            }
        }

        using var resposta = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/acessos", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(conta.Email, c.PerfilConsulta.Id));

        Assert.Equal(201, (int)resposta.StatusCode);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Empty(host.Email!.Mensagens);
        if (caso == SemAviso.LimiteEsgotado)
        {
            Assert.Contains(host.Logs.Registos, r => r.Mensagem.Contains("acesso-recebido", StringComparison.Ordinal));
            Assert.All(host.Logs.Registos, r => Assert.DoesNotContain(conta.Email, $"{r.Mensagem} {r.Excepcao}", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            // Sem aviso possível, o limite não se gasta.
            for (var i = 0; i < 3; i++)
            {
                Assert.True(limites.TentarEnvioAutenticado(chave, out _));
            }
        }
    }
}

using Microsoft.Extensions.Configuration;

using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class OpcoesIdentidadeTests
{
    [Fact]
    public void Ler_SemChaves_DesligadoE5()
    {
        var opcoes = OpcoesIdentidade.Ler(new ConfigurationBuilder().Build());

        Assert.False(opcoes.AutoRegisto);
        Assert.Equal(5, opcoes.RegistosPorIpPorDia);
        Assert.Equal(opcoes, OpcoesIdentidade.Ler(null));
        Assert.Null(opcoes.ChavesAcesso);
        Assert.Null(opcoes.Google);
        Assert.Null(opcoes.Apple);
        Assert.Null(opcoes.Microsoft);
        Assert.Null(opcoes.Facebook);
        Assert.All(Enum.GetValues<FormaEntrada>(), forma => Assert.False(opcoes.Activa(forma)));
    }

    [Fact]
    public void Ler_ConfiguracaoCompleta_LeTodasAsFormas()
    {
        var opcoes = OpcoesIdentidade.Ler(Configuracao(HostApi.ConfiguracaoFormasEntrada));

        Assert.Equal("exemplo.co.mz", opcoes.ChavesAcesso!.Dominio);
        Assert.Equal(["https://app.exemplo.co.mz", "https://exemplo.co.mz:8443", "android:apk-key-hash:abc_DEF-123"], opcoes.ChavesAcesso.Origens);
        Assert.Equal(["google-web.apps.googleusercontent.com", "google-android.apps.googleusercontent.com"], opcoes.Google!.ClientIds);
        Assert.Equal(HostApi.ClientIdMicrosoftDeTeste, opcoes.Microsoft!.ClientId);
        Assert.Equal([Guid.Parse(HostApi.InquilinoMicrosoftDeTeste)], opcoes.Microsoft.Inquilinos);
        Assert.Equal(["mz.co.exemplo.app"], opcoes.Apple!.ClientIds);
        Assert.Equal("1234567890", opcoes.Facebook!.AppId);
        Assert.Equal(HostApi.SegredoFacebookDeTeste, opcoes.Facebook.AppSecret);
        Assert.All(Enum.GetValues<FormaEntrada>(), forma => Assert.True(opcoes.Activa(forma)));
    }

    // Parte da configuração de prova e aplica por ordem as alterações; valor nulo apaga a chave e as suas filhas.
    public static IEnumerable<TheoryDataRow<string, (string Chave, string? Valor)[]>> CasosInvalidos =>
    [
        Caso("Identidade:Passkeys:Dominio", ("Identidade:Passkeys:Dominio", "Exemplo.co.mz")),
        Caso("Identidade:Passkeys:Dominio", ("Identidade:Passkeys:Dominio", "https://exemplo.co.mz")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Dominio", null)),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens", null)),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens", null), ("Identidade:Passkeys:Origens", "https://app.exemplo.co.mz")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:1", string.Empty)),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:0", "http://app.exemplo.co.mz")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:0", "https://app.exemplo.co.mz/")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:0", "https://app.exemplo.co.mz/caminho")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:0", "https://outro.example")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:0", "https://malexemplo.co.mz")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:2", "android:apk-key-hash:")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:2", "android:apk-key-hash:abc+/=")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:0", "https://utilizador@exemplo.co.mz")),
        Caso("Identidade:Passkeys:Origens", ("Identidade:Passkeys:Origens:0", "https://utilizador:senha@app.exemplo.co.mz:8443")),
        Caso("Identidade:Externos:Google:ClientIds", ("Identidade:Externos:Google:ClientIds", null), ("Identidade:Externos:Google:ClientIds", "google-web")),
        Caso("Identidade:Externos:Google:ClientIds", ("Identidade:Externos:Google:ClientIds:1", string.Empty)),
        Caso("Identidade:Externos:Apple:ClientIds", ("Identidade:Externos:Apple:ClientIds", null), ("Identidade:Externos:Apple:ClientIds", "mz.co.exemplo.app")),
        Caso("Identidade:Externos:Apple:ClientIds", ("Identidade:Externos:Apple:ClientIds:0", string.Empty)),
        Caso("Identidade:Externos:Microsoft:ClientId", ("Identidade:Externos:Microsoft:ClientId", "nao-e-guid")),
        Caso("Identidade:Externos:Microsoft:ClientId", ("Identidade:Externos:Microsoft:ClientId", "{" + HostApi.ClientIdMicrosoftDeTeste + "}")),
        Caso("Identidade:Externos:Microsoft:ClientId", ("Identidade:Externos:Microsoft:ClientId", HostApi.ClientIdMicrosoftDeTeste.Replace("-", string.Empty, StringComparison.Ordinal))),
        Caso("Identidade:Externos:Microsoft:Inquilinos", ("Identidade:Externos:Microsoft:Inquilinos:0", "{" + HostApi.InquilinoMicrosoftDeTeste + "}")),
        Caso("Identidade:Externos:Microsoft:Inquilinos", ("Identidade:Externos:Microsoft:Inquilinos:0", HostApi.InquilinoMicrosoftDeTeste.Replace("-", string.Empty, StringComparison.Ordinal))),
        Caso("Identidade:Externos:Microsoft:Inquilinos", ("Identidade:Externos:Microsoft:Inquilinos:0", "nao-e-guid")),
        Caso("Identidade:Externos:Microsoft:Inquilinos", ("Identidade:Externos:Microsoft:Inquilinos", null), ("Identidade:Externos:Microsoft:Inquilinos", HostApi.InquilinoMicrosoftDeTeste)),
        Caso("Identidade:Externos:Microsoft:Inquilinos", ("Identidade:Externos:Microsoft:ClientId", null)),
        Caso("Identidade:Externos:Facebook", ("Identidade:Externos:Facebook:AppId", "abc")),
        Caso("Identidade:Externos:Facebook", ("Identidade:Externos:Facebook:AppSecret", null)),
        Caso("Identidade:Externos:Facebook", ("Identidade:Externos:Facebook:AppId", null)),
        Caso("Identidade:Externos:Facebook:VersaoGraph", ("Identidade:Externos:Facebook:VersaoGraph", "23")),
        Caso("Identidade:Externos:Facebook:VersaoGraph", ("Identidade:Externos:Facebook:VersaoGraph", "v27")),
        Caso("Identidade:Externos:Facebook:VersaoGraph", ("Identidade:Externos:Facebook:VersaoGraph", "27.0")),
        Caso("Identidade:Externos:Facebook:VersaoGraph", ("Identidade:Externos:Facebook:VersaoGraph", "v27.0/me")),
        Caso("Identidade:Externos:Facebook:VersaoGraph", ("Identidade:Externos:Facebook:VersaoGraph", "v27.x")),
    ];

    private static TheoryDataRow<string, (string Chave, string? Valor)[]> Caso(string chave, params (string Chave, string? Valor)[] alteracoes) =>
        new(chave, alteracoes);

    [Theory]
    [MemberData(nameof(CasosInvalidos))]
    public void Ler_FormaEntradaInvalida_LancaInvalidOperationException(string chaveEsperada, (string Chave, string? Valor)[] alteracoes)
    {
        var valores = new Dictionary<string, string?>(HostApi.ConfiguracaoFormasEntrada);
        foreach (var (chave, valor) in alteracoes)
        {
            foreach (var existente in valores.Keys.Where(k => k == chave || k.StartsWith(chave + ":", StringComparison.Ordinal)).ToList())
            {
                valores.Remove(existente);
            }

            if (valor is not null)
            {
                valores[chave] = valor;
            }
        }

        var excepcao = Assert.Throws<InvalidOperationException>(() => OpcoesIdentidade.Ler(Configuracao(valores)));

        Assert.Contains(chaveEsperada, excepcao.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Identidade:Passkeys:Origens", "")]
    [InlineData("Identidade:Passkeys:Origens", "  ")]
    [InlineData("Identidade:Externos:Google:ClientIds", "")]
    [InlineData("Identidade:Externos:Google:ClientIds", "  ")]
    [InlineData("Identidade:Externos:Apple:ClientIds", "")]
    [InlineData("Identidade:Externos:Apple:ClientIds", "  ")]
    [InlineData("Identidade:Externos:Microsoft:Inquilinos", "")]
    [InlineData("Identidade:Externos:Microsoft:Inquilinos", "  ")]
    public void Ler_ListaSoComValorVazio_ContaComoAusente(string chave, string valor)
    {
        var opcoes = OpcoesIdentidade.Ler(Configuracao([new(chave, valor)]));

        Assert.Equal(new OpcoesIdentidade(), opcoes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Ler_MicrosoftComInquilinosVazio_AceitaQualquerInquilino(string valor)
    {
        var opcoes = OpcoesIdentidade.Ler(Configuracao(
        [
            new("Identidade:Externos:Microsoft:ClientId", HostApi.ClientIdMicrosoftDeTeste),
            new("Identidade:Externos:Microsoft:Inquilinos", valor),
        ]));

        Assert.Equal(HostApi.ClientIdMicrosoftDeTeste, opcoes.Microsoft!.ClientId);
        Assert.Empty(opcoes.Microsoft.Inquilinos);
    }

    [Fact]
    public void Ler_FacebookSemVersao_UsaOmissao()
    {
        var opcoes = OpcoesIdentidade.Ler(Configuracao(HostApi.ConfiguracaoFormasEntrada));

        Assert.Equal("v27.0", OpcoesFacebook.VersaoGraphOmissao);
        Assert.Equal(OpcoesFacebook.VersaoGraphOmissao, opcoes.Facebook!.VersaoGraph);
    }

    [Fact]
    public void Ler_FacebookComVersao_UsaAConfigurada()
    {
        var valores = new Dictionary<string, string?>(HostApi.ConfiguracaoFormasEntrada) { ["Identidade:Externos:Facebook:VersaoGraph"] = "v28.1" };

        var opcoes = OpcoesIdentidade.Ler(Configuracao(valores));

        Assert.Equal("v28.1", opcoes.Facebook!.VersaoGraph);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FornecedoresActivos_ComOuSemConfiguracao_CoincideComActiva(bool configurados)
    {
        var opcoes = OpcoesIdentidade.Ler(Configuracao(configurados ? HostApi.ConfiguracaoFormasEntrada : []));

        foreach (var nome in LoginExterno.Fornecedores)
        {
            Assert.Equal(opcoes.Activa(Enum.Parse<FormaEntrada>(nome)), opcoes.FornecedoresActivos.Contains(nome));
            Assert.Equal(configurados, opcoes.FornecedoresActivos.Contains(nome));
        }
    }

    [Fact]
    public void ToString_ComFacebook_NaoTemOSegredo()
    {
        var opcoes = OpcoesIdentidade.Ler(Configuracao(HostApi.ConfiguracaoFormasEntrada));

        Assert.DoesNotContain(HostApi.SegredoFacebookDeTeste, opcoes.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(HostApi.SegredoFacebookDeTeste, opcoes.Facebook!.ToString(), StringComparison.Ordinal);
    }

    private static IConfiguration Configuracao(IEnumerable<KeyValuePair<string, string?>> valores) =>
        new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

    [Theory]
    [InlineData("Identidade:AutoRegisto", "talvez")]
    [InlineData("Identidade:RegistosPorIpPorDia", "0")]
    [InlineData("Identidade:RegistosPorIpPorDia", "x")]
    public void Ler_ValorInvalido_LancaInvalidOperationException(string chave, string valor)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [chave] = valor }).Build();

        var excepcao = Assert.Throws<InvalidOperationException>(() => OpcoesIdentidade.Ler(configuracao));

        Assert.Contains(chave, excepcao.Message, StringComparison.Ordinal);
    }
}

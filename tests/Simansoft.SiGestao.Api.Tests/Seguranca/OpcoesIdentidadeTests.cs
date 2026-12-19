using Microsoft.Extensions.Configuration;

using Simansoft.SiGestao.Api.Seguranca;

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
        Assert.Null(opcoes.Passkeys);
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

        Assert.Equal("exemplo.co.mz", opcoes.Passkeys!.Dominio);
        Assert.Equal(["https://app.exemplo.co.mz", "https://exemplo.co.mz:8443", "android:apk-key-hash:abc_DEF-123"], opcoes.Passkeys.Origens);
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
        Caso("Identidade:Externos:Google:ClientIds", ("Identidade:Externos:Google:ClientIds", null), ("Identidade:Externos:Google:ClientIds", "google-web")),
        Caso("Identidade:Externos:Google:ClientIds", ("Identidade:Externos:Google:ClientIds:1", string.Empty)),
        Caso("Identidade:Externos:Apple:ClientIds", ("Identidade:Externos:Apple:ClientIds", null), ("Identidade:Externos:Apple:ClientIds", "mz.co.exemplo.app")),
        Caso("Identidade:Externos:Apple:ClientIds", ("Identidade:Externos:Apple:ClientIds:0", string.Empty)),
        Caso("Identidade:Externos:Microsoft:ClientId", ("Identidade:Externos:Microsoft:ClientId", "nao-e-guid")),
        Caso("Identidade:Externos:Microsoft:Inquilinos", ("Identidade:Externos:Microsoft:Inquilinos:0", "nao-e-guid")),
        Caso("Identidade:Externos:Microsoft:Inquilinos", ("Identidade:Externos:Microsoft:Inquilinos", null), ("Identidade:Externos:Microsoft:Inquilinos", HostApi.InquilinoMicrosoftDeTeste)),
        Caso("Identidade:Externos:Microsoft:Inquilinos", ("Identidade:Externos:Microsoft:ClientId", null)),
        Caso("Identidade:Externos:Facebook", ("Identidade:Externos:Facebook:AppId", "abc")),
        Caso("Identidade:Externos:Facebook", ("Identidade:Externos:Facebook:AppSecret", null)),
        Caso("Identidade:Externos:Facebook", ("Identidade:Externos:Facebook:AppId", null)),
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

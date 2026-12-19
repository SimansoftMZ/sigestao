using System.Buffers.Text;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Testing.Passkeys;

namespace Simansoft.SiGestao.Testing.Tests.Passkeys;

public sealed class AutenticadorPasskeyFalsoTests : IDisposable
{
    private const string Origem = "https://sigestao.test";

    private readonly UtilizadorStoreMemoria _store = new();
    private readonly UserManager<UtilizadorTeste> _gestor;
    private readonly PasskeyHandler<UtilizadorTeste> _handler;
    private readonly DefaultHttpContext _http = new();
    private readonly UtilizadorTeste _utilizador = new() { Nome = "maria" };

    public AutenticadorPasskeyFalsoTests()
    {
        _store.Adicionar(_utilizador);
        _gestor = new UserManager<UtilizadorTeste>(_store, null!, null!, null!, null!, null!, null!, null!, null!);
        var opcoes = new IdentityPasskeyOptions
        {
            ServerDomain = "sigestao.test",
            ValidateOrigin = c => ValueTask.FromResult(c.Origin == Origem),
        };
        _handler = new PasskeyHandler<UtilizadorTeste>(_gestor, Options.Create(opcoes));
    }

    public void Dispose()
    {
        _gestor.Dispose();
        _store.Dispose();
    }

    private async Task<PasskeyAttestationResult> RegistarAsync(AutenticadorPasskeyFalso autenticador)
    {
        var entidade = new PasskeyUserEntity { Id = _utilizador.Id, Name = _utilizador.Nome, DisplayName = _utilizador.Nome };
        var criacao = await _handler.MakeCreationOptionsAsync(entidade, _http);
        var credencial = autenticador.CriarCredencial(criacao.CreationOptionsJson);
        return await _handler.PerformAttestationAsync(new PasskeyAttestationContext
        {
            HttpContext = _http,
            CredentialJson = credencial,
            AttestationState = criacao.AttestationState,
        });
    }

    private async Task<PasskeyAssertionResult<UtilizadorTeste>> AfirmarAsync(AutenticadorPasskeyFalso autenticador, Func<string, string>? alterar = null)
    {
        var pedido = await _handler.MakeRequestOptionsAsync(null, _http);
        var asercao = autenticador.CriarAssercao(pedido.RequestOptionsJson);
        return await _handler.PerformAssertionAsync(new PasskeyAssertionContext
        {
            HttpContext = _http,
            CredentialJson = alterar is null ? asercao : alterar(asercao),
            AssertionState = pedido.AssertionState,
        });
    }

    [Fact]
    public async Task PerformAttestationAsync_CredencialDoAutenticador_Aceita()
    {
        using var autenticador = new AutenticadorPasskeyFalso(Origem) { Contador = 7, ElegivelCopia = true, Copiada = true };

        var resultado = await RegistarAsync(autenticador);

        Assert.True(resultado.Succeeded);
        Assert.Equal(autenticador.CredencialId.ToArray(), resultado.Passkey!.CredentialId);
        Assert.Equal(7u, resultado.Passkey.SignCount);
        Assert.True(resultado.Passkey.IsBackupEligible);
        Assert.True(resultado.Passkey.IsBackedUp);
    }

    [Fact]
    public async Task PerformAttestationAsync_OrigemDiferente_Recusa()
    {
        using var autenticador = new AutenticadorPasskeyFalso("https://outro.test");

        var resultado = await RegistarAsync(autenticador);

        Assert.False(resultado.Succeeded);
        Assert.NotNull(resultado.Failure);
    }

    [Fact]
    public async Task PerformAttestationAsync_SemElegibilidadeNemCopia_FlagsFalsas()
    {
        using var autenticador = new AutenticadorPasskeyFalso(Origem) { ElegivelCopia = false, Copiada = false };

        var resultado = await RegistarAsync(autenticador);

        Assert.True(resultado.Succeeded);
        Assert.False(resultado.Passkey!.IsBackupEligible);
        Assert.False(resultado.Passkey.IsBackedUp);
    }

    [Fact]
    public async Task PerformAssertionAsync_ContadorZero_AceitaComContadorZero()
    {
        using var autenticador = new AutenticadorPasskeyFalso(Origem) { Contador = 0 };
        var registo = await RegistarAsync(autenticador);
        await _gestor.AddOrUpdatePasskeyAsync(_utilizador, registo.Passkey!);

        var resultado = await AfirmarAsync(autenticador);

        Assert.True(resultado.Succeeded);
        Assert.Equal(0u, resultado.Passkey!.SignCount);
    }

    [Fact]
    public void Construtor_OrigemNula_LancaArgumentNull()
    {
        Assert.Throws<ArgumentNullException>(() => new AutenticadorPasskeyFalso(null!));
    }

    [Theory]
    [InlineData("sigestao.test")]
    [InlineData("/relativa/caminho")]
    public void Construtor_OrigemRelativa_LancaArgument(string origem)
    {
        Assert.Throws<ArgumentException>(() => new AutenticadorPasskeyFalso(origem));
    }

    [Fact]
    public async Task PerformAssertionAsync_AssercaoDoAutenticador_Aceita()
    {
        using var autenticador = new AutenticadorPasskeyFalso(Origem);
        var registo = await RegistarAsync(autenticador);
        await _gestor.AddOrUpdatePasskeyAsync(_utilizador, registo.Passkey!);
        autenticador.Contador = 8;

        var resultado = await AfirmarAsync(autenticador);

        Assert.True(resultado.Succeeded);
        Assert.Same(_utilizador, resultado.User);
        Assert.Equal(8u, resultado.Passkey!.SignCount);
    }

    [Fact]
    public async Task PerformAssertionAsync_AssinaturaAlterada_Recusa()
    {
        using var autenticador = new AutenticadorPasskeyFalso(Origem);
        var registo = await RegistarAsync(autenticador);
        await _gestor.AddOrUpdatePasskeyAsync(_utilizador, registo.Passkey!);

        var resultado = await AfirmarAsync(autenticador, json =>
        {
            var no = JsonNode.Parse(json)!;
            var bytes = Base64Url.DecodeFromChars(no["response"]!["signature"]!.GetValue<string>());
            bytes[^1] ^= 0xFF;
            no["response"]!["signature"] = Base64Url.EncodeToString(bytes);
            return no.ToJsonString();
        });

        Assert.False(resultado.Succeeded);
        Assert.NotNull(resultado.Failure);
    }

    [Fact]
    public void Contador_ForaDoIntervalo_LancaArgumentOutOfRange()
    {
        using var autenticador = new AutenticadorPasskeyFalso(Origem);

        Assert.Throws<ArgumentOutOfRangeException>(() => autenticador.Contador = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => autenticador.Contador = uint.MaxValue + 1L);
    }

    [Fact]
    public void CriarAssercao_SemCredencial_LancaInvalidOperation()
    {
        using var autenticador = new AutenticadorPasskeyFalso(Origem);

        Assert.Throws<InvalidOperationException>(() => autenticador.CriarAssercao("""{"challenge":"AAAA","rpId":"sigestao.test"}"""));
    }
}

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class FornecedoresTokensTests
{
    private const string ConfirmacaoEmail = "ConfirmacaoEmail";
    private const string Recuperacao = "Recuperacao";

    // Contentor «sem base»: o contexto nunca é aberto; o armazém de utilizadores é substituído por um em memória.
    private static ServiceProvider Montar(bool armazemEmMemoria = false)
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new HostingEnvironment { ApplicationName = "Testes", ContentRootPath = AppContext.BaseDirectory });
        servicos.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        servicos.AddDataProtection().UseEphemeralDataProtectionProvider();
        servicos.AddSiGestao<ContextoApiTeste>();
        if (armazemEmMemoria)
        {
            servicos.AddScoped<IUserStore<Utilizador>, ArmazemEmMemoria>();
        }

        return servicos.BuildServiceProvider();
    }

    [Fact]
    public void AddSiGestao_FornecedoresTokens_ValidadesDe24hE1h()
    {
        using var contentor = Montar();

        var confirmacao = contentor.GetRequiredService<IOptions<OpcoesTokenConfirmacaoEmail>>().Value;
        var recuperacao = contentor.GetRequiredService<IOptions<OpcoesTokenRecuperacao>>().Value;
        var tokens = contentor.GetRequiredService<IOptions<IdentityOptions>>().Value.Tokens;

        Assert.Equal(TimeSpan.FromHours(24), confirmacao.TokenLifespan);
        Assert.Equal(TimeSpan.FromHours(1), recuperacao.TokenLifespan);
        Assert.Equal(ConfirmacaoEmail, confirmacao.Name);
        Assert.Equal(Recuperacao, recuperacao.Name);
        Assert.Equal(ConfirmacaoEmail, tokens.EmailConfirmationTokenProvider);
        Assert.Equal(Recuperacao, tokens.PasswordResetTokenProvider);
        Assert.Equal(typeof(FornecedorTokenConfirmacaoEmail), tokens.ProviderMap[ConfirmacaoEmail].ProviderType);
        Assert.True(tokens.ProviderMap.ContainsKey(Recuperacao));
    }

    [Fact]
    public async Task VerifyUserToken_TokenDeRecuperacao_NaoConfirmaEmail()
    {
        using var contentor = Montar(armazemEmMemoria: true);
        await using var ambito = contentor.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var utilizador = new Utilizador("Ana", "ana@exemplo.test");
        var tokenConfirmacao = await gestor.GenerateEmailConfirmationTokenAsync(utilizador);
        var tokenRecuperacao = await gestor.GeneratePasswordResetTokenAsync(utilizador);

        Assert.True(await gestor.VerifyUserTokenAsync(utilizador, ConfirmacaoEmail, UserManager<Utilizador>.ConfirmEmailTokenPurpose, tokenConfirmacao));
        Assert.False(await gestor.VerifyUserTokenAsync(utilizador, ConfirmacaoEmail, UserManager<Utilizador>.ConfirmEmailTokenPurpose, tokenRecuperacao));
    }

    // Só o que os fornecedores de tokens usam: o identificador e o carimbo de segurança.
    private sealed class ArmazemEmMemoria : IUserStore<Utilizador>, IUserSecurityStampStore<Utilizador>
    {
        public Task<string> GetUserIdAsync(Utilizador user, CancellationToken cancellationToken) => Task.FromResult(user.Id.ToString());

        public Task<string?> GetSecurityStampAsync(Utilizador user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.CarimboSeguranca);

        public Task<string?> GetUserNameAsync(Utilizador user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Email);

        public Task SetSecurityStampAsync(Utilizador user, string stamp, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SetUserNameAsync(Utilizador user, string? userName, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string?> GetNormalizedUserNameAsync(Utilizador user, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SetNormalizedUserNameAsync(Utilizador user, string? normalizedName, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IdentityResult> CreateAsync(Utilizador user, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IdentityResult> UpdateAsync(Utilizador user, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IdentityResult> DeleteAsync(Utilizador user, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Utilizador?> FindByIdAsync(string userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Utilizador?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}

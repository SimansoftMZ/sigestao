using Microsoft.AspNetCore.Identity;

namespace Simansoft.SiGestao.Testing.Tests.Passkeys;

/// <summary>Utilizador mínimo para os testes do autenticador de passkeys.</summary>
public sealed class UtilizadorTeste
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Nome { get; set; } = "teste";
}

/// <summary>Store em memória, só de teste; o que o handler não chama lança <see cref="NotSupportedException"/>.</summary>
public sealed class UtilizadorStoreMemoria : IUserPasskeyStore<UtilizadorTeste>
{
    private readonly List<UtilizadorTeste> _utilizadores = [];
    private readonly List<(UtilizadorTeste Utilizador, UserPasskeyInfo Passkey)> _passkeys = [];

    public void Adicionar(UtilizadorTeste utilizador) => _utilizadores.Add(utilizador);

    public Task<string> GetUserIdAsync(UtilizadorTeste user, CancellationToken cancellationToken) => Task.FromResult(user.Id);

    public Task<string?> GetUserNameAsync(UtilizadorTeste user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Nome);

    public Task SetUserNameAsync(UtilizadorTeste user, string? userName, CancellationToken cancellationToken)
    {
        user.Nome = userName ?? string.Empty;
        return Task.CompletedTask;
    }

    public Task<string?> GetNormalizedUserNameAsync(UtilizadorTeste user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Nome);

    public Task SetNormalizedUserNameAsync(UtilizadorTeste user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IdentityResult> UpdateAsync(UtilizadorTeste user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);

    public Task<UtilizadorTeste?> FindByIdAsync(string userId, CancellationToken cancellationToken) =>
        Task.FromResult(_utilizadores.Find(u => u.Id == userId));

    public Task<IdentityResult> CreateAsync(UtilizadorTeste user, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IdentityResult> DeleteAsync(UtilizadorTeste user, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<UtilizadorTeste?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task AddOrUpdatePasskeyAsync(UtilizadorTeste user, UserPasskeyInfo passkey, CancellationToken cancellationToken)
    {
        _passkeys.RemoveAll(p => p.Utilizador == user && p.Passkey.CredentialId.AsSpan().SequenceEqual(passkey.CredentialId));
        _passkeys.Add((user, passkey));
        return Task.CompletedTask;
    }

    public Task<IList<UserPasskeyInfo>> GetPasskeysAsync(UtilizadorTeste user, CancellationToken cancellationToken) =>
        Task.FromResult<IList<UserPasskeyInfo>>([.. _passkeys.Where(p => p.Utilizador == user).Select(p => p.Passkey)]);

    public Task<UtilizadorTeste?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken cancellationToken) =>
        Task.FromResult(_passkeys.Where(p => p.Passkey.CredentialId.AsSpan().SequenceEqual(credentialId)).Select(p => p.Utilizador).FirstOrDefault());

    public Task<UserPasskeyInfo?> FindPasskeyAsync(UtilizadorTeste user, byte[] credentialId, CancellationToken cancellationToken) =>
        Task.FromResult(_passkeys.Where(p => p.Utilizador == user && p.Passkey.CredentialId.AsSpan().SequenceEqual(credentialId)).Select(p => p.Passkey).FirstOrDefault());

    public Task RemovePasskeyAsync(UtilizadorTeste user, byte[] credentialId, CancellationToken cancellationToken)
    {
        _passkeys.RemoveAll(p => p.Utilizador == user && p.Passkey.CredentialId.AsSpan().SequenceEqual(credentialId));
        return Task.CompletedTask;
    }

    public void Dispose()
    {
    }
}

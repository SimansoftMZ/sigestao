using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Store do Identity sobre o <see cref="Utilizador"/>. Os utilizadores não se apagam e o email não muda nesta versão.</summary>
internal sealed class UtilizadorStore(SiGestaoDbContext contexto, IdentityErrorDescriber descritor) :
    IUserPasswordStore<Utilizador>,
    IUserEmailStore<Utilizador>,
    IUserLockoutStore<Utilizador>,
    IUserSecurityStampStore<Utilizador>
{
    public void Dispose()
    {
        // O contexto pertence ao contentor.
    }

    public Task<string> GetUserIdAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => u.Id.ToString(), cancellationToken);

    public Task<string?> GetUserNameAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => (string?)u.Email, cancellationToken);

    public Task<string?> GetNormalizedUserNameAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => (string?)u.EmailNormalizado, cancellationToken);

    public Task SetUserNameAsync(Utilizador user, string? userName, CancellationToken cancellationToken) =>
        Escrever(user, u => ExigirIgual(userName, u.Email, "O email de um utilizador não muda nesta versão."), cancellationToken);

    public Task SetNormalizedUserNameAsync(Utilizador user, string? normalizedName, CancellationToken cancellationToken) =>
        Escrever(user, u => ExigirIgual(normalizedName, u.EmailNormalizado, "O email de um utilizador não muda nesta versão."), cancellationToken);

    public Task<string?> GetEmailAsync(Utilizador user, CancellationToken cancellationToken) =>
        GetUserNameAsync(user, cancellationToken);

    public Task<string?> GetNormalizedEmailAsync(Utilizador user, CancellationToken cancellationToken) =>
        GetNormalizedUserNameAsync(user, cancellationToken);

    public Task SetEmailAsync(Utilizador user, string? email, CancellationToken cancellationToken) =>
        SetUserNameAsync(user, email, cancellationToken);

    public Task SetNormalizedEmailAsync(Utilizador user, string? normalizedEmail, CancellationToken cancellationToken) =>
        SetNormalizedUserNameAsync(user, normalizedEmail, cancellationToken);

    // ponytail: o 3b traz o EmailConfirmado; até lá nenhum email está confirmado.
    public Task<bool> GetEmailConfirmedAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, _ => false, cancellationToken);

    public Task SetEmailConfirmedAsync(Utilizador user, bool confirmed, CancellationToken cancellationToken) =>
        throw new NotSupportedException("A confirmação do email não existe nesta versão.");

    public async Task<IdentityResult> CreateAsync(Utilizador user, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        ExigirSoOUtilizador(user);
        contexto.Add(user);
        try
        {
            await contexto.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            contexto.Entry(user).State = EntityState.Detached;
            throw;
        }

        return IdentityResult.Success;
    }

    public async Task<IdentityResult> UpdateAsync(Utilizador user, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        ExigirSoOUtilizador(user);
        if (contexto.Entry(user).State == EntityState.Detached)
        {
            // O validador do Identity pode já ter carregado outra instância do mesmo utilizador: larga-se, vale a recebida.
            foreach (var outra in contexto.ChangeTracker.Entries<Utilizador>().Where(e => e.Entity.Id == user.Id).ToList())
            {
                outra.State = EntityState.Detached;
            }

            contexto.Update(user);
        }

        try
        {
            await contexto.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return IdentityResult.Success;
        }
        catch (DbUpdateConcurrencyException)
        {
            // O contexto já pôs Versao = original + 1; repõe-se para a instância largada não passar por cima de outro pedido.
            var entrada = contexto.Entry(user);
            var versao = entrada.Property(nameof(Entidade.Versao));
            versao.CurrentValue = versao.OriginalValue;
            entrada.State = EntityState.Detached;
            return IdentityResult.Failed(descritor.ConcurrencyFailure());
        }
    }

    public Task<IdentityResult> DeleteAsync(Utilizador user, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Os utilizadores não se apagam; desactivam-se.");

    public Task<Utilizador?> FindByIdAsync(string userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Guid.TryParse(userId, out var id)
            ? contexto.Set<Utilizador>().FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
            : Task.FromResult<Utilizador?>(null);
    }

    public Task<Utilizador?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        FindByEmailAsync(normalizedUserName, cancellationToken);

    public Task<Utilizador?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return contexto.Set<Utilizador>().FirstOrDefaultAsync(u => u.EmailNormalizado == normalizedEmail, cancellationToken);
    }

    public Task SetPasswordHashAsync(Utilizador user, string? passwordHash, CancellationToken cancellationToken) =>
        Escrever(user, u => u.HashPalavraPasse = passwordHash, cancellationToken);

    public Task<string?> GetPasswordHashAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => u.HashPalavraPasse, cancellationToken);

    public Task<bool> HasPasswordAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => !string.IsNullOrEmpty(u.HashPalavraPasse), cancellationToken);

    public Task<DateTimeOffset?> GetLockoutEndDateAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => u.BloqueadoAte is { } fim
            ? (DateTimeOffset?)new DateTimeOffset(DateTime.SpecifyKind(fim, DateTimeKind.Utc))
            : null, cancellationToken);

    public Task SetLockoutEndDateAsync(Utilizador user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken) =>
        Escrever(user, u => u.BloqueadoAte = lockoutEnd?.UtcDateTime, cancellationToken);

    public Task<int> IncrementAccessFailedCountAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => ++u.TentativasFalhadas, cancellationToken);

    public Task ResetAccessFailedCountAsync(Utilizador user, CancellationToken cancellationToken) =>
        Escrever(user, u => u.TentativasFalhadas = 0, cancellationToken);

    public Task<int> GetAccessFailedCountAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => u.TentativasFalhadas, cancellationToken);

    // O bloqueio vale para todos os utilizadores.
    public Task<bool> GetLockoutEnabledAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, _ => true, cancellationToken);

    public Task SetLockoutEnabledAsync(Utilizador user, bool enabled, CancellationToken cancellationToken) =>
        Escrever(user, _ => { }, cancellationToken);

    public Task SetSecurityStampAsync(Utilizador user, string stamp, CancellationToken cancellationToken) =>
        Escrever(user, u => u.CarimboSeguranca = stamp, cancellationToken);

    public Task<string?> GetSecurityStampAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => (string?)u.CarimboSeguranca, cancellationToken);

    // O store grava o contexto do pedido: recusa-se gravar com outras alterações pendentes, que seriam gravadas às escondidas.
    private void ExigirSoOUtilizador(Utilizador user)
    {
        contexto.ChangeTracker.DetectChanges();
        if (contexto.ChangeTracker.Entries().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
            && !(e.Entity is Utilizador u && u.Id == user.Id)))
        {
            throw new InvalidOperationException("O UtilizadorStore só grava o utilizador: o contexto tem outras alterações pendentes.");
        }
    }

    private static void Validar(Utilizador user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static Task<T> Ler<T>(Utilizador user, Func<Utilizador, T> leitura, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        return Task.FromResult(leitura(user));
    }

    private static Task Escrever(Utilizador user, Action<Utilizador> escrita, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        escrita(user);
        return Task.CompletedTask;
    }

    private static void ExigirIgual(string? recebido, string actual, string mensagem)
    {
        if (!string.Equals(recebido, actual, StringComparison.Ordinal))
        {
            throw new NotSupportedException(mensagem);
        }
    }
}

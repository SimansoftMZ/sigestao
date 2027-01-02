using System.Text;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Store do Identity sobre o <see cref="Utilizador"/>, as suas chaves de acesso e os seus logins externos. Os utilizadores não se apagam e o email não muda nesta versão.</summary>
internal sealed class UtilizadorStore(SiGestaoDbContext contexto, IdentityErrorDescriber descritor, TimeProvider relogio) :
    IUserPasswordStore<Utilizador>,
    IUserEmailStore<Utilizador>,
    IUserLockoutStore<Utilizador>,
    IUserSecurityStampStore<Utilizador>,
    IUserPasskeyStore<Utilizador>,
    IUserLoginStore<Utilizador>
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

    public Task<bool> GetEmailConfirmedAsync(Utilizador user, CancellationToken cancellationToken) =>
        Ler(user, u => u.EmailConfirmado, cancellationToken);

    public Task SetEmailConfirmedAsync(Utilizador user, bool confirmed, CancellationToken cancellationToken) =>
        Escrever(user, u => u.EmailConfirmado = confirmed, cancellationToken);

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

            var guardado = await contexto.Set<Utilizador>().AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == user.Id, cancellationToken).ConfigureAwait(false);
            contexto.Update(user);
            if (guardado is not null)
            {
                // O Update toma os valores recebidos por originais: repõem-se os guardados, para a auditoria ter o «antes».
                // A Versao recebida continua a decidir o conflito.
                var valores = contexto.Entry(guardado);
                foreach (var propriedade in contexto.Entry(user).Properties
                    .Where(p => p.Metadata.Name is not (nameof(Entidade.Id) or nameof(Entidade.Versao))))
                {
                    propriedade.OriginalValue = valores.Property(propriedade.Metadata.Name).CurrentValue;
                }
            }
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

    // Só marca no contexto: quem chama grava (o UserManager, pelo UpdateAsync).
    public async Task AddOrUpdatePasskeyAsync(Utilizador user, UserPasskeyInfo passkey, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        ArgumentNullException.ThrowIfNull(passkey);
        var existente = await ProcurarChave(user.Id, passkey.CredentialId).AsTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (existente is not null)
        {
            existente.Contador = passkey.SignCount;
            existente.ComCopia = passkey.IsBackedUp;
            existente.UtilizadorVerificado = passkey.IsUserVerified;
            if (passkey.Name is { } nome)
            {
                existente.Nome = nome;
            }

            return;
        }

        var nomeNovo = passkey.Name ?? throw new InvalidOperationException("Uma chave de acesso nova tem de ter nome.");
        contexto.Add(new ChaveAcesso(
            user.Id,
            passkey.CredentialId,
            passkey.PublicKey,
            passkey.SignCount,
            passkey.Transports is { Length: > 0 } transportes ? string.Join(',', transportes) : null,
            new byte[16],
            passkey.IsBackupEligible,
            passkey.IsBackedUp,
            passkey.IsUserVerified,
            passkey.AttestationObject,
            passkey.ClientDataJson,
            nomeNovo,
            relogio.GetUtcNow().UtcDateTime));
    }

    public async Task<IList<UserPasskeyInfo>> GetPasskeysAsync(Utilizador user, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        var chaves = await contexto.Set<ChaveAcesso>().AsNoTracking()
            .Where(c => c.UtilizadorId == user.Id)
            .OrderBy(c => c.CriadaEm).ThenBy(c => c.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. chaves.Select(Informacao)];
    }

    public async Task<UserPasskeyInfo?> FindPasskeyAsync(Utilizador user, byte[] credentialId, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        var chave = await ProcurarChave(user.Id, credentialId).AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return chave is null ? null : Informacao(chave);
    }

    public async Task<Utilizador?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(credentialId);
        var dono = await ChaveAcesso.ProcurarPorCredencial(contexto.Set<ChaveAcesso>().AsNoTracking(), credentialId)
            .Select(c => (Guid?)c.UtilizadorId)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return dono is { } id ? await contexto.Set<Utilizador>().FirstOrDefaultAsync(u => u.Id == id, cancellationToken).ConfigureAwait(false) : null;
    }

    // Marca para apagar; quem chama grava.
    public async Task RemovePasskeyAsync(Utilizador user, byte[] credentialId, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        if (await ProcurarChave(user.Id, credentialId).AsTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) is { } chave)
        {
            contexto.Remove(chave);
        }
    }

    // Só marca no contexto: quem chama grava (o UserManager, pelo UpdateAsync).
    public async Task AddLoginAsync(Utilizador user, UserLoginInfo login, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        ArgumentNullException.ThrowIfNull(login);
        var agora = relogio.GetUtcNow().UtcDateTime;
        var existente = await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>(), login.LoginProvider, login.ProviderKey).AsTracking()
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (existente is null)
        {
            contexto.Add(new LoginExterno(user.Id, login.LoginProvider, login.ProviderKey, (login as InformacaoLoginExterno)?.Email, agora));
        }
        else if (existente.RemovidoEm is not null && (login as InformacaoLoginExterno)?.PodeReactivar != false)
        {
            existente.Reactivar(user.Id, agora);
        }
        else
        {
            throw new InvalidOperationException("O login externo já está associado ou foi removido.");
        }
    }

    public async Task<Utilizador?> FindByLoginAsync(string loginProvider, string providerKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guid? dono;
        try
        {
            dono = await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsNoTracking(), loginProvider, providerKey)
                .Where(l => l.RemovidoEm == null)
                .Select(l => (Guid?)l.UtilizadorId)
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return dono is { } id ? await contexto.Set<Utilizador>().FirstOrDefaultAsync(u => u.Id == id, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<IList<UserLoginInfo>> GetLoginsAsync(Utilizador user, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        var logins = await contexto.Set<LoginExterno>().AsNoTracking()
            .Where(l => l.UtilizadorId == user.Id && l.RemovidoEm == null)
            .OrderBy(l => l.CriadoEm).ThenBy(l => l.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. logins.Select(l => new UserLoginInfo(l.Fornecedor, Encoding.UTF8.GetString(l.ChaveFornecedor), l.Fornecedor))];
    }

    // Marca como removido; quem chama grava.
    public async Task RemoveLoginAsync(Utilizador user, string loginProvider, string providerKey, CancellationToken cancellationToken)
    {
        Validar(user, cancellationToken);
        if (await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>(), loginProvider, providerKey)
            .Where(l => l.UtilizadorId == user.Id && l.RemovidoEm == null).AsTracking()
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) is { } login)
        {
            login.Remover(relogio.GetUtcNow().UtcDateTime);
        }
    }

    private IQueryable<ChaveAcesso> ProcurarChave(Guid utilizadorId, byte[] credencialId)
    {
        ArgumentNullException.ThrowIfNull(credencialId);
        return ChaveAcesso.ProcurarPorCredencial(contexto.Set<ChaveAcesso>(), credencialId).Where(c => c.UtilizadorId == utilizadorId);
    }

    private static UserPasskeyInfo Informacao(ChaveAcesso c) =>
        new(c.CredencialId, c.ChavePublica, new DateTimeOffset(DateTime.SpecifyKind(c.CriadaEm, DateTimeKind.Utc)), checked((uint)c.Contador), c.Transportes?.Split(','), c.UtilizadorVerificado, c.ElegivelCopia, c.ComCopia, c.ObjectoAtestacao, c.ClientDataJson)
        {
            Name = c.Nome,
        };

    // O store grava o contexto do pedido: recusa-se gravar com outras alterações pendentes, que seriam gravadas às escondidas.
    // Um evento de auditoria novo passa: regista-se para ir na mesma gravação do utilizador.
    private void ExigirSoOUtilizador(Utilizador user)
    {
        contexto.ChangeTracker.DetectChanges();
        if (contexto.ChangeTracker.Entries().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
            && !(e.Entity is Utilizador u && u.Id == user.Id)
            && !(e.Entity is ChaveAcesso c && c.UtilizadorId == user.Id)
            && !(e.Entity is LoginExterno l && l.UtilizadorId == user.Id)
            && !(e.Entity is RegistoAuditoria && e.State == EntityState.Added)))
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

/// <summary>Dados de um login externo a associar, com o email dado pelo fornecedor, que o <see cref="UserLoginInfo"/> não tem, e a indicação de se pode reactivar um par removido.</summary>
internal sealed class InformacaoLoginExterno(string fornecedor, string chave, string? email, bool podeReactivar = true) : UserLoginInfo(fornecedor, chave, fornecedor)
{
    public string? Email { get; } = email;

    public bool PodeReactivar { get; } = podeReactivar;
}

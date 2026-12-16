using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>
/// Cria o perfil Administrador de uma empresa, dá, muda e retira acessos sem escalada de privilégios e protege os últimos administradores.
/// </summary>
/// <remarks>
/// Todas as operações correm dentro da transacção do chamador, com o isolamento por omissão, READ COMMITTED (incluindo a variante por versões, RCSI).
/// Com isolamento mais alto, o SGBD recusa a segunda transacção com erro de serialização ou impasse.
/// Depois de qualquer excepção de uma operação, o chamador desfaz a transacção e, se quiser repetir, abre outra.
/// A ordem é sempre: bloquear, ler, contar, gravar.
/// </remarks>
public static class GestorAcessos
{
    /// <summary>Mensagem da recusa de deixar a instalação sem administrador activo.</summary>
    public const string MensagemUltimoAdministradorInstalacao = "A instalação tem de ficar com pelo menos um administrador activo.";

    internal const string MensagemNaoCabe = "O perfil não cabe nas permissões do autor.";
    internal const string MensagemSemAcesso = "O autor não tem acesso à empresa activa.";
    internal const string MensagemJaTemAcesso = "O utilizador já tem acesso à empresa activa.";
    internal const string MensagemUltimoAdministrador = "A empresa tem de ficar com pelo menos um acesso com o perfil Administrador.";

    /// <summary>Cria o perfil Administrador da empresa activa e o acesso do utilizador a ele.</summary>
    /// <param name="contexto">Contexto com transacção activa, sem alterações pendentes e com empresa activa.</param>
    /// <param name="utilizadorId">Utilizador que fica com o perfil Administrador.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O acesso criado; só fica definitivo quando o chamador confirmar a transacção.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido ou a empresa já tem Administrador.</exception>
    /// <exception cref="ArgumentException">O utilizador não existe.</exception>
    [CLSCompliant(false)]
    public static async Task<Acesso> CriarPerfilAdministradorAsync(SiGestaoDbContext contexto, Guid utilizadorId, CancellationToken ct)
    {
        ValidarContexto(contexto, exigeEmpresa: true);

        if (!await contexto.Set<Utilizador>().AsNoTracking().AnyAsync(u => u.Id == utilizadorId, ct).ConfigureAwait(false))
        {
            throw new ArgumentException("O utilizador não existe.", nameof(utilizadorId));
        }

        if (await contexto.Set<Perfil>().AsNoTracking().AnyAsync(p => p.Administrador, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException("A empresa activa já tem perfil Administrador.");
        }

        var perfil = Perfil.CriarAdministrador();
        var acesso = new Acesso(utilizadorId, perfil.Id);
        contexto.Add(perfil);
        contexto.Add(acesso);
        await GravarAsync(contexto, [perfil, acesso], ct).ConfigureAwait(false);
        return acesso;
    }

    /// <summary>Dá a um utilizador acesso à empresa activa, com um perfil que caiba nas permissões do autor.</summary>
    /// <param name="contexto">Contexto com transacção activa, sem alterações pendentes e com empresa activa.</param>
    /// <param name="autorId">Utilizador que pede.</param>
    /// <param name="utilizadorId">Utilizador que recebe o acesso.</param>
    /// <param name="perfilId">Perfil do acesso.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O acesso criado; só fica definitivo quando o chamador confirmar a transacção.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido, a empresa não tem Administrador ou o utilizador já tem acesso.</exception>
    /// <exception cref="ArgumentException">O perfil ou o utilizador não existe.</exception>
    /// <exception cref="UnauthorizedAccessException">O autor não tem acesso à empresa activa ou o perfil não cabe nas suas permissões.</exception>
    [CLSCompliant(false)]
    public static async Task<Acesso> DarAcessoAsync(SiGestaoDbContext contexto, Guid autorId, Guid utilizadorId, Guid perfilId, CancellationToken ct)
    {
        ValidarContexto(contexto, exigeEmpresa: true);
        await BloquearAdministradorAsync(contexto, ct).ConfigureAwait(false);

        var autor = await LerAutorAsync(contexto, autorId, ct).ConfigureAwait(false);
        var perfil = await LerPermissoesAsync(contexto, perfilId, ct).ConfigureAwait(false)
            ?? throw new ArgumentException("O perfil não existe na empresa activa.", nameof(perfilId));
        if (!Cabe(perfil, autor))
        {
            throw NaoCabe();
        }

        if (!await contexto.Set<Utilizador>().AsNoTracking().AnyAsync(u => u.Id == utilizadorId, ct).ConfigureAwait(false))
        {
            throw new ArgumentException("O utilizador não existe.", nameof(utilizadorId));
        }

        if (await contexto.Set<Acesso>().AsNoTracking().AnyAsync(a => a.UtilizadorId == utilizadorId, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException(MensagemJaTemAcesso);
        }

        var acesso = new Acesso(utilizadorId, perfilId);
        contexto.Add(acesso);
        await GravarAsync(contexto, [acesso], ct).ConfigureAwait(false);
        return acesso;
    }

    /// <summary>Muda o perfil de um acesso da empresa activa; o perfil actual e o novo têm de caber nas permissões do autor.</summary>
    /// <param name="contexto">Contexto com transacção activa, sem alterações pendentes e com empresa activa.</param>
    /// <param name="autorId">Utilizador que pede.</param>
    /// <param name="acessoId">Acesso a mudar.</param>
    /// <param name="versao">Versão do acesso que o chamador leu.</param>
    /// <param name="perfilId">Novo perfil.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O acesso alterado; só fica definitivo quando o chamador confirmar a transacção.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido, a empresa não tem Administrador ou o acesso é o do último Administrador.</exception>
    /// <exception cref="ArgumentException">O acesso ou o perfil não existe.</exception>
    /// <exception cref="UnauthorizedAccessException">O autor não tem acesso à empresa activa ou um dos perfis não cabe nas suas permissões.</exception>
    /// <exception cref="DbUpdateConcurrencyException">A versão não é a do acesso.</exception>
    [CLSCompliant(false)]
    public static async Task<Acesso> MudarAcessoAsync(SiGestaoDbContext contexto, Guid autorId, Guid acessoId, int versao, Guid perfilId, CancellationToken ct)
    {
        ValidarContexto(contexto, exigeEmpresa: true);
        await BloquearAdministradorAsync(contexto, ct).ConfigureAwait(false);

        var autor = await LerAutorAsync(contexto, autorId, ct).ConfigureAwait(false);
        var acesso = await LerAcessoAsync(contexto, acessoId, ct).ConfigureAwait(false);
        try
        {
            var actual = await LerPerfilDoAcessoAsync(contexto, acesso, autor, ct).ConfigureAwait(false);
            var novo = await LerPermissoesAsync(contexto, perfilId, ct).ConfigureAwait(false)
                ?? throw new ArgumentException("O perfil não existe na empresa activa.", nameof(perfilId));
            if (!Cabe(novo, autor))
            {
                throw NaoCabe();
            }

            if (acesso.Versao != versao)
            {
                throw new DbUpdateConcurrencyException("O acesso foi alterado entretanto; leia-o de novo.");
            }

            if (actual.Administrador && !novo.Administrador)
            {
                await RecusarUltimoAdministradorAsync(contexto, acesso.PerfilId, ct).ConfigureAwait(false);
            }

            acesso.PerfilId = perfilId;
            await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            contexto.Entry(acesso).State = EntityState.Detached;
            throw;
        }

        return acesso;
    }

    /// <summary>Retira um acesso da empresa activa; o perfil do acesso tem de caber nas permissões do autor.</summary>
    /// <param name="contexto">Contexto com transacção activa, sem alterações pendentes e com empresa activa.</param>
    /// <param name="autorId">Utilizador que pede.</param>
    /// <param name="acessoId">Acesso a retirar.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <exception cref="InvalidOperationException">O contexto é inválido, a empresa não tem Administrador ou o acesso é o do último Administrador.</exception>
    /// <exception cref="ArgumentException">O acesso não existe.</exception>
    /// <exception cref="UnauthorizedAccessException">O autor não tem acesso à empresa activa ou o perfil não cabe nas suas permissões.</exception>
    [CLSCompliant(false)]
    public static async Task RetirarAcessoAsync(SiGestaoDbContext contexto, Guid autorId, Guid acessoId, CancellationToken ct)
    {
        ValidarContexto(contexto, exigeEmpresa: true);
        await BloquearAdministradorAsync(contexto, ct).ConfigureAwait(false);

        var autor = await LerAutorAsync(contexto, autorId, ct).ConfigureAwait(false);
        var acesso = await LerAcessoAsync(contexto, acessoId, ct).ConfigureAwait(false);
        try
        {
            var actual = await LerPerfilDoAcessoAsync(contexto, acesso, autor, ct).ConfigureAwait(false);
            if (actual.Administrador)
            {
                await RecusarUltimoAdministradorAsync(contexto, acesso.PerfilId, ct).ConfigureAwait(false);
            }

            contexto.Remove(acesso);
            await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            contexto.Entry(acesso).State = EntityState.Detached;
            throw;
        }
    }

    /// <summary>Altera o nome, o estado activo e a marca de administrador da instalação de um utilizador, com ou sem empresa activa.</summary>
    /// <param name="contexto">Contexto com transacção activa e sem alterações pendentes.</param>
    /// <param name="utilizadorId">Utilizador a alterar.</param>
    /// <param name="versao">Versão do utilizador que o chamador leu.</param>
    /// <param name="nome">Novo nome.</param>
    /// <param name="activo">Novo estado activo.</param>
    /// <param name="administradorInstalacao">Nova marca de administrador da instalação.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O utilizador alterado; só fica definitivo quando o chamador confirmar a transacção.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido ou o utilizador é o último administrador activo da instalação.</exception>
    /// <exception cref="ArgumentException">O utilizador não existe ou o nome é inválido.</exception>
    /// <exception cref="DbUpdateConcurrencyException">A versão não é a do utilizador.</exception>
    [CLSCompliant(false)]
    public static async Task<Utilizador> AlterarUtilizadorAsync(SiGestaoDbContext contexto, Guid utilizadorId, int versao, string nome, bool activo, bool administradorInstalacao, CancellationToken ct)
    {
        ValidarContexto(contexto, exigeEmpresa: false);

        var alvo = await contexto.Set<Utilizador>().AsNoTracking()
            .Where(u => u.Id == utilizadorId)
            .Select(u => new { u.Activo, u.AdministradorInstalacao })
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false)
            ?? throw new ArgumentException("O utilizador não existe.", nameof(utilizadorId));
        var perde = alvo.Activo && alvo.AdministradorInstalacao && (!activo || !administradorInstalacao);

        if (perde)
        {
            // O alvo entra sempre no bloqueio: se outra transacção o desactivar entretanto, não pode ser reactivado antes da releitura.
            await contexto.Set<Utilizador>()
                .Where(u => (u.AdministradorInstalacao && u.Activo) || u.Id == utilizadorId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Versao, x => x.Versao + 1), ct)
                .ConfigureAwait(false);
        }

        Largar<Utilizador>(contexto, utilizadorId);
        var utilizador = await contexto.Set<Utilizador>().AsTracking()
            .SingleOrDefaultAsync(u => u.Id == utilizadorId, ct)
            .ConfigureAwait(false)
            ?? throw new ArgumentException("O utilizador não existe.", nameof(utilizadorId));
        try
        {
            var noConjunto = utilizador.Activo && utilizador.AdministradorInstalacao;

            // Promovido entre as leituras: sem bloqueio nem contagem, não se pode retirar o estado ou a marca.
            if (!perde && noConjunto && (!activo || !administradorInstalacao))
            {
                throw new DbUpdateConcurrencyException("O utilizador foi alterado entretanto; leia-o de novo.");
            }

            if (perde && noConjunto
                && !await contexto.Set<Utilizador>().AsNoTracking()
                    .AnyAsync(u => u.Id != utilizadorId && u.AdministradorInstalacao && u.Activo, ct)
                    .ConfigureAwait(false))
            {
                throw new InvalidOperationException(MensagemUltimoAdministradorInstalacao);
            }

            if (utilizador.Versao != (perde ? versao + 1 : versao))
            {
                throw new DbUpdateConcurrencyException("O utilizador foi alterado entretanto; leia-o de novo.");
            }

            utilizador.Nome = nome;
            utilizador.Activo = activo;
            utilizador.AdministradorInstalacao = administradorInstalacao;
            await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            contexto.Entry(utilizador).State = EntityState.Detached;
            throw;
        }

        return utilizador;
    }

    private static void ValidarContexto(SiGestaoDbContext contexto, bool exigeEmpresa)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        if (contexto.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("O GestorAcessos exige uma transacção activa.");
        }

        contexto.ChangeTracker.DetectChanges();
        if (contexto.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("O GestorAcessos exige um contexto sem alterações pendentes.");
        }

        if (exigeEmpresa && contexto.EmpresaActualId is null)
        {
            throw new InvalidOperationException("Não há empresa activa para gerir acessos.");
        }
    }

    // Procura pelo nome para o SQL Server usar a igualdade completa do índice único e só tocar na linha desta empresa.
    private static async Task BloquearAdministradorAsync(SiGestaoDbContext contexto, CancellationToken ct)
    {
        var linhas = await contexto.Set<Perfil>()
            .Where(p => p.Administrador && p.Nome == Perfil.NomeAdministrador)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Versao, x => x.Versao + 1), ct)
            .ConfigureAwait(false);
        if (linhas == 0)
        {
            throw new InvalidOperationException("A empresa activa não tem perfil Administrador.");
        }
    }

    private static async Task<(bool Administrador, HashSet<string> Codigos)?> LerPermissoesAsync(SiGestaoDbContext contexto, Guid perfilId, CancellationToken ct)
    {
        var administrador = await contexto.Set<Perfil>().AsNoTracking()
            .Where(p => p.Id == perfilId)
            .Select(p => (bool?)p.Administrador)
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
        if (administrador is null)
        {
            return null;
        }

        var codigos = await contexto.Set<PerfilPermissao>().AsNoTracking()
            .Where(pp => pp.PerfilId == perfilId)
            .Select(pp => pp.Permissao)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return (administrador.Value, new HashSet<string>(codigos, StringComparer.Ordinal));
    }

    private static async Task<(bool Administrador, HashSet<string> Codigos)> LerAutorAsync(SiGestaoDbContext contexto, Guid autorId, CancellationToken ct)
    {
        var perfilId = await contexto.Set<Acesso>().AsNoTracking()
            .Where(a => a.UtilizadorId == autorId)
            .Select(a => (Guid?)a.PerfilId)
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
        return perfilId is null ? throw SemAcesso() : await LerPermissoesAsync(contexto, perfilId.Value, ct).ConfigureAwait(false) ?? throw SemAcesso();
    }

    private static async Task<Acesso> LerAcessoAsync(SiGestaoDbContext contexto, Guid acessoId, CancellationToken ct)
    {
        Largar<Acesso>(contexto, acessoId);
        return await contexto.Set<Acesso>().AsTracking()
            .SingleOrDefaultAsync(a => a.Id == acessoId, ct)
            .ConfigureAwait(false)
            ?? throw new ArgumentException("O acesso não existe na empresa activa.", nameof(acessoId));
    }

    private static async Task<(bool Administrador, HashSet<string> Codigos)> LerPerfilDoAcessoAsync(SiGestaoDbContext contexto, Acesso acesso, (bool Administrador, HashSet<string> Codigos) autor, CancellationToken ct)
    {
        var perfil = await LerPermissoesAsync(contexto, acesso.PerfilId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("O perfil do acesso não existe na empresa activa.");
        return Cabe(perfil, autor) ? perfil : throw NaoCabe();
    }

    private static async Task RecusarUltimoAdministradorAsync(SiGestaoDbContext contexto, Guid perfilAdministradorId, CancellationToken ct)
    {
        if (await contexto.Set<Acesso>().AsNoTracking().CountAsync(a => a.PerfilId == perfilAdministradorId, ct).ConfigureAwait(false) <= 1)
        {
            throw new InvalidOperationException(MensagemUltimoAdministrador);
        }
    }

    // Num autor Administrador cabe tudo; o Administrador só cabe num Administrador.
    internal static bool Cabe((bool Administrador, HashSet<string> Codigos) perfil, (bool Administrador, HashSet<string> Codigos) autor) =>
        autor.Administrador || (!perfil.Administrador && perfil.Codigos.IsSubsetOf(autor.Codigos));

    private static UnauthorizedAccessException NaoCabe() => new(MensagemNaoCabe);

    private static UnauthorizedAccessException SemAcesso() => new(MensagemSemAcesso);

    private static void Largar<T>(SiGestaoDbContext contexto, Guid id)
        where T : Entidade
    {
        foreach (var entrada in contexto.ChangeTracker.Entries<T>().Where(e => e.Entity.Id == id).ToList())
        {
            entrada.State = EntityState.Detached;
        }
    }

    private static async Task GravarAsync(SiGestaoDbContext contexto, object[] acrescentados, CancellationToken ct)
    {
        try
        {
            await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            foreach (var entidade in acrescentados)
            {
                contexto.Entry(entidade).State = EntityState.Detached;
            }

            throw;
        }
    }
}

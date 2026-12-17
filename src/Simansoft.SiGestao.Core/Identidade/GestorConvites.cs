using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>
/// Regras dos convites da empresa activa: convidar, cancelar, reenviar e aceitar, sem escalada de privilégios.
/// </summary>
/// <remarks>
/// Corre dentro da transacção do chamador, com o bloqueio do perfil Administrador do <see cref="GestorAcessos"/>, na ordem validar, bloquear, ler, contar, gravar.
/// Depois de qualquer excepção, o chamador desfaz a transacção e, se quiser repetir, abre outra.
/// </remarks>
public static class GestorConvites
{
    internal const string MensagemNaoPendente = "O convite não está pendente.";
    internal const string MensagemExpirado = "O convite expirou.";
    internal const string MensagemPerfilApagado = "O perfil do convite foi apagado.";
    internal const string MensagemEmailPorConfirmar = "A conta tem o email por confirmar.";
    internal const string MensagemConvidante = "Quem enviou o convite já não o pode dar.";
    internal const string MensagemConviteAlterado = "O convite foi alterado entretanto; leia-o de novo.";

    /// <summary>Convida um email; se já houver conta confirmada, dá-lhe logo o acesso.</summary>
    /// <param name="contexto">Contexto com transacção activa, sem alterações pendentes e com empresa activa.</param>
    /// <param name="autorId">Utilizador que convida.</param>
    /// <param name="email">Email convidado.</param>
    /// <param name="perfilId">Perfil do convite.</param>
    /// <param name="relogio">Relógio que dá o instante actual.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O convite criado, ou o acesso dado se a conta já estava confirmada.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido, a empresa não tem Administrador ou a conta já tem acesso.</exception>
    /// <exception cref="ArgumentException">O email é inválido ou o perfil não existe.</exception>
    /// <exception cref="UnauthorizedAccessException">O autor não tem acesso à empresa activa ou um perfil não cabe nas suas permissões.</exception>
    [CLSCompliant(false)]
    public static async Task<(Convite? Convite, Acesso? Acesso)> ConvidarAsync(SiGestaoDbContext contexto, Guid autorId, string email, Guid perfilId, TimeProvider relogio, CancellationToken ct)
    {
        GestorAcessos.ValidarContexto(contexto, exigeEmpresa: true, nameof(GestorConvites));
        var normalizado = Utilizador.NormalizarEmail(email);
        await GestorAcessos.BloquearAdministradorAsync(contexto, ct).ConfigureAwait(false);

        var autor = await GestorAcessos.LerAutorAsync(contexto, autorId, ct).ConfigureAwait(false);
        var perfil = await GestorAcessos.LerPermissoesAsync(contexto, perfilId, ct).ConfigureAwait(false)
            ?? throw new ArgumentException("O perfil não existe na empresa activa.", nameof(perfilId));
        if (!GestorAcessos.Cabe(perfil, autor))
        {
            throw GestorAcessos.NaoCabe();
        }

        var conta = await contexto.Set<Utilizador>().AsNoTracking()
            .Where(u => u.EmailNormalizado == normalizado)
            .Select(u => new { u.Id, u.EmailConfirmado })
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);
        if (conta is not null && await contexto.Set<Acesso>().AsNoTracking().AnyAsync(a => a.UtilizadorId == conta.Id, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException(GestorAcessos.MensagemJaTemAcesso);
        }

        if (conta is { EmailConfirmado: true })
        {
            return (null, await GestorAcessos.ConcederAsync(contexto, autor, conta.Id, normalizado, perfilId, aceite: null, ct).ConfigureAwait(false));
        }

        List<Convite> pendentes = [];
        Convite? convite = null;
        try
        {
            pendentes = await contexto.Set<Convite>().AsTracking()
                .Where(c => c.Estado == EstadoConvite.Pendente && c.EmailNormalizado == normalizado)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            foreach (var pendente in pendentes)
            {
                await ConferirCabeAsync(contexto, pendente, autor, ct).ConfigureAwait(false);
                pendente.Estado = EstadoConvite.Cancelado;
            }

            convite = new Convite(email, perfilId, autorId, relogio);
            contexto.Add(convite);
            await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
            return (convite, null);
        }
        catch
        {
            Largar(contexto, pendentes, convite);
            throw;
        }
    }

    /// <summary>Cancela um convite pendente, expirado ou não.</summary>
    /// <param name="contexto">Contexto com transacção activa, sem alterações pendentes e com empresa activa.</param>
    /// <param name="autorId">Utilizador que pede.</param>
    /// <param name="conviteId">Convite a cancelar.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O convite cancelado.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido, a empresa não tem Administrador ou o convite não está pendente.</exception>
    /// <exception cref="ArgumentException">O convite não existe.</exception>
    /// <exception cref="UnauthorizedAccessException">O autor não tem acesso à empresa activa ou o perfil do convite não cabe nas suas permissões.</exception>
    [CLSCompliant(false)]
    public static Task<Convite> CancelarAsync(SiGestaoDbContext contexto, Guid autorId, Guid conviteId, CancellationToken ct) =>
        AlterarPendenteAsync(contexto, autorId, conviteId, c => c.Estado = EstadoConvite.Cancelado, ct);

    /// <summary>Renova a validade de um convite pendente, expirado ou não.</summary>
    /// <param name="contexto">Contexto com transacção activa, sem alterações pendentes e com empresa activa.</param>
    /// <param name="autorId">Utilizador que pede.</param>
    /// <param name="conviteId">Convite a reenviar.</param>
    /// <param name="relogio">Relógio que dá o instante actual.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O convite com a nova validade.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido, a empresa não tem Administrador ou o convite não está pendente.</exception>
    /// <exception cref="ArgumentException">O convite não existe.</exception>
    /// <exception cref="UnauthorizedAccessException">O autor não tem acesso à empresa activa ou o perfil do convite não cabe nas suas permissões.</exception>
    [CLSCompliant(false)]
    public static Task<Convite> ReenviarAsync(SiGestaoDbContext contexto, Guid autorId, Guid conviteId, TimeProvider relogio, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        return AlterarPendenteAsync(contexto, autorId, conviteId, c => c.ExpiraEm = relogio.GetUtcNow().UtcDateTime + Convite.Validade, ct);
    }

    /// <summary>Aceita um convite: dá o acesso ao utilizador, que tem de ser o do email do convite e ter o email confirmado.</summary>
    /// <param name="contexto">Contexto com transacção activa, sem alterações pendentes e com empresa activa.</param>
    /// <param name="conviteId">Convite a aceitar.</param>
    /// <param name="versao">Versão do convite que o chamador leu.</param>
    /// <param name="utilizadorId">Utilizador que aceita.</param>
    /// <param name="relogio">Relógio que dá o instante actual.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O acesso criado.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido, o convite não é aceitável, o email está por confirmar, quem convidou já não pode dar o perfil ou o utilizador já tem acesso.</exception>
    /// <exception cref="ArgumentException">O convite ou o utilizador não existe, ou o utilizador não é o do convite.</exception>
    /// <exception cref="DbUpdateConcurrencyException">A versão não é a do convite.</exception>
    [CLSCompliant(false)]
    public static async Task<Acesso> AceitarAsync(SiGestaoDbContext contexto, Guid conviteId, int versao, Guid utilizadorId, TimeProvider relogio, CancellationToken ct)
    {
        GestorAcessos.ValidarContexto(contexto, exigeEmpresa: true, nameof(GestorConvites));
        ArgumentNullException.ThrowIfNull(relogio);
        await GestorAcessos.BloquearAdministradorAsync(contexto, ct).ConfigureAwait(false);

        var convite = await LerConviteAsync(contexto, conviteId, ct).ConfigureAwait(false);
        try
        {
            if (convite.Versao != versao)
            {
                throw new DbUpdateConcurrencyException(MensagemConviteAlterado);
            }

            if (convite.Estado != EstadoConvite.Pendente)
            {
                throw new InvalidOperationException(MensagemNaoPendente);
            }

            if (convite.Expirado(relogio))
            {
                throw new InvalidOperationException(MensagemExpirado);
            }

            if (convite.PerfilId is not { } perfilId
                || !await contexto.Set<Perfil>().AsNoTracking().AnyAsync(p => p.Id == perfilId, ct).ConfigureAwait(false))
            {
                throw new InvalidOperationException(MensagemPerfilApagado);
            }

            // #106: quem convidou tem de ter ainda acesso à empresa e o perfil do convite tem de caber no dele.
            var perfilConvidanteId = await contexto.Set<Acesso>().AsNoTracking()
                .Where(a => a.UtilizadorId == convite.ConvidadoPorId)
                .Select(a => (Guid?)a.PerfilId)
                .SingleOrDefaultAsync(ct)
                .ConfigureAwait(false);
            if (perfilConvidanteId is null
                || await GestorAcessos.LerPermissoesAsync(contexto, perfilConvidanteId.Value, ct).ConfigureAwait(false) is not { } convidante
                || await GestorAcessos.LerPermissoesAsync(contexto, perfilId, ct).ConfigureAwait(false) is not { } doConvite
                || !GestorAcessos.Cabe(doConvite, convidante))
            {
                throw new InvalidOperationException(MensagemConvidante);
            }

            var conta = await contexto.Set<Utilizador>().AsNoTracking()
                .Where(u => u.Id == utilizadorId)
                .Select(u => new { u.EmailNormalizado, u.EmailConfirmado })
                .SingleOrDefaultAsync(ct)
                .ConfigureAwait(false)
                ?? throw new ArgumentException("O utilizador não existe.", nameof(utilizadorId));
            if (conta.EmailNormalizado != convite.EmailNormalizado)
            {
                throw new ArgumentException("O utilizador não é o do convite.", nameof(utilizadorId));
            }

            if (!conta.EmailConfirmado)
            {
                throw new InvalidOperationException(MensagemEmailPorConfirmar);
            }

            return await GestorAcessos.ConcederAsync(contexto, null, utilizadorId, convite.EmailNormalizado, perfilId, convite, ct).ConfigureAwait(false);
        }
        catch
        {
            contexto.Entry(convite).State = EntityState.Detached;
            throw;
        }
    }

    private static async Task<Convite> AlterarPendenteAsync(SiGestaoDbContext contexto, Guid autorId, Guid conviteId, Action<Convite> alterar, CancellationToken ct)
    {
        GestorAcessos.ValidarContexto(contexto, exigeEmpresa: true, nameof(GestorConvites));
        await GestorAcessos.BloquearAdministradorAsync(contexto, ct).ConfigureAwait(false);

        var autor = await GestorAcessos.LerAutorAsync(contexto, autorId, ct).ConfigureAwait(false);
        var convite = await LerConviteAsync(contexto, conviteId, ct).ConfigureAwait(false);
        try
        {
            if (convite.Estado != EstadoConvite.Pendente)
            {
                throw new InvalidOperationException(MensagemNaoPendente);
            }

            await ConferirCabeAsync(contexto, convite, autor, ct).ConfigureAwait(false);
            alterar(convite);
            await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
            return convite;
        }
        catch
        {
            contexto.Entry(convite).State = EntityState.Detached;
            throw;
        }
    }

    private static async Task<Convite> LerConviteAsync(SiGestaoDbContext contexto, Guid conviteId, CancellationToken ct)
    {
        GestorAcessos.Largar<Convite>(contexto, conviteId);
        return await contexto.Set<Convite>().AsTracking()
            .SingleOrDefaultAsync(c => c.Id == conviteId, ct)
            .ConfigureAwait(false)
            ?? throw new ArgumentException("O convite não existe na empresa activa.", nameof(conviteId));
    }

    // Um convite pendente sem perfil não existe; se aparecer, recusa-se como se não coubesse.
    private static async Task ConferirCabeAsync(SiGestaoDbContext contexto, Convite convite, (bool Administrador, HashSet<string> Codigos) autor, CancellationToken ct)
    {
        if (!(await GestorAcessos.LerPermissoesAsync(contexto, convite.PerfilId ?? Guid.Empty, ct).ConfigureAwait(false) is { } perfil && GestorAcessos.Cabe(perfil, autor)))
        {
            throw GestorAcessos.NaoCabe();
        }
    }

    private static void Largar(SiGestaoDbContext contexto, List<Convite> pendentes, Convite? convite)
    {
        foreach (var entidade in pendentes)
        {
            contexto.Entry(entidade).State = EntityState.Detached;
        }

        if (convite is not null)
        {
            contexto.Entry(convite).State = EntityState.Detached;
        }
    }
}

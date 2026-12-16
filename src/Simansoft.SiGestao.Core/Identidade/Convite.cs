using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Convite para um email entrar numa empresa com um perfil.</summary>
public sealed class Convite : EntidadeDeEmpresa
{
    internal static readonly TimeSpan Validade = TimeSpan.FromDays(7);

    internal Convite(string email, Guid perfilId, Guid convidadoPorId, TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        EmailNormalizado = Utilizador.NormalizarEmail(email);
        if (perfilId == Guid.Empty)
        {
            throw new ArgumentException("O perfil do convite é obrigatório.", nameof(perfilId));
        }

        if (convidadoPorId == Guid.Empty)
        {
            throw new ArgumentException("Quem convida é obrigatório.", nameof(convidadoPorId));
        }

        Email = email;
        PerfilId = perfilId;
        ConvidadoPorId = convidadoPorId;
        Estado = EstadoConvite.Pendente;
        ExpiraEm = relogio.GetUtcNow().UtcDateTime + Validade;
    }

    // Usado pelo EF Core para materializar sem validar.
    private Convite()
    {
        Email = string.Empty;
        EmailNormalizado = string.Empty;
    }

    /// <summary>Email convidado, como foi indicado.</summary>
    public string Email { get; private set; }

    /// <summary>Email em maiúsculas invariantes, usado nas pesquisas.</summary>
    public string EmailNormalizado { get; private set; }

    /// <summary>Perfil do convite; nulo se o perfil foi apagado depois de o convite deixar de estar pendente.</summary>
    public Guid? PerfilId { get; private set; }

    /// <summary>Utilizador que convidou.</summary>
    public Guid ConvidadoPorId { get; private set; }

    /// <summary>Instante, em UTC, a partir do qual o convite deixa de valer.</summary>
    public DateTime ExpiraEm { get; internal set; }

    /// <summary>Estado do convite.</summary>
    public EstadoConvite Estado { get; internal set; }

    /// <summary>Indica se o convite está pendente e já passou da validade.</summary>
    /// <param name="relogio">Relógio que dá o instante actual.</param>
    public bool Expirado(TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        return Estado == EstadoConvite.Pendente && relogio.GetUtcNow().UtcDateTime >= ExpiraEm;
    }
}

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Acesso de um utilizador a uma empresa, com um perfil.</summary>
public sealed class Acesso : EntidadeDeEmpresa
{
    internal Acesso(Guid utilizadorId, Guid perfilId)
    {
        UtilizadorId = utilizadorId;
        PerfilId = perfilId;
    }

    // Usado pelo EF Core para materializar sem validar.
    private Acesso()
    {
    }

    /// <summary>Identificador do utilizador.</summary>
    public Guid UtilizadorId { get; private set; }

    /// <summary>Identificador do perfil do utilizador na empresa.</summary>
    public Guid PerfilId { get; internal set; }
}

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Permissão concedida por um perfil.</summary>
public sealed class PerfilPermissao : EntidadeDeEmpresa
{
    internal PerfilPermissao(Guid perfilId, string permissao)
    {
        PerfilId = perfilId;
        Permissao = permissao;
    }

    // Usado pelo EF Core para materializar sem validar.
    private PerfilPermissao()
    {
        Permissao = string.Empty;
    }

    /// <summary>Identificador do perfil.</summary>
    public Guid PerfilId { get; private set; }

    /// <summary>Código da permissão, do catálogo.</summary>
    public string Permissao { get; private set; }
}

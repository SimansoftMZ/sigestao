using System.ComponentModel.DataAnnotations;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Base das entidades que pertencem a uma empresa.</summary>
public abstract class EntidadeDeEmpresa : Entidade
{
    /// <summary>Identificador da empresa a que a entidade pertence.</summary>
    [ConcurrencyCheck]
    public Guid EmpresaId { get; private set; }
}

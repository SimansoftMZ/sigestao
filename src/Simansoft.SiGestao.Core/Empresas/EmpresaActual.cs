namespace Simansoft.SiGestao.Core.Empresas;

/// <summary>Empresa do pedido em curso; define-se no máximo uma vez.</summary>
public sealed class EmpresaActual
{
    /// <summary>Identificador da empresa, ou nulo se ainda não foi definida.</summary>
    public Guid? Id { get; private set; }

    /// <summary>Define a empresa actual. Só pode ser chamado uma vez.</summary>
    public void Definir(Guid empresaId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(empresaId, Guid.Empty);
        if (Id is not null)
        {
            throw new InvalidOperationException("A empresa actual já foi definida.");
        }

        Id = empresaId;
    }
}

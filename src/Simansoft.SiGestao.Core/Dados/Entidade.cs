using System.ComponentModel.DataAnnotations;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Base de todas as entidades persistidas.</summary>
public abstract class Entidade
{
    /// <summary>Identificador único (GUID versão 7).</summary>
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    /// <summary>Versão da linha, usada como token de concorrência.</summary>
    [ConcurrencyCheck]
    public int Versao { get; private set; }
}

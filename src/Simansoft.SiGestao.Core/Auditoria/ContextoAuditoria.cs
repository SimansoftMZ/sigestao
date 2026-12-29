namespace Simansoft.SiGestao.Core.Auditoria;

/// <summary>Quem faz a operação em curso e de onde, para os registos de auditoria. Um por âmbito.</summary>
/// <param name="relogio">Relógio dos registos.</param>
public sealed class ContextoAuditoria(TimeProvider relogio)
{
    private bool _gravou;

    /// <summary>Utilizador que faz a operação, ou nulo se não houver.</summary>
    public Guid? AutorId { get; set; }

    /// <summary>Endereço IP do pedido, ou nulo se não houver.</summary>
    public string? Ip { get; set; }

    /// <summary>Origem da operação; por omissão, <see cref="OrigemAuditoria.Sistema"/>.</summary>
    public OrigemAuditoria Origem { get; set; } = OrigemAuditoria.Sistema;

    /// <summary>Identificador que junta os registos da mesma operação.</summary>
    public Guid Correlacao { get; private set; } = Guid.CreateVersion7();

    internal TimeProvider Relogio { get; } = relogio;

    /// <summary>Copia o autor, o IP, a origem e a correlação de outro contexto.</summary>
    /// <param name="origem">Contexto a copiar.</param>
    /// <exception cref="InvalidOperationException">Este contexto já gravou.</exception>
    public void CopiarDe(ContextoAuditoria origem)
    {
        ArgumentNullException.ThrowIfNull(origem);
        if (_gravou)
        {
            throw new InvalidOperationException("Um contexto de auditoria que já gravou não se altera.");
        }

        AutorId = origem.AutorId;
        Ip = origem.Ip;
        Origem = origem.Origem;
        Correlacao = origem.Correlacao;
    }

    internal void MarcarGravacao() => _gravou = true;
}

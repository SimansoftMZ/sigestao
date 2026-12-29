using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Auditoria;

/// <summary>Registo de auditoria: só se acrescenta, nunca se altera nem se apaga (ADR 0024).</summary>
public sealed class RegistoAuditoria : Entidade
{
    internal RegistoAuditoria(
        ContextoAuditoria contexto,
        DateTime momento,
        string accao,
        string dados,
        Guid? empresaId = null,
        Guid? afectadoId = null,
        string? entidade = null,
        Guid? entidadeId = null)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentException.ThrowIfNullOrEmpty(accao);
        ArgumentException.ThrowIfNullOrEmpty(dados);
        if (accao.Length > 100)
        {
            throw new ArgumentException("A acção tem no máximo 100 caracteres.", nameof(accao));
        }

        if (entidade is { Length: 0 or > 100 })
        {
            throw new ArgumentException("A entidade, se existir, tem entre 1 e 100 caracteres.", nameof(entidade));
        }

        Momento = momento;
        EmpresaId = empresaId;
        AutorId = contexto.AutorId;
        AfectadoId = afectadoId;
        Origem = contexto.Origem.ToString();
        Ip = contexto.Ip;
        Correlacao = contexto.Correlacao;
        Accao = accao;
        Entidade = entidade;
        EntidadeId = entidadeId;
        Dados = dados;
    }

    // Usado pelo EF Core para materializar sem validar.
    private RegistoAuditoria()
    {
        Origem = string.Empty;
        Accao = string.Empty;
        Dados = string.Empty;
    }

    /// <summary>Instante UTC do registo.</summary>
    public DateTime Momento { get; private set; }

    /// <summary>Empresa do registo, ou nulo se não for de nenhuma.</summary>
    public Guid? EmpresaId { get; private set; }

    /// <summary>Utilizador que fez a operação, se houve.</summary>
    public Guid? AutorId { get; private set; }

    /// <summary>Utilizador afectado pela operação, se houver.</summary>
    public Guid? AfectadoId { get; private set; }

    /// <summary>Origem da operação (nome de um <see cref="OrigemAuditoria"/>).</summary>
    public string Origem { get; private set; }

    /// <summary>Endereço IP do pedido, se houve.</summary>
    public string? Ip { get; private set; }

    /// <summary>Identificador que junta os registos da mesma operação.</summary>
    public Guid Correlacao { get; private set; }

    /// <summary>Acção registada (1 a 100 caracteres).</summary>
    public string Accao { get; private set; }

    /// <summary>Tipo da entidade afectada, se houver.</summary>
    public string? Entidade { get; private set; }

    /// <summary>Identificador da entidade afectada, se houver.</summary>
    public Guid? EntidadeId { get; private set; }

    /// <summary>Dados do registo.</summary>
    public string Dados { get; private set; }
}

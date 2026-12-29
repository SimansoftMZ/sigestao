namespace Simansoft.SiGestao.Core.Auditoria;

/// <summary>Origem de uma operação auditada.</summary>
public enum OrigemAuditoria
{
    /// <summary>Trabalho do próprio sistema.</summary>
    Sistema = 1,

    /// <summary>Pedido à API.</summary>
    Api = 2,

    /// <summary>Comando do executável.</summary>
    Comando = 3,
}

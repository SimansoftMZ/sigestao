using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Tests.Dados;

/// <summary>Entidade de prova fora da auditoria, para as escritas em lote.</summary>
public class RegistoFora : EntidadeDeEmpresa
{
    public string Descricao { get; set; } = "teste";

    public Guid? RegistoId { get; set; }
}

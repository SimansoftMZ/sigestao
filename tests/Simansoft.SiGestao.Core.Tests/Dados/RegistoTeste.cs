using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class RegistoTeste : EntidadeDeEmpresa
{
    public string Descricao { get; set; } = "teste";

    public DateTime Momento { get; set; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public DateTime? MomentoOpcional { get; set; }
}

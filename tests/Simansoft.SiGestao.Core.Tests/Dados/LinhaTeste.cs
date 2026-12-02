using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class LinhaTeste : EntidadeDeEmpresa
{
    public Guid RegistoId { get; set; }

    public RegistoTeste? Registo { get; set; }

    public Guid? RegistoOpcionalId { get; set; }
}

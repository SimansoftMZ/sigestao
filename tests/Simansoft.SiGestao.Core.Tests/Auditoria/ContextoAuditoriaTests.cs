using Simansoft.SiGestao.Core.Auditoria;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

public class ContextoAuditoriaTests
{
    [Fact]
    public void Construtor_Novo_OrigemSistemaECorrelacaoV7()
    {
        var primeiro = new ContextoAuditoria(TimeProvider.System);
        var segundo = new ContextoAuditoria(TimeProvider.System);

        Assert.Equal(OrigemAuditoria.Sistema, primeiro.Origem);
        Assert.Null(primeiro.AutorId);
        Assert.Null(primeiro.Ip);
        Assert.Equal(7, primeiro.Correlacao.Version);
        Assert.NotEqual(primeiro.Correlacao, segundo.Correlacao);
    }

    [Fact]
    public void CopiarDe_ContextoNovo_CopiaOsQuatroValores()
    {
        var origem = new ContextoAuditoria(TimeProvider.System)
        {
            AutorId = Guid.CreateVersion7(),
            Ip = "192.0.2.1",
            Origem = OrigemAuditoria.Api,
        };
        var destino = new ContextoAuditoria(TimeProvider.System);

        destino.CopiarDe(origem);

        Assert.Equal(origem.AutorId, destino.AutorId);
        Assert.Equal("192.0.2.1", destino.Ip);
        Assert.Equal(OrigemAuditoria.Api, destino.Origem);
        Assert.Equal(origem.Correlacao, destino.Correlacao);
    }
}

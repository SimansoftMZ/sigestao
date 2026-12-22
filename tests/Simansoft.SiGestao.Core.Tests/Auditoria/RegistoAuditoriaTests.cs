using Simansoft.SiGestao.Core.Auditoria;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

public class RegistoAuditoriaTests
{
    private static readonly DateTime Momento = new(2026, 3, 1, 10, 20, 30, DateTimeKind.Utc);

    public static TheoryData<bool, string, string, string?, string> ArgumentosInvalidos => new()
    {
        { true, "Teste.Prova", "{}", null, "contexto" },
        { false, "", "{}", null, "accao" },
        { false, new string('a', 101), "{}", null, "accao" },
        { false, "Teste.Prova", "", null, "dados" },
        { false, "Teste.Prova", "{}", "", "entidade" },
        { false, "Teste.Prova", "{}", new string('e', 101), "entidade" },
    };

    [Fact]
    public void Construtor_Valido_PreencheCamposDoContexto()
    {
        var contexto = new ContextoAuditoria(TimeProvider.System)
        {
            AutorId = Guid.CreateVersion7(),
            Ip = "192.0.2.1",
            Origem = OrigemAuditoria.Comando,
        };
        var empresa = Guid.CreateVersion7();
        var afectado = Guid.CreateVersion7();
        var entidadeId = Guid.CreateVersion7();
        var accao = new string('a', 100);
        var entidade = new string('e', 100);

        var registo = new RegistoAuditoria(contexto, Momento, accao, "{}", empresa, afectado, entidade, entidadeId);

        Assert.Equal(Momento, registo.Momento);
        Assert.Equal(empresa, registo.EmpresaId);
        Assert.Equal(contexto.AutorId, registo.AutorId);
        Assert.Equal(afectado, registo.AfectadoId);
        Assert.Equal("Comando", registo.Origem);
        Assert.Equal("192.0.2.1", registo.Ip);
        Assert.Equal(contexto.Correlacao, registo.Correlacao);
        Assert.Equal(accao, registo.Accao);
        Assert.Equal(entidade, registo.Entidade);
        Assert.Equal(entidadeId, registo.EntidadeId);
        Assert.Equal("{}", registo.Dados);
    }

    [Theory]
    [MemberData(nameof(ArgumentosInvalidos))]
    public void Construtor_ArgumentoInvalido_LancaArgumentException(
        bool semContexto, string accao, string dados, string? entidade, string parametro)
    {
        var contexto = semContexto ? null : new ContextoAuditoria(TimeProvider.System);

        var excepcao = Assert.ThrowsAny<ArgumentException>(
            () => new RegistoAuditoria(contexto!, Momento, accao, dados, entidade: entidade));

        Assert.Equal(parametro, excepcao.ParamName);
        Assert.Equal(semContexto, excepcao is ArgumentNullException);
    }
}

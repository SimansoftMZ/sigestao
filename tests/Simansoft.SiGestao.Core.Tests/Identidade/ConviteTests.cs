using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class ConviteTests
{
    private const string MensagemEmail = "O email é obrigatório, com até 256 caracteres e sem espaços no início nem no fim.";

    private static readonly DateTimeOffset Agora = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    private static RelogioFixo Relogio() => new(Agora);

    private static Convite Novo() => new("ana@exemplo.test", Guid.NewGuid(), Guid.NewGuid(), Relogio());

    [Fact]
    public void Construtor_DadosValidos_PendenteQueExpiraEmSeteDias()
    {
        var perfil = Guid.NewGuid();
        var autor = Guid.NewGuid();
        var longo = new string('a', 256 - "@exemplo.test".Length) + "@exemplo.test";

        var convite = new Convite("Ana.Silva@Exemplo.Test", perfil, autor, Relogio());
        var comEmailLongo = new Convite(longo, perfil, autor, Relogio());

        Assert.Equal("Ana.Silva@Exemplo.Test", convite.Email);
        Assert.Equal("ANA.SILVA@EXEMPLO.TEST", convite.EmailNormalizado);
        Assert.Equal(perfil, convite.PerfilId);
        Assert.Equal(autor, convite.ConvidadoPorId);
        Assert.Equal(EstadoConvite.Pendente, convite.Estado);
        Assert.Equal(Agora.UtcDateTime.AddDays(7), convite.ExpiraEm);
        Assert.Equal(DateTimeKind.Utc, convite.ExpiraEm.Kind);
        Assert.Equal(longo, comEmailLongo.Email);
    }

    [Theory]
    [MemberData(nameof(UtilizadorTests.EmailsInvalidos), MemberType = typeof(UtilizadorTests))]
    public void Construtor_EmailInvalido_LancaArgumentException(string email)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Convite(email, Guid.NewGuid(), Guid.NewGuid(), Relogio()));

        Assert.Equal("email", ex.ParamName);
        Assert.StartsWith(MensagemEmail, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Construtor_IdVazio_LancaArgumentException()
    {
        var semPerfil = Assert.Throws<ArgumentException>(() => new Convite("ana@exemplo.test", Guid.Empty, Guid.NewGuid(), Relogio()));
        var semAutor = Assert.Throws<ArgumentException>(() => new Convite("ana@exemplo.test", Guid.NewGuid(), Guid.Empty, Relogio()));

        Assert.Equal("perfilId", semPerfil.ParamName);
        Assert.StartsWith("O perfil do convite é obrigatório.", semPerfil.Message, StringComparison.Ordinal);
        Assert.Equal("convidadoPorId", semAutor.ParamName);
        Assert.StartsWith("Quem convida é obrigatório.", semAutor.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Relogio_Nulo_LancaArgumentNullException()
    {
        var noConstrutor = Assert.Throws<ArgumentNullException>(() => new Convite("ana@exemplo.test", Guid.NewGuid(), Guid.NewGuid(), null!));
        var emExpirado = Assert.Throws<ArgumentNullException>(() => Novo().Expirado(null!));

        Assert.Equal("relogio", noConstrutor.ParamName);
        Assert.Equal("relogio", emExpirado.ParamName);
    }

    [Theory]
    [InlineData(EstadoConvite.Pendente, -1, false)]
    [InlineData(EstadoConvite.Pendente, 0, true)]
    [InlineData(EstadoConvite.Pendente, 1, true)]
    [InlineData(EstadoConvite.Aceite, 1, false)]
    [InlineData(EstadoConvite.Cancelado, 1, false)]
    public void Expirado_EstadoEInstante_DevolveSoPendenteVencido(EstadoConvite estado, int segundosDepois, bool esperado)
    {
        var convite = Novo();
        convite.Estado = estado;
        var instante = new DateTimeOffset(convite.ExpiraEm, TimeSpan.Zero).AddSeconds(segundosDepois);

        Assert.Equal(esperado, convite.Expirado(new RelogioFixo(instante)));
    }
}

using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class ChaveAcessoTests
{
    private static readonly DateTime Momento = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    public sealed class Args
    {
        public Guid UtilizadorId { get; set; } = Guid.CreateVersion7();
        public byte[]? CredencialId { get; set; } = [1, 2, 3];
        public byte[]? ChavePublica { get; set; } = [4, 5];
        public long Contador { get; set; } = 7;
        public string? Transportes { get; set; } = "usb,nfc";
        public byte[] Aaguid { get; set; } = new byte[16];
        public byte[]? ObjectoAtestacao { get; set; } = [6];
        public byte[]? ClientDataJson { get; set; } = [7];
        public string Nome { get; set; } = "Telemóvel";
    }

    public static TheoryData<string, Action<Args>> Invalidos => new()
    {
        { "utilizadorId", a => a.UtilizadorId = Guid.Empty },
        { "credencialId", a => a.CredencialId = null },
        { "credencialId", a => a.CredencialId = [] },
        { "credencialId", a => a.CredencialId = new byte[1025] },
        { "chavePublica", a => a.ChavePublica = null },
        { "chavePublica", a => a.ChavePublica = [] },
        { "objectoAtestacao", a => a.ObjectoAtestacao = null },
        { "objectoAtestacao", a => a.ObjectoAtestacao = [] },
        { "clientDataJson", a => a.ClientDataJson = null },
        { "clientDataJson", a => a.ClientDataJson = [] },
        { "contador", a => a.Contador = -1 },
        { "contador", a => a.Contador = (long)uint.MaxValue + 1 },
        { "transportes", a => a.Transportes = new string('a', 201) },
        { "transportes", a => a.Transportes = "" },
        { "transportes", a => a.Transportes = "usb\0" },
        { "aaguid", a => a.Aaguid = new byte[15] },
        { "aaguid", a => a.Aaguid = new byte[17] },
        { "nome", a => a.Nome = "" },
        { "nome", a => a.Nome = "   " },
        { "nome", a => a.Nome = " a" },
        { "nome", a => a.Nome = "a " },
        { "nome", a => a.Nome = "a\0b" },
        { "nome", a => a.Nome = new string('a', 101) },
    };

    public static TheoryData<string> NomesInvalidos => ["", "   ", " a", "a ", "a\0b", new string('a', 101)];

    private static ChaveAcesso Criar(Action<Args>? alterar = null)
    {
        var a = new Args();
        alterar?.Invoke(a);
        return new ChaveAcesso(a.UtilizadorId, a.CredencialId!, a.ChavePublica!, a.Contador, a.Transportes, a.Aaguid,
            elegivelCopia: true, comCopia: false, utilizadorVerificado: true, a.ObjectoAtestacao!, a.ClientDataJson!, a.Nome, Momento);
    }

    [Fact]
    public void Construtor_Valido_PreencheCampos()
    {
        var utilizador = Guid.CreateVersion7();

        var c = Criar(a => a.UtilizadorId = utilizador);

        Assert.NotEqual(Guid.Empty, c.Id);
        Assert.Equal(utilizador, c.UtilizadorId);
        Assert.Equal([1, 2, 3], c.CredencialId);
        Assert.Equal([4, 5], c.ChavePublica);
        Assert.Equal(7, c.Contador);
        Assert.Equal("usb,nfc", c.Transportes);
        Assert.Equal(new byte[16], c.Aaguid);
        Assert.True(c.ElegivelCopia);
        Assert.False(c.ComCopia);
        Assert.True(c.UtilizadorVerificado);
        Assert.Equal([6], c.ObjectoAtestacao);
        Assert.Equal([7], c.ClientDataJson);
        Assert.Equal("Telemóvel", c.Nome);
        Assert.Equal(Momento, c.CriadaEm);
        Assert.Null(c.UltimaUtilizacaoEm);
    }

    [Theory]
    [MemberData(nameof(Invalidos))]
    public void Construtor_ArgumentoInvalido_LancaArgumentException(string parametro, Action<Args> alterar)
    {
        var ex = Assert.ThrowsAny<ArgumentException>(() => Criar(alterar));

        Assert.Equal(parametro, ex.ParamName);
    }

    [Fact]
    public void Construtor_ArraysAlteradosDepois_EntidadeNaoMuda()
    {
        var a = new Args();
        var c = Criar(x =>
        {
            x.CredencialId = a.CredencialId;
            x.ChavePublica = a.ChavePublica;
            x.Aaguid = a.Aaguid;
            x.ObjectoAtestacao = a.ObjectoAtestacao;
            x.ClientDataJson = a.ClientDataJson;
        });

        a.CredencialId![0] = 99;
        a.ChavePublica![0] = 99;
        a.Aaguid[0] = 99;
        a.ObjectoAtestacao![0] = 99;
        a.ClientDataJson![0] = 99;

        Assert.Equal([1, 2, 3], c.CredencialId);
        Assert.Equal([4, 5], c.ChavePublica);
        Assert.Equal(new byte[16], c.Aaguid);
        Assert.Equal([6], c.ObjectoAtestacao);
        Assert.Equal([7], c.ClientDataJson);
    }

    [Fact]
    public void Construtor_ContadorUintMax_Aceita()
    {
        var c = Criar(a => a.Contador = uint.MaxValue);

        Assert.Equal(uint.MaxValue, c.Contador);
    }

    [Theory]
    [MemberData(nameof(NomesInvalidos))]
    public void Nome_Invalido_LancaArgumentException(string nome)
    {
        var c = Criar();

        Assert.ThrowsAny<ArgumentException>(() => c.Nome = nome);

        Assert.Equal("Telemóvel", c.Nome);
    }
}

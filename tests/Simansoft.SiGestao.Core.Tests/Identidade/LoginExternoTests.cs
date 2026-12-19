using System.Text;

using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class LoginExternoTests
{
    private static readonly DateTime Momento = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    public static TheoryData<string, Guid, string, string, string?> Invalidos => new()
    {
        { "utilizadorId", Guid.Empty, "Google", "abc", null },
        { "fornecedor", Guid.CreateVersion7(), "Twitter", "abc", null },
        { "fornecedor", Guid.CreateVersion7(), "google", "abc", null },
        { "chaveFornecedor", Guid.CreateVersion7(), "Google", "", null },
        { "chaveFornecedor", Guid.CreateVersion7(), "Google", "a\0b", null },
        { "chaveFornecedor", Guid.CreateVersion7(), "Google", "a\uD800b", null },
        { "chaveFornecedor", Guid.CreateVersion7(), "Google", new string('a', 1025), null },
        { "email", Guid.CreateVersion7(), "Google", "abc", new string('a', 257) },
        { "email", Guid.CreateVersion7(), "Google", "abc", "" },
    };

    private static LoginExterno Novo(string chave = "abc") => new(Guid.CreateVersion7(), "Google", chave, "ana@exemplo.test", Momento);

    [Fact]
    public void Construtor_Valido_GuardaChaveEmUtf8()
    {
        var utilizador = Guid.CreateVersion7();

        var l = new LoginExterno(utilizador, "Microsoft", "chavé", "Ana@Exemplo.test", Momento);

        Assert.NotEqual(Guid.Empty, l.Id);
        Assert.Equal(utilizador, l.UtilizadorId);
        Assert.Equal("Microsoft", l.Fornecedor);
        Assert.Equal(Encoding.UTF8.GetBytes("chavé"), l.ChaveFornecedor);
        Assert.Equal("Ana@Exemplo.test", l.Email);
        Assert.Equal(Momento, l.CriadoEm);
        Assert.Null(l.UltimaUtilizacaoEm);
        Assert.Null(l.RemovidoEm);
    }

    [Theory]
    [MemberData(nameof(Invalidos))]
    public void Construtor_ArgumentoInvalido_LancaArgumentException(string parametro, Guid utilizador, string fornecedor, string chave, string? email)
    {
        var ex = Assert.ThrowsAny<ArgumentException>(() => new LoginExterno(utilizador, fornecedor, chave, email, Momento));

        Assert.Equal(parametro, ex.ParamName);
    }

    [Fact]
    public void Construtor_Chave1024Bytes_Aceita()
    {
        var l = Novo(new string('a', 1024));

        Assert.Equal(1024, l.ChaveFornecedor.Length);
    }

    [Fact]
    public void Remover_Activo_PreencheRemovidoEm()
    {
        var l = Novo();
        var momento = Momento.AddHours(1);

        l.Remover(momento);

        Assert.Equal(momento, l.RemovidoEm);
    }

    [Fact]
    public void Remover_JaRemovido_LancaInvalidOperationException()
    {
        var l = Novo();
        l.Remover(Momento);

        Assert.Throws<InvalidOperationException>(() => l.Remover(Momento.AddHours(1)));
    }

    [Fact]
    public void Reactivar_Removido_MudaUtilizadorELimpaRemocao()
    {
        var l = Novo();
        l.Remover(Momento.AddHours(1));
        var outro = Guid.CreateVersion7();
        var momento = Momento.AddDays(1);

        l.Reactivar(outro, momento);

        Assert.Equal(outro, l.UtilizadorId);
        Assert.Null(l.RemovidoEm);
        Assert.Equal(momento, l.CriadoEm);
        Assert.Null(l.UltimaUtilizacaoEm);
        Assert.Equal("ana@exemplo.test", l.Email);
    }

    [Fact]
    public void Reactivar_UtilizadorVazio_LancaArgumentException()
    {
        var l = Novo();
        l.Remover(Momento.AddHours(1));

        var ex = Assert.ThrowsAny<ArgumentException>(() => l.Reactivar(Guid.Empty, Momento.AddDays(1)));

        Assert.Equal("utilizadorId", ex.ParamName);
        Assert.NotNull(l.RemovidoEm);
    }

    [Theory]
    [InlineData("google")]
    [InlineData("Github")]
    [InlineData("")]
    public void ProcurarPorChave_FornecedorForaDaLista_LancaArgumentException(string fornecedor)
    {
        var ex = Assert.ThrowsAny<ArgumentException>(() => LoginExterno.ProcurarPorChave(new List<LoginExterno>().AsQueryable(), fornecedor, "abc"));

        Assert.Equal("fornecedor", ex.ParamName);
    }

    [Fact]
    public void Reactivar_Activo_LancaInvalidOperationException()
    {
        var l = Novo();

        Assert.Throws<InvalidOperationException>(() => l.Reactivar(Guid.CreateVersion7(), Momento));
    }
}

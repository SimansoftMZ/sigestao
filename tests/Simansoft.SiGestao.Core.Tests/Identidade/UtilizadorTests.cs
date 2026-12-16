using System.Globalization;

using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class UtilizadorTests
{
    public enum Campo
    {
        Activo,
        AdministradorInstalacao,
        EmailConfirmado,
    }

    private const string MensagemNome = "O nome deve ter entre 1 e 200 caracteres.";
    private const string MensagemEmail = "O email é obrigatório, com até 256 caracteres e sem espaços no início nem no fim.";

    public static TheoryData<string> NomesInvalidos =>
        ["", "   ", null!, new string('a', 201)];

    public static TheoryData<string> EmailsInvalidos =>
        ["", "   ", null!, EmailComTamanho(257), " ana@exemplo.test", "ana@exemplo.test ", new string('̈́', 256), "a\uD800@exemplo.test"];

    private static string EmailComTamanho(int tamanho) => new string('a', tamanho - "@exemplo.test".Length) + "@exemplo.test";

    private static Utilizador Novo() => new("Ana", "ana@exemplo.test");

    private static bool Ler(Utilizador u, Campo campo) => campo switch
    {
        Campo.Activo => u.Activo,
        Campo.AdministradorInstalacao => u.AdministradorInstalacao,
        _ => u.EmailConfirmado,
    };

    private static void Definir(Utilizador u, Campo campo, bool valor)
    {
        switch (campo)
        {
            case Campo.Activo:
                u.Activo = valor;
                break;
            case Campo.AdministradorInstalacao:
                u.AdministradorInstalacao = valor;
                break;
            default:
                u.EmailConfirmado = valor;
                break;
        }
    }

    [Fact]
    public void Utilizador_CaracterNulo_LancaArgumentException()
    {
        var utilizador = Novo();

        var email = Assert.Throws<ArgumentException>(() => new Utilizador("Ana", "a\0@exemplo.test"));
        var nome = Assert.Throws<ArgumentException>(() => new Utilizador("Ana\0", "ana@exemplo.test"));
        var setter = Assert.Throws<ArgumentException>(() => utilizador.Nome = "Ana\0");

        Assert.StartsWith(MensagemEmail, email.Message, StringComparison.Ordinal);
        Assert.StartsWith(MensagemNome, nome.Message, StringComparison.Ordinal);
        Assert.StartsWith(MensagemNome, setter.Message, StringComparison.Ordinal);
        Assert.Equal("Ana", utilizador.Nome);
    }

    [Fact]
    public void Construtor_DadosValidos_ActivoSemPalavraPasseComCarimbo()
    {
        var utilizador = Novo();
        var outro = new Utilizador(new string('n', 200), EmailComTamanho(256));

        Assert.Equal("Ana", utilizador.Nome);
        Assert.Equal("ana@exemplo.test", utilizador.Email);
        Assert.True(utilizador.Activo);
        Assert.Null(utilizador.HashPalavraPasse);
        Assert.Equal(0, utilizador.TentativasFalhadas);
        Assert.Null(utilizador.BloqueadoAte);
        Assert.False(utilizador.MudarPalavraPasse);
        Assert.False(utilizador.AdministradorInstalacao);
        Assert.False(utilizador.EmailConfirmado);
        Assert.Equal(32, utilizador.CarimboSeguranca.Length);
        Assert.Equal(new string('n', 200), outro.Nome);
        Assert.Equal(EmailComTamanho(256), outro.Email);
        Assert.NotEqual(utilizador.CarimboSeguranca, outro.CarimboSeguranca);
    }

    [Fact]
    public void Construtor_AdministradorInstalacao_GuardaMarca()
    {
        var utilizador = new Utilizador("Ana", "ana@exemplo.test", administradorInstalacao: true);

        Assert.True(utilizador.AdministradorInstalacao);
        Assert.True(utilizador.Activo);
    }

    [Theory]
    [MemberData(nameof(NomesInvalidos))]
    public void Construtor_NomeInvalido_LancaArgumentException(string nome)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Utilizador(nome, "ana@exemplo.test"));

        Assert.Equal("nome", ex.ParamName);
        Assert.StartsWith(MensagemNome, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(EmailsInvalidos))]
    public void Construtor_EmailInvalido_LancaArgumentException(string email)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Utilizador("Ana", email));

        Assert.Equal("email", ex.ParamName);
        Assert.StartsWith(MensagemEmail, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ana.Silva@Exemplo.Test", "ANA.SILVA@EXEMPLO.TEST")]
    [InlineData("josé@exemplo.test", "JOSÉ@EXEMPLO.TEST")]
    public void Construtor_Email_NormalizaEmMaiusculasInvariantes(string email, string esperado)
    {
        var utilizador = new Utilizador("Ana", email);

        Assert.Equal(esperado, utilizador.EmailNormalizado);
    }

    [Fact]
    public void Construtor_EmailNaCulturaTurca_MesmaNormalizacao()
    {
        var anterior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            var utilizador = new Utilizador("Ana", "info@exemplo.test");

            Assert.Equal("INFO@EXEMPLO.TEST", utilizador.EmailNormalizado);
        }
        finally
        {
            CultureInfo.CurrentCulture = anterior;
        }
    }

    [Fact]
    public void Nome_Alterado_GuardaSemMudarCarimbo()
    {
        var utilizador = Novo();
        var carimbo = utilizador.CarimboSeguranca;

        utilizador.Nome = "Ana Maria";

        Assert.Equal("Ana Maria", utilizador.Nome);
        Assert.Equal(carimbo, utilizador.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(NomesInvalidos))]
    public void Nome_Invalido_LancaArgumentException(string nome)
    {
        var utilizador = Novo();

        var ex = Assert.Throws<ArgumentException>(() => utilizador.Nome = nome);

        Assert.Equal("nome", ex.ParamName);
        Assert.StartsWith(MensagemNome, ex.Message, StringComparison.Ordinal);
        Assert.Equal("Ana", utilizador.Nome);
    }

    [Theory]
    [InlineData(Campo.Activo)]
    [InlineData(Campo.AdministradorInstalacao)]
    [InlineData(Campo.EmailConfirmado)]
    public void Alterar_EstadoOuMarcaDiferente_MudaCarimbo(Campo campo)
    {
        var utilizador = Novo();
        var carimbo = utilizador.CarimboSeguranca;
        var oposto = !Ler(utilizador, campo);

        Definir(utilizador, campo, oposto);

        Assert.Equal(oposto, Ler(utilizador, campo));
        Assert.NotEqual(carimbo, utilizador.CarimboSeguranca);
        Assert.Equal(32, utilizador.CarimboSeguranca.Length);
    }

    [Theory]
    [InlineData(Campo.Activo)]
    [InlineData(Campo.AdministradorInstalacao)]
    [InlineData(Campo.EmailConfirmado)]
    public void Alterar_EstadoOuMarcaIgual_MantemCarimbo(Campo campo)
    {
        var utilizador = Novo();
        var carimbo = utilizador.CarimboSeguranca;

        Definir(utilizador, campo, Ler(utilizador, campo));

        Assert.Equal(carimbo, utilizador.CarimboSeguranca);
    }
}

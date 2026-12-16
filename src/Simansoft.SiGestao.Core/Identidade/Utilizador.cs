using System.Security.Cryptography;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Utilizador da instalação: global, sem empresa. O acesso a cada empresa dá-o o <see cref="Acesso"/>.</summary>
public sealed class Utilizador : Entidade
{
    private string _nome;
    private bool _activo;
    private bool _emailConfirmado;
    private bool _administradorInstalacao;

    /// <summary>Cria um utilizador activo, sem palavra-passe.</summary>
    /// <param name="nome">Nome do utilizador (1 a 200 caracteres).</param>
    /// <param name="email">Email, com até 256 caracteres e sem espaços no início nem no fim.</param>
    /// <param name="administradorInstalacao">Indica se administra a instalação.</param>
    /// <exception cref="ArgumentException">O nome ou o email é inválido.</exception>
    public Utilizador(string nome, string email, bool administradorInstalacao = false)
    {
        ValidarNome(nome);
        var normalizado = NormalizarEmail(email);

        _nome = nome;
        Email = email;
        EmailNormalizado = normalizado;
        _activo = true;
        _administradorInstalacao = administradorInstalacao;
        CarimboSeguranca = NovoCarimbo();
    }

    // Usado pelo EF Core para materializar sem validar.
    private Utilizador()
    {
        _nome = string.Empty;
        Email = string.Empty;
        EmailNormalizado = string.Empty;
        CarimboSeguranca = string.Empty;
    }

    /// <summary>Nome do utilizador (1 a 200 caracteres).</summary>
    public string Nome
    {
        get => _nome;
        set
        {
            ValidarNome(value);
            _nome = value;
        }
    }

    /// <summary>Email, como foi indicado.</summary>
    public string Email { get; private set; }

    /// <summary>Email em maiúsculas invariantes, usado nas pesquisas e na unicidade.</summary>
    public string EmailNormalizado { get; private set; }

    /// <summary>Indica se o utilizador pode entrar; mudar o valor renova o <see cref="CarimboSeguranca"/>.</summary>
    public bool Activo
    {
        get => _activo;
        internal set
        {
            if (_activo != value)
            {
                _activo = value;
                CarimboSeguranca = NovoCarimbo();
            }
        }
    }

    /// <summary>Indica se o email foi confirmado; mudar o valor renova o <see cref="CarimboSeguranca"/>.</summary>
    public bool EmailConfirmado
    {
        get => _emailConfirmado;
        internal set
        {
            if (_emailConfirmado != value)
            {
                _emailConfirmado = value;
                CarimboSeguranca = NovoCarimbo();
            }
        }
    }

    /// <summary>Indica se administra a instalação; mudar o valor renova o <see cref="CarimboSeguranca"/>.</summary>
    public bool AdministradorInstalacao
    {
        get => _administradorInstalacao;
        internal set
        {
            if (_administradorInstalacao != value)
            {
                _administradorInstalacao = value;
                CarimboSeguranca = NovoCarimbo();
            }
        }
    }

    /// <summary>Carimbo de segurança (valor aleatório); invalida as sessões quando muda.</summary>
    public string CarimboSeguranca { get; internal set; }

    /// <summary>Hash da palavra-passe, se tiver.</summary>
    public string? HashPalavraPasse { get; internal set; }

    /// <summary>Tentativas de entrada falhadas seguidas.</summary>
    public int TentativasFalhadas { get; internal set; }

    /// <summary>Fim do bloqueio, em UTC, se estiver bloqueado.</summary>
    public DateTime? BloqueadoAte { get; internal set; }

    /// <summary>Indica se tem de mudar a palavra-passe na próxima entrada.</summary>
    public bool MudarPalavraPasse { get; internal set; }

    private static string NovoCarimbo() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    internal static string NormalizarEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256 || email.Contains('\0') || char.IsWhiteSpace(email[0]) || char.IsWhiteSpace(email[^1]))
        {
            throw MensagemEmail();
        }

        // Igual ao UpperInvariantLookupNormalizer do Identity.
        string normalizado;
        try
        {
            normalizado = email.Normalize().ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            // Par de substitutos solto.
            throw MensagemEmail();
        }

        return normalizado.Length > 256 ? throw MensagemEmail() : normalizado;
    }

    private static ArgumentException MensagemEmail() =>
        new("O email é obrigatório, com até 256 caracteres e sem espaços no início nem no fim.", "email");

    private static void ValidarNome(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 200 || nome.Contains('\0'))
        {
            throw new ArgumentException("O nome deve ter entre 1 e 200 caracteres.", nameof(nome));
        }
    }
}

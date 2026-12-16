using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Empresas;

/// <summary>Empresa (locatário) do sistema.</summary>
public sealed class Empresa : Entidade
{
    private string _nome;
    private string _fuso;

    /// <summary>Cria uma empresa, validando os dados.</summary>
    public Empresa(string nome, string pais, string numeroFiscal, string fuso)
    {
        ValidarNome(nome);
        ValidarFuso(fuso);
        if (pais is not [>= 'A' and <= 'Z', >= 'A' and <= 'Z'])
        {
            throw new ArgumentException("O país deve ser um código ISO de duas letras maiúsculas.", nameof(pais));
        }

        if (!Empresas.NumeroFiscal.EValido(pais, numeroFiscal))
        {
            throw new ArgumentException("O número fiscal é inválido para o país.", nameof(numeroFiscal));
        }

        _nome = nome;
        _fuso = fuso;
        Pais = pais;
        NumeroFiscal = numeroFiscal.ToUpperInvariant();
    }

    // Usado pelo EF Core para materializar sem validar.
    private Empresa()
    {
        _nome = string.Empty;
        _fuso = string.Empty;
        Pais = string.Empty;
        NumeroFiscal = string.Empty;
    }

    /// <summary>Nome da empresa (1 a 200 caracteres).</summary>
    public string Nome
    {
        get => _nome;
        set
        {
            ValidarNome(value);
            _nome = value;
        }
    }

    /// <summary>Código ISO do país; só se define na criação.</summary>
    public string Pais { get; private set; }

    /// <summary>Número fiscal (NUIT em Moçambique); só se define na criação.</summary>
    public string NumeroFiscal { get; private set; }

    /// <summary>Fuso horário IANA da empresa (até 50 caracteres).</summary>
    public string Fuso
    {
        get => _fuso;
        set
        {
            ValidarFuso(value);
            _fuso = value;
        }
    }

    /// <summary>Dia actual no fuso da empresa.</summary>
    public DateOnly Hoje(TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(Fuso)).DateTime);
    }

    private static void ValidarFuso(string fuso)
    {
        if (string.IsNullOrWhiteSpace(fuso) || fuso.Length > 50 || !TimeZoneInfo.TryFindSystemTimeZoneById(fuso, out _))
        {
            throw new ArgumentException("O fuso deve ser um identificador IANA conhecido, com até 50 caracteres.", nameof(fuso));
        }
    }

    private static void ValidarNome(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 200 || nome.Contains('\0'))
        {
            throw new ArgumentException("O nome deve ter entre 1 e 200 caracteres.", nameof(nome));
        }
    }
}

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Empresas;

/// <summary>Empresa (locatário) do sistema.</summary>
public sealed class Empresa : Entidade
{
    private string _nome;

    /// <summary>Cria uma empresa, validando os dados.</summary>
    public Empresa(string nome, string pais, string numeroFiscal)
    {
        ValidarNome(nome);
        if (pais is not [>= 'A' and <= 'Z', >= 'A' and <= 'Z'])
        {
            throw new ArgumentException("O país deve ser um código ISO de duas letras maiúsculas.", nameof(pais));
        }

        if (!Empresas.NumeroFiscal.EValido(pais, numeroFiscal))
        {
            throw new ArgumentException("O número fiscal é inválido para o país.", nameof(numeroFiscal));
        }

        _nome = nome;
        Pais = pais;
        NumeroFiscal = numeroFiscal.ToUpperInvariant();
    }

    // Usado pelo EF Core para materializar sem validar.
    private Empresa()
    {
        _nome = string.Empty;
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

    private static void ValidarNome(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 200)
        {
            throw new ArgumentException("O nome deve ter entre 1 e 200 caracteres.", nameof(nome));
        }
    }
}

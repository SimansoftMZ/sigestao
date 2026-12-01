namespace Simansoft.SiGestao.Core;

/// <summary>Validação do número fiscal por país.</summary>
public static class NumeroFiscal
{
    /// <summary>Indica se o número fiscal é válido para o país (código ISO de duas letras).</summary>
    public static bool EValido(string pais, string numero) => pais switch
    {
        "MZ" => numero.Length == 9 && numero[0] != '0' && numero.All(char.IsAsciiDigit),
        _ => numero.Length is >= 1 and <= 20 && !string.IsNullOrWhiteSpace(numero),
    };
}

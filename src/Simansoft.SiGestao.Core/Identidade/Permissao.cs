namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Permissão que um módulo declara, identificada por um código da forma <c>Area.Accao</c>.</summary>
public sealed record Permissao
{
    /// <summary>Cria uma permissão.</summary>
    /// <param name="codigo">Código da forma <c>Area.Accao</c>: dois segmentos de letras (A–Z, a–z), cada um começado por maiúscula, separados por um ponto, até 100 caracteres.</param>
    /// <param name="descricao">Descrição legível da permissão; obrigatória.</param>
    /// <exception cref="ArgumentException">O código ou a descrição é inválido.</exception>
    public Permissao(string codigo, string descricao)
    {
        if (!CodigoValido(codigo))
        {
            throw new ArgumentException("O código da permissão deve ter a forma Area.Accao: dois segmentos de letras (A–Z, a–z), cada um começado por maiúscula, separados por um ponto, até 100 caracteres.", nameof(codigo));
        }

        if (string.IsNullOrWhiteSpace(descricao))
        {
            throw new ArgumentException("A descrição da permissão é obrigatória.", nameof(descricao));
        }

        Codigo = codigo;
        Descricao = descricao;
    }

    /// <summary>Código da permissão (<c>Area.Accao</c>).</summary>
    public string Codigo { get; }

    /// <summary>Descrição legível da permissão.</summary>
    public string Descricao { get; }

    internal static bool CodigoValido(string? codigo)
    {
        if (codigo is null || codigo.Length > 100)
        {
            return false;
        }

        var segmentos = 0;
        var inicio = true;
        foreach (var c in codigo)
        {
            if (c is '.')
            {
                if (inicio || ++segmentos > 1)
                {
                    return false;
                }

                inicio = true;
            }
            else if (inicio ? c is not (>= 'A' and <= 'Z') : c is not (>= 'A' and <= 'Z') and not (>= 'a' and <= 'z'))
            {
                return false;
            }
            else
            {
                inicio = false;
            }
        }

        return segmentos is 1 && !inicio;
    }
}

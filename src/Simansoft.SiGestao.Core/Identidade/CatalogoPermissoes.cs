namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Conjunto das permissões registadas pelos módulos, sem códigos repetidos.</summary>
public sealed class CatalogoPermissoes
{
    private readonly Permissao[] _todas;
    private readonly IReadOnlyList<Permissao> _leitura;

    /// <summary>Cria o catálogo com exactamente as permissões recebidas.</summary>
    /// <param name="permissoes">Permissões, pela ordem em que ficam em <see cref="Todas"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="permissoes"/> é nulo.</exception>
    /// <exception cref="ArgumentException">Há um elemento nulo ou um código repetido (sem distinguir maiúsculas).</exception>
    public CatalogoPermissoes(IEnumerable<Permissao> permissoes)
    {
        ArgumentNullException.ThrowIfNull(permissoes);

        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lista = new List<Permissao>();
        foreach (var permissao in permissoes)
        {
            if (permissao is null)
            {
                throw new ArgumentException("A lista de permissões tem um elemento nulo.", nameof(permissoes));
            }

            if (!vistos.Add(permissao.Codigo))
            {
                throw new ArgumentException($"A permissão «{permissao.Codigo}» está registada mais de uma vez.", nameof(permissoes));
            }

            lista.Add(permissao);
        }

        _todas = [.. lista];
        _leitura = Array.AsReadOnly(_todas);
    }

    /// <summary>Todas as permissões, pela ordem recebida.</summary>
    public IReadOnlyList<Permissao> Todas => _leitura;

    /// <summary>Indica se o catálogo tem uma permissão com este código exacto.</summary>
    /// <param name="codigo">Código a procurar; nulo dá falso.</param>
    /// <returns>Verdadeiro se o código existir, comparado de forma ordinal.</returns>
    public bool Contem(string? codigo) =>
        codigo is not null && Array.Exists(_todas, p => string.Equals(p.Codigo, codigo, StringComparison.Ordinal));
}

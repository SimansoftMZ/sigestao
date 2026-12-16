using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Perfil de uma empresa: um nome e um conjunto de permissões do catálogo.</summary>
public sealed class Perfil : EntidadeDeEmpresa
{
    internal const string NomeAdministrador = "Administrador";
    internal const string MensagemAdministrador = "O perfil Administrador não se altera nem se apaga.";

    private string _nome;

    /// <summary>Cria um perfil com as permissões indicadas.</summary>
    /// <param name="nome">Nome do perfil (1 a 100 caracteres, sem espaços no início nem no fim).</param>
    /// <param name="permissoes">Códigos das permissões, todos do catálogo e sem repetidos; pode ser vazio.</param>
    /// <param name="catalogo">Catálogo que valida os códigos.</param>
    /// <exception cref="ArgumentNullException"><paramref name="permissoes"/> ou <paramref name="catalogo"/> é nulo.</exception>
    /// <exception cref="ArgumentException">O nome é inválido ou reservado (Administrador, sem distinguir maiúsculas), ou um código não existe no catálogo ou está repetido.</exception>
    public Perfil(string nome, IEnumerable<string> permissoes, CatalogoPermissoes catalogo)
    {
        ArgumentNullException.ThrowIfNull(permissoes);
        ArgumentNullException.ThrowIfNull(catalogo);
        ValidarNome(nome);
        ValidarNaoReservado(nome);

        var codigos = ValidarCodigos(permissoes, catalogo);
        foreach (var codigo in codigos)
        {
            Permissoes.Add(new PerfilPermissao(Id, codigo));
        }

        _nome = nome;
    }

    // Usado pelo EF Core para materializar sem validar.
    private Perfil()
    {
        _nome = string.Empty;
    }

    /// <summary>Nome do perfil; o do perfil Administrador não se altera.</summary>
    /// <exception cref="ArgumentException">O nome é inválido ou reservado (Administrador, sem distinguir maiúsculas).</exception>
    /// <exception cref="InvalidOperationException">O perfil é o Administrador.</exception>
    public string Nome
    {
        get => _nome;
        set
        {
            ValidarNome(value);
            if (Administrador)
            {
                throw new InvalidOperationException(MensagemAdministrador);
            }

            ValidarNaoReservado(value);
            _nome = value;
        }
    }

    /// <summary>Indica se é o perfil Administrador da empresa.</summary>
    public bool Administrador { get; private set; }

    internal List<PerfilPermissao> Permissoes { get; } = [];

    /// <summary>Cria o perfil Administrador, sem linhas de permissões.</summary>
    internal static Perfil CriarAdministrador() =>
        new() { _nome = NomeAdministrador, Administrador = true };

    /// <summary>Muda as permissões para o conjunto indicado, tocando só nas linhas que entram ou saem. Pressupõe as permissões carregadas.</summary>
    /// <exception cref="InvalidOperationException">O perfil é o Administrador.</exception>
    /// <exception cref="ArgumentException">Um código não existe no catálogo ou está repetido.</exception>
    internal void DefinirPermissoes(IEnumerable<string> permissoes, CatalogoPermissoes catalogo)
    {
        ArgumentNullException.ThrowIfNull(permissoes);
        ArgumentNullException.ThrowIfNull(catalogo);
        if (Administrador)
        {
            throw new InvalidOperationException(MensagemAdministrador);
        }

        var codigos = ValidarCodigos(permissoes, catalogo);
        Permissoes.RemoveAll(p => !codigos.Contains(p.Permissao));
        foreach (var codigo in codigos.Where(c => !Permissoes.Exists(p => p.Permissao == c)))
        {
            Permissoes.Add(new PerfilPermissao(Id, codigo));
        }
    }

    private static List<string> ValidarCodigos(IEnumerable<string> permissoes, CatalogoPermissoes catalogo)
    {
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var codigos = new List<string>();
        foreach (var codigo in permissoes)
        {
            if (!catalogo.Contem(codigo))
            {
                throw new ArgumentException($"A permissão «{codigo}» não existe no catálogo.", nameof(permissoes));
            }

            if (!vistos.Add(codigo))
            {
                throw new ArgumentException($"A permissão «{codigo}» está repetida no perfil.", nameof(permissoes));
            }

            codigos.Add(codigo);
        }

        return codigos;
    }

    private static void ValidarNaoReservado(string nome)
    {
        if (string.Equals(nome, NomeAdministrador, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"O nome «{NomeAdministrador}» está reservado ao perfil Administrador.", nameof(nome));
        }
    }

    private static void ValidarNome(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 100 || nome.Contains('\0') || char.IsWhiteSpace(nome[0]) || char.IsWhiteSpace(nome[^1]))
        {
            throw new ArgumentException("O nome do perfil deve ter entre 1 e 100 caracteres, sem espaços no início nem no fim.", nameof(nome));
        }
    }
}

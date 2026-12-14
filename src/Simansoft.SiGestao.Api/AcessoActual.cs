namespace Simansoft.SiGestao.Api;

/// <summary>Acesso do utilizador à empresa do pedido (<c>X-Empresa</c>): se o perfil é o Administrador e as permissões que tem. Definido pelo middleware do pedido.</summary>
public sealed class AcessoActual
{
    private HashSet<string> _permissoes = [];
    private bool _definido;

    /// <summary>Indica se o perfil do utilizador na empresa é o Administrador (que tem todas as permissões).</summary>
    public bool Administrador { get; private set; }

    /// <summary>Permissões do perfil na empresa; vazio sem empresa.</summary>
    public IReadOnlySet<string> Permissoes => _permissoes;

    /// <summary>Indica se o utilizador tem a permissão: é Administrador ou o código está nas permissões (sem aceitar outras maiúsculas).</summary>
    /// <param name="codigo">Código da permissão.</param>
    /// <returns><see langword="true"/> se tem a permissão.</returns>
    public bool Tem(string codigo) => Administrador || _permissoes.Contains(codigo);

    internal void Definir(bool administrador, IEnumerable<string> permissoes)
    {
        if (_definido)
        {
            throw new InvalidOperationException("O acesso actual já foi definido.");
        }

        _definido = true;
        Administrador = administrador;
        _permissoes = new HashSet<string>(permissoes, StringComparer.Ordinal);
    }
}

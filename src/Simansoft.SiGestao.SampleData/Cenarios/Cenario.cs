using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Conjunto de dados fictícios com nome, para o <see cref="Semeador"/>.</summary>
public abstract class Cenario
{
    /// <summary>Nome do cenário, como se indica em <c>--cenario</c>.</summary>
    public abstract string Nome { get; }

    /// <summary>Cria as empresas do cenário, sempre com instâncias novas.</summary>
    public abstract IReadOnlyList<Empresa> CriarEmpresas();

    /// <summary>Cria as séries de uma empresa do cenário; por omissão, nenhuma.</summary>
    /// <param name="empresa">Empresa criada por <see cref="CriarEmpresas"/>.</param>
    public virtual IReadOnlyList<SerieFicticia> CriarSeries(Empresa empresa) => [];

    /// <summary>Cria os utilizadores do cenário, sempre com instâncias novas; por omissão, nenhum.</summary>
    public virtual IReadOnlyList<UtilizadorFicticio> CriarUtilizadores() => [];

    /// <summary>Cria os perfis de uma empresa, sem o Administrador (que é implícito); por omissão, nenhum.</summary>
    /// <param name="empresa">Empresa criada por <see cref="CriarEmpresas"/>.</param>
    public virtual IReadOnlyList<PerfilFicticio> CriarPerfis(Empresa empresa) => [];

    /// <summary>Cria os acessos de uma empresa; o perfil é <c>Administrador</c> ou um nome de <see cref="CriarPerfis"/>; por omissão, nenhum.</summary>
    /// <param name="empresa">Empresa criada por <see cref="CriarEmpresas"/>.</param>
    public virtual IReadOnlyList<AcessoFicticio> CriarAcessos(Empresa empresa) => [];

    /// <summary>Cria os convites de uma empresa; o perfil é <c>Administrador</c> ou um nome de <see cref="CriarPerfis"/>; por omissão, nenhum.</summary>
    /// <param name="empresa">Empresa criada por <see cref="CriarEmpresas"/>.</param>
    public virtual IReadOnlyList<ConviteFicticio> CriarConvites(Empresa empresa) => [];
}

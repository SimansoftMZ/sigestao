using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Conjunto de dados fictícios com nome, para o <see cref="Semeador"/>.</summary>
public abstract class Cenario
{
    /// <summary>Nome do cenário, como se indica em <c>--cenario</c>.</summary>
    public abstract string Nome { get; }

    /// <summary>Cria as empresas do cenário, sempre com instâncias novas.</summary>
    public abstract IReadOnlyList<Empresa> CriarEmpresas();
}

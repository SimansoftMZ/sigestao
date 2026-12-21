namespace Simansoft.SiGestao.Api.Externos;

/// <summary>O fornecedor externo não respondeu (rede, tempo esgotado, 5xx ou resposta acima do limite). Sem detalhes: o URI leva tokens.</summary>
internal sealed class FornecedorIndisponivelException : Exception
{
    public FornecedorIndisponivelException()
        : base("O fornecedor não respondeu.")
    {
    }
}

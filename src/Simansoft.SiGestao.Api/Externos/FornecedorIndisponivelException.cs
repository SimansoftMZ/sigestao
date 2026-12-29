namespace Simansoft.SiGestao.Api.Externos;

/// <summary>O fornecedor externo não respondeu (rede, tempo esgotado, resposta acima do limite, metadados ou JWKS inacessíveis, ou erro passageiro do Graph). Sem detalhes: o URI leva tokens.</summary>
internal sealed class FornecedorIndisponivelException : Exception
{
    public FornecedorIndisponivelException()
        : base("O fornecedor não respondeu.")
    {
    }
}

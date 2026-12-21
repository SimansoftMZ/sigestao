namespace Simansoft.SiGestao.Api.Externos;

/// <summary>Marca os endpoints que também podem dar 503 por o fornecedor externo não responder; serve só à documentação OpenAPI.</summary>
internal sealed class CausaFornecedorExterno
{
    public static readonly CausaFornecedorExterno Instancia = new();
}

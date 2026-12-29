using Microsoft.AspNetCore.Http.Metadata;

namespace Simansoft.SiGestao.Api.Limites;

/// <summary>Limite do corpo dos pedidos anónimos: 64 KB. O maior pedido legítimo (aceitar um convite com um fornecedor externo) fica por volta dos 20 KB.</summary>
internal sealed class LimiteCorpo : IRequestSizeLimitMetadata
{
    /// <summary>Mensagem do 413, na resposta e no OpenAPI. Sem o número, porque também serve os limites do servidor e das distros.</summary>
    public const string Mensagem = "O corpo do pedido é demasiado grande.";

    public static readonly LimiteCorpo Instancia = new();

    private LimiteCorpo()
    {
    }

    public long? MaxRequestBodySize => 65_536;
}

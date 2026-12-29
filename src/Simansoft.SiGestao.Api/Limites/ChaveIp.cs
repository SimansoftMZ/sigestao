using System.Net;

namespace Simansoft.SiGestao.Api.Limites;

/// <summary>Chave de partição por origem: o endereço IPv4, ou o prefixo /64 de um IPv6.</summary>
internal static class ChaveIp
{
    /// <summary>Calcula a chave; sem endereço (por exemplo, num servidor de teste) a chave é vazia e todos partilham uma partição.</summary>
    /// <param name="endereco">Endereço remoto do pedido.</param>
    /// <returns>A chave.</returns>
    public static string De(IPAddress? endereco)
    {
        if (endereco is null)
        {
            return string.Empty;
        }

        endereco = Desmapear(endereco);
        if (endereco.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return endereco.ToString();
        }

        Span<byte> bytes = stackalloc byte[16];
        endereco.TryWriteBytes(bytes, out _);
        bytes[8..].Clear();
        return new IPAddress(bytes).ToString() + "/64";
    }

    /// <summary>Escreve o endereço completo, para os registos de auditoria.</summary>
    /// <param name="endereco">Endereço remoto do pedido.</param>
    /// <returns>O texto, ou nulo sem endereço.</returns>
    public static string? Texto(IPAddress? endereco) =>
        // Reconstruído pelos bytes, o IPv6 perde a zona, que podia passar o tamanho da coluna.
        endereco is null ? null : new IPAddress(Desmapear(endereco).GetAddressBytes()).ToString();

    private static IPAddress Desmapear(IPAddress endereco) => endereco.IsIPv4MappedToIPv6 ? endereco.MapToIPv4() : endereco;
}

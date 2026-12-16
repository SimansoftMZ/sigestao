using System.Net;

namespace Simansoft.SiGestao.Api.Email;

internal static class CodificacaoHtml
{
    public static string Codificar(string valor) => WebUtility.HtmlEncode(valor);
}

using System.Net;

using Microsoft.AspNetCore.Builder;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>O <c>TestServer</c> deixa o <c>RemoteIpAddress</c> nulo; este middleware define-o a partir do cabeçalho <c>X-Ip-Teste</c>.</summary>
public static class IpTeste
{
    /// <summary>Nome do cabeçalho de teste.</summary>
    public const string Cabecalho = "X-Ip-Teste";

    /// <summary>Põe o middleware no pipeline; chama-se antes do <c>UseSiGestao</c>.</summary>
    public static void Usar(WebApplication aplicacao) =>
        aplicacao.Use((contexto, seguinte) =>
        {
            if (contexto.Request.Headers.TryGetValue(Cabecalho, out var ip) && IPAddress.TryParse(ip.ToString(), out var endereco))
            {
                contexto.Connection.RemoteIpAddress = endereco;
            }

            return seguinte(contexto);
        });
}

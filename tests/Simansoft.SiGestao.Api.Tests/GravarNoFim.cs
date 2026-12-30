using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Grava o contexto do pedido depois do endpoint, no mesmo âmbito: é a «operação seguinte do mesmo pedido», que leva o que o endpoint deixou por gravar.</summary>
public sealed class GravarNoFim : IStartupFilter
{
    private Exception? _falha;

    /// <summary>Falha se alguma das gravações tiver lançado; a resposta já pode ter partido, por isso a excepção guarda-se.</summary>
    public void ExigirSemFalha() => Assert.Null(_falha);

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => aplicacao =>
    {
        aplicacao.Use(async (HttpContext contexto, RequestDelegate seguinte) =>
        {
            await seguinte(contexto);
            try
            {
                await contexto.RequestServices.GetRequiredService<ContextoApiTeste>().SaveChangesAsync(contexto.RequestAborted);
            }
            catch (Exception excepcao)
            {
                Interlocked.CompareExchange(ref _falha, excepcao, null);
                throw;
            }
        });
        next(aplicacao);
    };
}

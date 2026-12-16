using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Simansoft.SiGestao.Api.Limites;

/// <summary>Ponto de extensão para CAPTCHA: a distro regista uma implementação e os endpoints que chamam <c>ComCaptcha</c> passam por ela.</summary>
[CLSCompliant(false)]
public interface IFiltroCaptcha : IEndpointFilter;

internal static class CaptchaExtensions
{
    /// <summary>Se houver um <see cref="IFiltroCaptcha"/> nos serviços do pedido, delega nele; senão segue.</summary>
    public static TBuilder ComCaptcha<TBuilder>(this TBuilder construtor)
        where TBuilder : IEndpointConventionBuilder =>
        construtor.AddEndpointFilter((contexto, seguinte) =>
            contexto.HttpContext.RequestServices.GetService(typeof(IFiltroCaptcha)) is IFiltroCaptcha filtro
                ? filtro.InvokeAsync(contexto, seguinte)
                : seguinte(contexto));
}

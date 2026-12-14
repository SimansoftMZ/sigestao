using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Requisito das exigências: só passa quando o middleware do pedido (<c>UseSiGestao</c>) as conferiu. Sem o middleware, a autorização recusa.
/// É o seu próprio handler, corrido pelo <c>PassThroughAuthorizationHandler</c> do ASP.NET Core.</summary>
internal sealed class PedidoTratado : AuthorizationHandler<PedidoTratado>, IAuthorizationRequirement
{
    public static readonly PedidoTratado Instancia = new();

    public static readonly object Marca = new();

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PedidoTratado requirement)
    {
        if (context.Resource is HttpContext ctx && ctx.Items.ContainsKey(Marca))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Responde as recusas da autorização em <c>ProblemDetails</c>.</summary>
internal sealed class ResultadoAutorizacao : IAuthorizationMiddlewareResultHandler
{
    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            return PedidoMiddleware.RecusarAsync(context, StatusCodes.Status401Unauthorized, "É preciso entrar para usar este recurso.");
        }

        return authorizeResult.Forbidden
            ? PedidoMiddleware.RecusarAsync(context, StatusCodes.Status403Forbidden, "Não tem permissão para este pedido.")
            : next(context);
    }
}

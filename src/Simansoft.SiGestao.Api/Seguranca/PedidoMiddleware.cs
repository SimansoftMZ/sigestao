using System.Globalization;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Tratamento do pedido (utilizador, palavra-passe temporária, empresa, acesso e exigências); delegates estáticos, sem reflexão.</summary>
internal static class PedidoMiddleware
{
    public const string MensagemSemSessao = "É preciso entrar para usar este recurso.";

    private const string CabecalhoEmpresa = "X-Empresa";

    public static Task RecusarAsync(HttpContext ctx, int estado, string detalhe) =>
        TypedResults.Problem(detalhe, statusCode: estado).ExecuteAsync(ctx);

    public static async Task RecusarCorpoIlegivelAsync(HttpContext ctx, RequestDelegate seguinte)
    {
        // Todo o 401 da API (pipeline, endpoints e distro) leva o desafio do RFC 9110, sem «error=» para não dizer se o token expirou.
        ctx.Response.OnStarting(static estado =>
        {
            var resposta = (HttpResponse)estado;
            if (resposta.StatusCode == StatusCodes.Status401Unauthorized && !resposta.Headers.ContainsKey("WWW-Authenticate"))
            {
                resposta.Headers.WWWAuthenticate = "Bearer";
            }

            return Task.CompletedTask;
        }, ctx.Response);
        try
        {
            await seguinte(ctx);
        }
        catch (BadHttpRequestException e) when (!ctx.Response.HasStarted)
        {
            // Não se usa a mensagem da excepção: pode trazer partes do corpo.
            await RecusarAsync(ctx, e.StatusCode, e.StatusCode == StatusCodes.Status400BadRequest
                ? "O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros."
                : e.StatusCode == StatusCodes.Status413PayloadTooLarge ? LimiteCorpo.Mensagem : "O pedido não se consegue ler.");
            return;
        }

        // O 415 e o 413 do código gerado não passam por excepção.
        if (ctx.Response.StatusCode == StatusCodes.Status415UnsupportedMediaType && !ctx.Response.HasStarted)
        {
            await RecusarAsync(ctx, StatusCodes.Status415UnsupportedMediaType, "O corpo do pedido tem de ser application/json.");
        }
        else if (ctx.Response.StatusCode == StatusCodes.Status413PayloadTooLarge && !ctx.Response.HasStarted)
        {
            await RecusarAsync(ctx, StatusCodes.Status413PayloadTooLarge, LimiteCorpo.Mensagem);
        }
    }

    // Sem afirmação legível, não é recente.
    internal static bool EntrouHaPouco(HttpContext ctx) =>
        long.TryParse(ctx.User.FindFirstValue(FabricaPrincipaisUtilizador.MomentoEntrada), NumberStyles.None, CultureInfo.InvariantCulture, out var momento)
        && ctx.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().ToUnixTimeSeconds() - momento <= 600;

    public static async Task TratarAsync(HttpContext ctx, RequestDelegate seguinte)
    {
        // Antes da saída dos anónimos, que também gravam.
        var auditoria = ctx.RequestServices.GetRequiredService<ContextoAuditoria>();
        auditoria.Origem = OrigemAuditoria.Api;
        auditoria.Ip = ChaveIp.Texto(ctx.Connection.RemoteIpAddress);

        var endpoint = ctx.GetEndpoint();
        // As exigências num endpoint anónimo recusam-se ao montar a rota (ExigenciasExtensions).
        if (endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            await seguinte(ctx);
            return;
        }

        // Só se validam sessões do bearer: com outro esquema por omissão, o ctx.User viria de outro esquema
        // e uma política com o bearer só o autenticaria depois daqui.
        var omissao = await ctx.RequestServices.GetRequiredService<IAuthenticationSchemeProvider>().GetDefaultAuthenticateSchemeAsync();
        if (omissao?.Name != IdentityConstants.BearerScheme)
        {
            throw new InvalidOperationException(
                $"O endpoint {endpoint?.DisplayName ?? ctx.Request.Path} passa pelo siGestão e o esquema de autenticação por omissão não é o bearer do siGestão.");
        }

        if (endpoint?.Metadata.GetMetadata<ExigenciaPedido>() is not null)
        {
            // Outro esquema de autenticação misturaria identidades com as exigências do siGestão.
            var politica = await AuthorizationPolicy.CombineAsync(
                ctx.RequestServices.GetRequiredService<IAuthorizationPolicyProvider>(),
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());
            if (politica is not null && politica.AuthenticationSchemes.Any(e => e != IdentityConstants.BearerScheme))
            {
                throw new InvalidOperationException(
                    $"O endpoint {endpoint.DisplayName} tem exigências do siGestão e uma política com outro esquema de autenticação; só o esquema bearer do siGestão é aceite.");
            }
        }

        if (ctx.User.Identity?.IsAuthenticated != true)
        {
            // Outro esquema de autenticação não passa por aqui: com exigências, recusa-se já.
            if (endpoint?.Metadata.GetMetadata<ExigenciaPedido>() is not null)
            {
                await RecusarAsync(ctx, StatusCodes.Status401Unauthorized, MensagemSemSessao);
                return;
            }

            await seguinte(ctx);
            return;
        }

        // Sem endpoint (rota inexistente), as verificações comuns correm como num endpoint sem exigências.
        var exigencias = endpoint?.Metadata.GetOrderedMetadata<ExigenciaPedido>() ?? [];
        var servicos = ctx.RequestServices;
        var contexto = servicos.GetRequiredService<SiGestaoDbContext>();
        var ct = ctx.RequestAborted;

        var claims = servicos.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity;
        var carimboToken = ctx.User.FindFirstValue(claims.SecurityStampClaimType);
        if (!Guid.TryParse(ctx.User.FindFirstValue(claims.UserIdClaimType), out var utilizadorId) || carimboToken is null)
        {
            await RecusarAsync(ctx, StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
            return;
        }

        var utilizador = await contexto.Set<Utilizador>().AsNoTracking()
            .Where(u => u.Id == utilizadorId)
            .Select(u => new { u.Activo, u.CarimboSeguranca, u.MudarPalavraPasse, u.AdministradorInstalacao })
            .FirstOrDefaultAsync(ct);
        if (utilizador is not { Activo: true } || !string.Equals(utilizador.CarimboSeguranca, carimboToken, StringComparison.Ordinal))
        {
            await RecusarAsync(ctx, StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
            return;
        }

        // Só com a sessão conferida: antes disto o identificador do token não vale como autor.
        auditoria.AutorId = utilizadorId;

        if (utilizador.MudarPalavraPasse && !exigencias.Any(e => e.PermitePalavraPasseTemporaria))
        {
            await RecusarAsync(ctx, StatusCodes.Status403Forbidden, "Tem de mudar a palavra-passe antes de continuar.");
            return;
        }

        if (exigencias.Any(e => e.SessaoRecente) && !EntrouHaPouco(ctx))
        {
            await RecusarAsync(ctx, StatusCodes.Status403Forbidden, "Entre de novo para continuar.");
            return;
        }

        var comEmpresa = ctx.Request.Headers.ContainsKey(CabecalhoEmpresa);
        if (comEmpresa)
        {
            var cabecalho = ctx.Request.Headers[CabecalhoEmpresa];
            if (cabecalho.Count != 1 || !Guid.TryParse(cabecalho[0], out var empresaId))
            {
                await RecusarAsync(ctx, StatusCodes.Status400BadRequest, "O cabeçalho X-Empresa tem de ter um só identificador de empresa (GUID).");
                return;
            }

            var filtro = new[] { ModeloExtensions.FiltroEmpresa };
            var linhas = await (
                from a in contexto.Set<Acesso>().IgnoreQueryFilters(filtro).AsNoTracking()
                where a.UtilizadorId == utilizadorId && a.EmpresaId == empresaId
                join p in contexto.Set<Perfil>().IgnoreQueryFilters(filtro) on new { a.EmpresaId, a.PerfilId } equals new { p.EmpresaId, PerfilId = p.Id }
                join pp in contexto.Set<PerfilPermissao>().IgnoreQueryFilters(filtro) on new { p.EmpresaId, PerfilId = p.Id } equals new { pp.EmpresaId, pp.PerfilId } into permissoes
                from pp in permissoes.DefaultIfEmpty()
                select new { p.Administrador, Permissao = pp == null ? null : pp.Permissao }).ToListAsync(ct);
            if (linhas.Count == 0)
            {
                await RecusarAsync(ctx, StatusCodes.Status403Forbidden, "Não tem acesso a esta empresa.");
                return;
            }

            servicos.GetRequiredService<EmpresaActual>().Definir(empresaId);
            servicos.GetRequiredService<AcessoActual>().Definir(
                linhas[0].Administrador,
                linhas.Where(l => l.Permissao is not null).Select(l => l.Permissao!));
        }

        if (exigencias.Any(e => e.AdministradorInstalacao) && !utilizador.AdministradorInstalacao)
        {
            await RecusarAsync(ctx, StatusCodes.Status403Forbidden, "Só um administrador da instalação pode fazer este pedido.");
            return;
        }

        if (!comEmpresa && exigencias.Any(e => e.Empresa || e.Permissao is not null))
        {
            await RecusarAsync(ctx, StatusCodes.Status400BadRequest, "Indique a empresa no cabeçalho X-Empresa.");
            return;
        }

        var acesso = servicos.GetRequiredService<AcessoActual>();
        foreach (var codigo in exigencias.Select(e => e.Permissao).OfType<string>())
        {
            if (!acesso.Tem(codigo))
            {
                await RecusarAsync(ctx, StatusCodes.Status403Forbidden, $"O seu perfil nesta empresa não tem a permissão «{codigo}».");
                return;
            }
        }

        ctx.Items[PedidoTratado.Marca] = true;
        await seguinte(ctx);
    }
}

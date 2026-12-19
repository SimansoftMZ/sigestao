using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api;

/// <summary>Exigências de um endpoint ou grupo, conferidas pelo middleware do pedido (<c>UseSiGestao</c>). Cada uma exige também autenticação e, sem o middleware, a autorização recusa o pedido.</summary>
[CLSCompliant(false)]
public static class ExigenciasExtensions
{
    /// <summary>Exige o cabeçalho <c>X-Empresa</c> com uma empresa a que o utilizador tem acesso.</summary>
    /// <typeparam name="TBuilder">Tipo do construtor.</typeparam>
    /// <param name="construtor">Endpoint ou grupo.</param>
    /// <returns>O mesmo construtor.</returns>
    public static TBuilder ExigeEmpresa<TBuilder>(this TBuilder construtor)
        where TBuilder : IEndpointConventionBuilder =>
        Exigir(construtor, new ExigenciaPedido { Empresa = true });

    /// <summary>Exige a empresa e que o perfil do utilizador nela tenha a permissão.</summary>
    /// <typeparam name="TBuilder">Tipo do construtor.</typeparam>
    /// <param name="construtor">Endpoint ou grupo.</param>
    /// <param name="codigo">Código da permissão, da forma <c>Area.Accao</c>.</param>
    /// <returns>O mesmo construtor.</returns>
    /// <exception cref="ArgumentException">O código não tem a forma de uma permissão.</exception>
    public static TBuilder ExigePermissao<TBuilder>(this TBuilder construtor, string codigo)
        where TBuilder : IEndpointConventionBuilder
    {
        _ = new Permissao(codigo, "validação do código");
        return Exigir(construtor, new ExigenciaPedido { Permissao = codigo });
    }

    /// <summary>Exige que o utilizador seja administrador da instalação.</summary>
    /// <typeparam name="TBuilder">Tipo do construtor.</typeparam>
    /// <param name="construtor">Endpoint ou grupo.</param>
    /// <returns>O mesmo construtor.</returns>
    public static TBuilder ExigeAdministradorInstalacao<TBuilder>(this TBuilder construtor)
        where TBuilder : IEndpointConventionBuilder =>
        Exigir(construtor, new ExigenciaPedido { AdministradorInstalacao = true });

    /// <summary>Responde 503 quando a instalação não tem envio de email. Não exige autenticação: serve também endpoints anónimos e corre depois da autenticação e da leitura do corpo.</summary>
    /// <typeparam name="TBuilder">Tipo do construtor.</typeparam>
    /// <param name="construtor">Endpoint ou grupo.</param>
    /// <returns>O mesmo construtor.</returns>
    public static TBuilder ExigeEnvioEmail<TBuilder>(this TBuilder construtor)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(construtor);
        return construtor
            .WithMetadata(ExigenciaEnvioEmail.Instancia)
            .AddEndpointFilter((contexto, seguinte) =>
                contexto.HttpContext.RequestServices.GetRequiredService<FilaEmail>().Disponivel
                    ? seguinte(contexto)
                    : ValueTask.FromResult<object?>(TypedResults.Problem("O envio de email não está disponível nesta instalação.", statusCode: StatusCodes.Status503ServiceUnavailable)));
    }

    internal static TBuilder ExigeSessaoRecente<TBuilder>(this TBuilder construtor)
        where TBuilder : IEndpointConventionBuilder =>
        Exigir(construtor, new ExigenciaPedido { SessaoRecente = true });

    /// <summary>Responde 404 quando a forma de entrar não está configurada. Não exige autenticação.</summary>
    internal static TBuilder ExigeFormaEntrada<TBuilder>(this TBuilder construtor, FormaEntrada forma)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(construtor);
        return construtor
            .WithMetadata(new ExigenciaFormaEntrada(forma))
            .AddEndpointFilter((contexto, seguinte) =>
                contexto.HttpContext.RequestServices.GetRequiredService<OpcoesIdentidade>().Activa(forma)
                    ? seguinte(contexto)
                    : ValueTask.FromResult<object?>(TypedResults.Problem(ExigenciaFormaEntrada.Mensagem, statusCode: StatusCodes.Status404NotFound)));
    }

    internal static TBuilder Exigir<TBuilder>(this TBuilder construtor, ExigenciaPedido exigencia)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(construtor);
        construtor.Add(b => b.Metadata.Add(exigencia));

        // Sem o middleware, a autorização saltaria uma rota anónima: recusa-se ao montar a rota.
        construtor.Finally(b =>
        {
            if (b.Metadata.OfType<IAllowAnonymous>().Any())
            {
                throw new InvalidOperationException($"O endpoint {b.DisplayName} tem exigências do siGestão e está marcado como anónimo.");
            }
        });
        return construtor.RequireAuthorization();
    }
}

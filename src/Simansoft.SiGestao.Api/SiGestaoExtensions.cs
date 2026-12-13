using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api;

/// <summary>Registo e mapeamento da API do siGestão.</summary>
public static class SiGestaoExtensions
{
    /// <summary>Regista a autenticação (Identity e tokens bearer) e o JSON da API.
    /// A distro regista o seu contexto (<typeparamref name="TContexto"/>) e a <c>EmpresaActual</c>.</summary>
    /// <typeparam name="TContexto">Contexto de dados da distro.</typeparam>
    /// <param name="servicos">Colecção de serviços.</param>
    /// <returns>A mesma colecção.</returns>
    [CLSCompliant(false)]
    public static IServiceCollection AddSiGestao<TContexto>(this IServiceCollection servicos)
        where TContexto : SiGestaoDbContext
    {
        ArgumentNullException.ThrowIfNull(servicos);
        servicos.AddScoped<SiGestaoDbContext>(sp => sp.GetRequiredService<TContexto>());
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.AddAuthentication(IdentityConstants.BearerScheme)
            .AddBearerToken(IdentityConstants.BearerScheme, o =>
            {
                o.BearerTokenExpiration = TimeSpan.FromHours(1);
                o.RefreshTokenExpiration = TimeSpan.FromDays(14);
            });
        servicos.AddIdentityCore<Utilizador>(o =>
        {
            o.Password.RequiredLength = 12;
            o.Password.RequireDigit = false;
            o.Password.RequireLowercase = false;
            o.Password.RequireUppercase = false;
            o.Password.RequireNonAlphanumeric = false;
            o.Password.RequiredUniqueChars = 1;
            o.Lockout.MaxFailedAccessAttempts = 5;
            o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            o.Lockout.AllowedForNewUsers = true;
            o.SignIn.RequireConfirmedAccount = true;
            o.User.RequireUniqueEmail = true;
            o.User.AllowedUserNameCharacters = string.Empty;
        }).AddSignInManager();

        // Registados à mão, depois dos do Identity, para ganharem; o IdentityBuilder usaria reflexão.
        servicos.AddScoped<IUserStore<Utilizador>, UtilizadorStore>();
        servicos.AddScoped<IUserConfirmation<Utilizador>, ConfirmacaoUtilizador>();
        servicos.AddScoped<IdentityErrorDescriber, DescritorErrosIdentity>();
        servicos.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, SiGestaoJsonContext.Default));
        servicos.AddProblemDetails();
        return servicos;
    }

    /// <summary>Mapeia os endpoints do siGestão e devolve o grupo <c>/v1</c> para a distro lhe juntar os seus.</summary>
    /// <param name="rotas">Construtor de rotas.</param>
    /// <returns>O grupo <c>/v1</c>.</returns>
    [CLSCompliant(false)]
    public static RouteGroupBuilder MapSiGestao(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);
        var v1 = rotas.MapGroup("/v1");
        v1.MapAutenticacao();
        return v1;
    }
}

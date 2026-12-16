using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api;

/// <summary>Registo e mapeamento da API do siGestão.</summary>
public static class SiGestaoExtensions
{
    private const string MarcaUseSiGestao = "SiGestao:UseSiGestao";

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
        servicos.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(1, ApiJsonContext.Default));
        servicos.AddOpenApi("v1", DocumentacaoOpenApi.Configurar);
        servicos.AddProblemDetails();
        servicos.AddRouting();
        servicos.AddAuthorization();
        servicos.AddPermissoes();
        servicos.AddScoped<AcessoActual>();

        // O IConfiguration do builder do host: os builders registam-no por fábrica que ignora o fornecedor, por isso chama-se com um vazio.
        var configuracao = LerConfiguracaoRegistada(servicos);
        servicos.TryAddSingleton(sp => OpcoesEmail.Ler(sp.GetService<IConfiguration>()));
        if (!string.IsNullOrWhiteSpace(configuracao?["Email:Smtp:Servidor"]))
        {
            servicos.TryAddSingleton<IEnviadorEmail, EnviadorEmailSmtp>();
        }

        servicos.TryAddSingleton<FilaEmail>();
        servicos.AddHostedService<ServicoEnvioEmail>();
        servicos.AddSingleton<IAuthorizationMiddlewareResultHandler, ResultadoAutorizacao>();

        // PostConfigure para ganhar ao valor do ambiente: o código gerado dos endpoints lança em vez de responder 400 sozinho.
        servicos.PostConfigure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
        return servicos;
    }

    /// <summary>Põe no pipeline, por ordem, a recusa do corpo ilegível, a autenticação, o tratamento do pedido (utilizador, empresa e exigências) e a autorização.
    /// Chama-se antes de <see cref="MapSiGestao"/>.</summary>
    /// <param name="aplicacao">Construtor do pipeline.</param>
    /// <returns>O mesmo construtor.</returns>
    [CLSCompliant(false)]
    public static IApplicationBuilder UseSiGestao(this IApplicationBuilder aplicacao)
    {
        ArgumentNullException.ThrowIfNull(aplicacao);
        aplicacao.Properties[MarcaUseSiGestao] = true;
        return aplicacao
            .Use(PedidoMiddleware.RecusarCorpoIlegivelAsync)
            .UseAuthentication()
            .Use(PedidoMiddleware.TratarAsync)
            .UseAuthorization();
    }

    /// <summary>Mapeia os endpoints do siGestão e devolve o grupo <c>/v1</c> para a distro lhe juntar os seus.</summary>
    /// <param name="rotas">Construtor de rotas.</param>
    /// <returns>O grupo <c>/v1</c>.</returns>
    [CLSCompliant(false)]
    public static RouteGroupBuilder MapSiGestao(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);
        if (!rotas.CreateApplicationBuilder().Properties.ContainsKey(MarcaUseSiGestao))
        {
            throw new InvalidOperationException("Chame UseSiGestao() antes de MapSiGestao().");
        }

        var v1 = rotas.MapGroup("/v1");
        // A política por omissão não se junta a uma política explícita do endpoint: o requisito de utilizador autenticado vai à parte.
        v1.RequireAuthorization().WithMetadata(ExigeAutenticacao.Instancia);
        v1.MapAutenticacao();
        v1.MapEu();
        v1.MapEmpresas();
        v1.MapUtilizadores();
        v1.MapPerfis();
        v1.MapAcessos();
        return v1;
    }

    private static IConfiguration? LerConfiguracaoRegistada(IServiceCollection servicos)
    {
        var descritor = servicos.LastOrDefault(d => d.ServiceType == typeof(IConfiguration));
        if (descritor?.ImplementationInstance is IConfiguration instancia)
        {
            return instancia;
        }

        try
        {
            using var vazio = new ServiceCollection().BuildServiceProvider();
            return descritor?.ImplementationFactory?.Invoke(vazio) as IConfiguration;
        }
        catch (InvalidOperationException)
        {
            // Fábrica que precisa de serviços: sem SMTP automático (a distro regista o IEnviadorEmail).
            return null;
        }
    }

    private sealed class ExigeAutenticacao : IAuthorizationRequirementData
    {
        public static readonly ExigeAutenticacao Instancia = new();

        public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new DenyAnonymousAuthorizationRequirement()];
    }
}

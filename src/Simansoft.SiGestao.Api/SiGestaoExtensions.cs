using System.Threading.RateLimiting;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api;

/// <summary>Registo e mapeamento da API do siGestão.</summary>
public static class SiGestaoExtensions
{
    private const string MarcaUseSiGestao = "SiGestao:UseSiGestao";

    /// <summary>Regista a autenticação (Identity e tokens bearer) e o JSON da API.
    /// A distro regista o seu contexto (<typeparamref name="TContexto"/>); regista-se uma <c>EmpresaActual</c> e um <c>ContextoAuditoria</c> por omissão se a distro não o tiver feito.</summary>
    /// <typeparam name="TContexto">Contexto de dados da distro.</typeparam>
    /// <param name="servicos">Colecção de serviços.</param>
    /// <returns>A mesma colecção.</returns>
    [CLSCompliant(false)]
    public static IServiceCollection AddSiGestao<TContexto>(this IServiceCollection servicos)
        where TContexto : SiGestaoDbContext
    {
        ArgumentNullException.ThrowIfNull(servicos);
        // O contexto precisa dela para ser construído; a distro pode registar a sua antes.
        servicos.TryAddScoped<EmpresaActual>();
        servicos.TryAddScoped<ContextoAuditoria>();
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
            // Registados à mão, por tipo: o registo genérico do Identity usaria reflexão.
            o.Tokens.ProviderMap[NomesFornecedoresTokens.ConfirmacaoEmail] = new TokenProviderDescriptor(typeof(FornecedorTokenConfirmacaoEmail));
            o.Tokens.ProviderMap[NomesFornecedoresTokens.Recuperacao] = new TokenProviderDescriptor(typeof(FornecedorTokenRecuperacao));
            o.Tokens.EmailConfirmationTokenProvider = NomesFornecedoresTokens.ConfirmacaoEmail;
            o.Tokens.PasswordResetTokenProvider = NomesFornecedoresTokens.Recuperacao;
        }).AddSignInManager();
        servicos.TryAddTransient<FornecedorTokenConfirmacaoEmail>();
        servicos.TryAddTransient<FornecedorTokenRecuperacao>();
        servicos.Configure<OpcoesTokenConfirmacaoEmail>(o =>
        {
            o.Name = NomesFornecedoresTokens.ConfirmacaoEmail;
            o.TokenLifespan = TimeSpan.FromHours(24);
        });
        servicos.Configure<OpcoesTokenRecuperacao>(o =>
        {
            o.Name = NomesFornecedoresTokens.Recuperacao;
            o.TokenLifespan = TimeSpan.FromHours(1);
        });

        // Registados à mão, depois dos do Identity, para ganharem; o IdentityBuilder usaria reflexão.
        servicos.AddScoped<IUserStore<Utilizador>, UtilizadorStore>();
        servicos.AddScoped<IUserClaimsPrincipalFactory<Utilizador>, FabricaPrincipaisUtilizador>();
        servicos.AddScoped<IUserConfirmation<Utilizador>, ConfirmacaoUtilizador>();
        servicos.AddScoped<IdentityErrorDescriber, DescritorErrosIdentity>();
        // Secção 6 da especificação das passkeys; sem Identidade:Passkeys as rotas respondem 404 e a configuração não se usa.
        servicos.AddOptions<IdentityPasskeyOptions>().Configure<OpcoesIdentidade>((o, identidade) =>
        {
            if (identidade.ChavesAcesso is not { } chaves)
            {
                return;
            }

            o.ServerDomain = chaves.Dominio;
            o.UserVerificationRequirement = "required";
            o.ResidentKeyRequirement = "required";
            o.AttestationConveyancePreference = "none";
            o.IsAllowedAlgorithm = algoritmo => algoritmo is -7 or -257;
            o.AuthenticatorTimeout = TimeSpan.FromMinutes(5);
            o.ValidateOrigin = contexto =>
            {
                var aceite = !contexto.CrossOrigin && chaves.Origens.Contains(contexto.Origin, StringComparer.Ordinal);
                if (!aceite)
                {
                    // Só marca: quem escreve o aviso é o endpoint, uma vez por pedido e sem a origem.
                    contexto.HttpContext.Items[AutenticacaoEndpoints.OrigemRecusada] = true;
                }

                return ValueTask.FromResult(aceite);
            };
        });
        servicos.TryAddScoped<IPasskeyHandler<Utilizador>, PasskeyHandler<Utilizador>>();
        servicos.TryAddSingleton<RegistoUsoUnico>();
        // Cliente dos metadados e das chaves dos fornecedores externos; a distro configura-o (proxy) pelo nome.
        // O URI do Graph leva tokens: sem os loggers do cliente. Timeout e limite valem também para os metadados OIDC.
        servicos.AddHttpClient(ValidadorTokensExternos.NomeCliente)
            .ConfigureHttpClient(c =>
            {
                c.Timeout = TimeSpan.FromSeconds(10);
                c.MaxResponseContentBufferSize = 256 * 1024;
            })
            .RemoveAllLoggers();
        servicos.TryAddSingleton<ValidadorTokensExternos>();
        servicos.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, SiGestaoJsonContext.Default));
        servicos.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(1, ApiJsonContext.Default));
        servicos.AddOpenApi("v1", DocumentacaoOpenApi.Configurar);
        servicos.AddProblemDetails();
        servicos.AddRouting();
        servicos.AddAuthorization();
        servicos.AddPermissoes();
        servicos.AddScoped<AcessoActual>();

        // Decidido em tempo de execução, com a configuração viva: sem servidor SMTP a fábrica devolve o enviador indisponível e a distro pode registar o seu enviador.
        servicos.TryAddSingleton(sp => OpcoesEmail.Ler(sp.GetService<IConfiguration>()));
        servicos.TryAddSingleton(sp => OpcoesIdentidade.Ler(sp.GetService<IConfiguration>()));
        servicos.TryAddSingleton<IEnviadorEmail>(sp => sp.GetRequiredService<OpcoesEmail>() is { Servidor: not null } o ? new EnviadorEmailSmtp(o) : new EnviadorEmailIndisponivel());
        servicos.TryAddSingleton<FilaEmail>();
        servicos.AddHostedService<ServicoEnvioEmail>();
        servicos.AddSingleton<IAuthorizationMiddlewareResultHandler, ResultadoAutorizacao>();

        // Limites em memória, por instância; a chave é o IP (ou o /64), que a distro atrás de um proxy tem de resolver com UseForwardedHeaders.
        servicos.TryAddSingleton<LimitesPedidos>();
        servicos.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = (contexto, _) =>
            {
                var esperar = contexto.Lease.TryGetMetadata(MetadataName.RetryAfter, out var tempo) ? tempo : TimeSpan.FromMinutes(1);
                return new ValueTask(LimitesPedidos.Recusar(contexto.HttpContext, esperar).ExecuteAsync(contexto.HttpContext));
            };
            o.AddPolicy(LimitesPedidos.Publico, contexto => PorIp(contexto, 10));
            o.AddPolicy(LimitesPedidos.Autenticacao, contexto => PorIp(contexto, 60));
            o.AddPolicy(LimitesPedidos.Metodos, contexto => PorIp(contexto, 60));
        });

        // PostConfigure para ganhar ao valor do ambiente: o código gerado dos endpoints lança em vez de responder 400 sozinho.
        servicos.PostConfigure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
        return servicos;
    }

    /// <summary>Põe no pipeline, por ordem, a recusa do corpo ilegível, os limites de pedidos por IP, a autenticação, o tratamento do pedido (utilizador, empresa e exigências) e a autorização.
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
            // O UseForwardedHeaders da distro, se a houver, tem de vir antes: a chave é o IP do pedido.
            .UseRateLimiter()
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
        v1.MapChavesAcesso();
        v1.MapLoginsExternos();
        v1.MapEmpresas();
        v1.MapUtilizadores();
        v1.MapPerfis();
        v1.MapAcessos();
        v1.MapConvites();
        // Sem rota, o 404 vem do encaminhamento e o OpenAPI não mostra o registo; a opção lê-se no arranque (da configuração, se o host não chamou AddSiGestao).
        if ((rotas.ServiceProvider.GetService<OpcoesIdentidade>() ?? OpcoesIdentidade.Ler(rotas.ServiceProvider.GetService<IConfiguration>())).AutoRegisto)
        {
            v1.MapRegisto();
        }

        return v1;
    }

    private static RateLimitPartition<string> PorIp(HttpContext contexto, int limite) =>
        RateLimitPartition.GetFixedWindowLimiter(ChaveIp.De(contexto.Connection.RemoteIpAddress), _ => new FixedWindowRateLimiterOptions { PermitLimit = limite, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });

    private sealed class ExigeAutenticacao : IAuthorizationRequirementData
    {
        public static readonly ExigeAutenticacao Instancia = new();

        public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new DenyAnonymousAuthorizationRequirement()];
    }
}

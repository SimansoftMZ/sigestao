using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;

namespace Simansoft.SiGestao.Api;

/// <summary>Completa o documento OpenAPI com o que o pipeline do siGestão faz e os metadados dos endpoints não dizem.</summary>
internal static class DocumentacaoOpenApi
{
    private const string Bearer = "Bearer";
    private const string Problema = "application/problem+json";

    private static readonly Dictionary<string, string> Descricoes = new()
    {
        ["200"] = "Pedido concluído; o corpo traz o resultado.",
        ["201"] = "Recurso criado; o corpo traz o resultado.",
        ["202"] = "Pedido aceite; o email segue em segundo plano, sem corpo na resposta.",
        ["204"] = "Pedido concluído, sem corpo na resposta.",
        ["400"] = "O pedido está mal feito.",
        ["401"] = "Falta o token, a sessão terminou ou as credenciais estão erradas.",
        ["403"] = "Sem permissão para esta operação.",
        ["404"] = "O recurso pedido não existe.",
        ["409"] = "O pedido entra em conflito com o estado actual do recurso.",
        ["413"] = LimiteCorpo.Mensagem,
        ["415"] = "O corpo do pedido tem de ser application/json.",
        ["422"] = "O pedido está bem formado, mas os dados não são válidos.",
        ["429"] = "Demasiados pedidos; espere o tempo indicado em Retry-After.",
        ["500"] = "Erro interno do servidor.",
    };

    private const string Descricao503Email = "O envio de email não está disponível nesta instalação.";
    private const string Descricao503Fornecedor = "O fornecedor externo não respondeu; tente de novo dentro de momentos.";
    private const string Descricao503EmailOuFornecedor = "O envio de email não está disponível nesta instalação, ou o fornecedor externo não respondeu.";

    public static void Configurar(OpenApiOptions opcoes)
    {
        opcoes.AddDocumentTransformer((documento, _, _) =>
        {
            documento.Info.Title = "siGestão";
            documento.Info.Version = "v1";
            documento.Components ??= new OpenApiComponents();
            documento.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            documento.Components.SecuritySchemes[Bearer] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description = "Token opaco devolvido por entrar ou renovar.",
            };
            return Task.CompletedTask;
        });
        opcoes.AddOperationTransformer(TransformarOperacaoAsync);
    }

    private static async Task TransformarOperacaoAsync(OpenApiOperation operacao, OpenApiOperationTransformerContext contexto, CancellationToken ct)
    {
        var metadados = contexto.Description.ActionDescriptor.EndpointMetadata;
        var anonima = metadados.OfType<IAllowAnonymous>().Any();
        var dadosAutorizacao = metadados.OfType<IAuthorizeData>().ToList();
        var politicas = metadados.OfType<AuthorizationPolicy>().ToList();
        var protegida = !anonima
            && (dadosAutorizacao.Count > 0
                || politicas.Count > 0
                || metadados.OfType<IAuthorizationRequirementData>().Any()
                || contexto.ApplicationServices.GetService<IOptions<AuthorizationOptions>>()?.Value.FallbackPolicy is not null);
        // Sem política nem exigências, a autenticação é opcional: o middleware valida o token se vier.
        var opcional = !anonima && !protegida;
        // Uma política com esquemas e nenhum é o bearer não aceita o token do siGestão.
        var comBearer = true;
        if (protegida)
        {
            var provider = contexto.ApplicationServices.GetRequiredService<IAuthorizationPolicyProvider>();
            var efectiva = (dadosAutorizacao.Count > 0 || politicas.Count > 0)
                ? await AuthorizationPolicy.CombineAsync(provider, dadosAutorizacao, politicas)
                : null;
            efectiva ??= await provider.GetFallbackPolicyAsync();
            comBearer = efectiva is null || efectiva.AuthenticationSchemes.Count == 0
                || efectiva.AuthenticationSchemes.Contains(IdentityConstants.BearerScheme);
        }

        var exigencias = metadados.OfType<ExigenciaPedido>().ToList();
        var comEmpresa = exigencias.Any(e => e.Empresa || e.Permissao is not null);
        var comCorpo = operacao.RequestBody is not null;
        operacao.Responses ??= [];
        var causas400 = new List<string>();
        if (comEmpresa)
        {
            causas400.Add("o cabeçalho X-Empresa em falta ou inválido");
        }
        else if (!anonima)
        {
            causas400.Add("o cabeçalho X-Empresa inválido, quando enviado");
        }

        if (comCorpo)
        {
            causas400.Add("o corpo do pedido não se consegue ler ou falta algum campo");
        }

        var comEnvioEmail = metadados.OfType<ExigenciaEnvioEmail>().Any();
        var descricao503 = !comEnvioEmail ? Descricao503Fornecedor
            : metadados.OfType<CausaFornecedorExterno>().Any() ? Descricao503EmailOuFornecedor
            : Descricao503Email;
        var descricao400 = causas400.Count == 0 ? null : "O pedido está mal feito: " + string.Join("; ", causas400) + ".";

        // Os Produces/ProducesProblem dos endpoints trazem a frase inglesa do estado; troca-se por uma descrição própria.
        foreach (var (codigo, resposta) in operacao.Responses)
        {
            // A chave «default» (resposta sem estado) não é numérica e fica como está.
            if (resposta is OpenApiResponse r
                && int.TryParse(codigo, System.Globalization.CultureInfo.InvariantCulture, out var estado)
                && (string.IsNullOrWhiteSpace(r.Description) || r.Description == ReasonPhrases.GetReasonPhrase(estado))
                && (codigo == "400" && descricao400 is not null ? descricao400 : codigo == "503" ? descricao503 : Descricoes.GetValueOrDefault(codigo)) is { } texto)
            {
                r.Description = texto;
            }
        }

        if (opcional)
        {
            operacao.Security ??= [];
            operacao.Security.Add([]);
        }

        if (protegida && comBearer || opcional)
        {
            operacao.Security ??= [];
            operacao.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Bearer, contexto.Document)] = [] });
        }

        if (comEmpresa)
        {
            operacao.Parameters ??= [];
            var existente = operacao.Parameters.FirstOrDefault(p => p.In == ParameterLocation.Header && string.Equals(p.Name, "X-Empresa", StringComparison.OrdinalIgnoreCase));
            if (existente is OpenApiParameter declarado)
            {
                declarado.Required = true;
            }
            else
            {
                operacao.Parameters.Add(new OpenApiParameter
                {
                    Name = "X-Empresa",
                    In = ParameterLocation.Header,
                    Required = true,
                    Description = "Identificador da empresa em que o pedido se faz; o utilizador tem de ter acesso a ela.",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                });
            }
        }

        if (!anonima || comEmpresa)
        {
            await PorAsync(operacao, contexto, 400, descricao400 ?? Descricoes["400"], ct);
            await PorAsync(operacao, contexto, 401, opcional ? AutenticacaoEndpoints.MensagemRenovacao : "Falta o token ou a sessão terminou.", ct);
            await PorAsync(operacao, contexto, 403, "Sem acesso à empresa, sem a permissão exigida ou com a palavra-passe temporária por mudar"
                + (metadados.OfType<ExigenciaPedido>().Any(e => e.SessaoRecente) ? " ou sem sessão recente (entrou há mais de 10 minutos)." : "."), ct);
        }

        if (metadados.OfType<ExigenciaFormaEntrada>().Any())
        {
            await PorAsync(operacao, contexto, 404, ExigenciaFormaEntrada.Mensagem, ct);
        }

        if (comEnvioEmail)
        {
            await PorAsync(operacao, contexto, 503, descricao503, ct);
        }

        if (metadados.OfType<EnableRateLimitingAttribute>().Any())
        {
            await PorAsync(operacao, contexto, 429, Descricoes["429"], ct);
        }

        // Também na 429 declarada pelo endpoint (limite por utilizador).
        if (operacao.Responses.TryGetValue("429", out var resposta429) && resposta429 is OpenApiResponse r429)
        {
            r429.Headers ??= new Dictionary<string, IOpenApiHeader>();
            r429.Headers["Retry-After"] = new OpenApiHeader
            {
                Description = "Segundos até o pedido poder repetir-se.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.Integer },
            };
        }

        if (comCorpo)
        {
            await PorAsync(operacao, contexto, 400, descricao400!, ct);
            await PorAsync(operacao, contexto, 415, Descricoes["415"], ct);
            if (metadados.OfType<IRequestSizeLimitMetadata>().Any())
            {
                await PorAsync(operacao, contexto, 413, Descricoes["413"], ct);
            }
        }
    }

    private static async Task PorAsync(OpenApiOperation operacao, OpenApiOperationTransformerContext contexto, int estado, string descricao, CancellationToken ct)
    {
        var chave = estado.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (operacao.Responses!.ContainsKey(chave))
        {
            return;
        }

        var esquema = await contexto.GetOrCreateSchemaAsync(typeof(ProblemDetails), cancellationToken: ct);
        operacao.Responses[chave] = new OpenApiResponse
        {
            Description = descricao,
            Content = new Dictionary<string, IOpenApiMediaType> { [Problema] = new OpenApiMediaType { Schema = esquema } },
        };
    }
}

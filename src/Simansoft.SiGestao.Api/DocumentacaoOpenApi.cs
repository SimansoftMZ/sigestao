using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.OpenApi;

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
        ["401"] = "Falta o token, a sessão terminou ou as credenciais estão erradas.",
        ["409"] = "A conta foi alterada entretanto; tente de novo.",
    };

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
        var anonimo = metadados.OfType<IAllowAnonymous>().Any();
        var exigencias = metadados.OfType<ExigenciaPedido>().ToList();
        var comEmpresa = exigencias.Any(e => e.Empresa || e.Permissao is not null);
        var comCorpo = operacao.RequestBody is not null;
        operacao.Responses ??= [];

        // Os Produces/ProducesProblem dos endpoints trazem a frase inglesa do estado; troca-se por uma descrição própria.
        foreach (var (codigo, resposta) in operacao.Responses)
        {
            // A chave «default» (resposta sem estado) não é numérica e fica como está.
            if (resposta is OpenApiResponse r
                && int.TryParse(codigo, System.Globalization.CultureInfo.InvariantCulture, out var estado)
                && (r.Description is null || r.Description == ReasonPhrases.GetReasonPhrase(estado))
                && Descricoes.TryGetValue(codigo, out var texto))
            {
                r.Description = texto;
            }
        }

        if (!anonimo)
        {
            operacao.Security ??= [];
            operacao.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Bearer, contexto.Document)] = [] });
        }

        if (comEmpresa)
        {
            operacao.Parameters ??= [];
            operacao.Parameters.Add(new OpenApiParameter
            {
                Name = "X-Empresa",
                In = ParameterLocation.Header,
                Required = true,
                Description = "Identificador da empresa em que o pedido se faz; o utilizador tem de ter acesso a ela.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
            });
        }

        if (!anonimo)
        {
            await PorAsync(operacao, contexto, 400, "O pedido está mal feito, por exemplo o cabeçalho X-Empresa em falta ou inválido.", ct);
            await PorAsync(operacao, contexto, 401, "Falta o token ou a sessão terminou.", ct);
            await PorAsync(operacao, contexto, 403, "Sem acesso à empresa, sem a permissão exigida ou com a palavra-passe temporária por mudar.", ct);
        }

        if (comCorpo)
        {
            await PorAsync(operacao, contexto, 400, "O corpo do pedido não se consegue ler ou falta algum campo.", ct);
            await PorAsync(operacao, contexto, 415, "O corpo do pedido tem de ser application/json.", ct);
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

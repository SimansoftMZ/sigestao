using System.Globalization;

using Microsoft.Extensions.Configuration;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Opções <c>Identidade:*</c>: o auto-registo (desligado por omissão) e o limite de registos concluídos por IP e por dia.</summary>
internal sealed record OpcoesIdentidade(bool AutoRegisto = false, int RegistosPorIpPorDia = 5)
{
    // Lido à mão, sem binder (AOT).
    public static OpcoesIdentidade Ler(IConfiguration? configuracao)
    {
        string? Valor(string chave) => configuracao?[chave] is { } v && !string.IsNullOrWhiteSpace(v) ? v : null;

        var autoRegisto = false;
        if (Valor("Identidade:AutoRegisto") is { } texto && !bool.TryParse(texto, out autoRegisto))
        {
            throw new InvalidOperationException("O valor de Identidade:AutoRegisto tem de ser true ou false.");
        }

        var limite = 5;
        if (Valor("Identidade:RegistosPorIpPorDia") is { } limiteTexto
            && (!int.TryParse(limiteTexto, NumberStyles.None, CultureInfo.InvariantCulture, out limite) || limite < 1))
        {
            throw new InvalidOperationException("O valor de Identidade:RegistosPorIpPorDia tem de ser um número inteiro maior que zero.");
        }

        return new OpcoesIdentidade(autoRegisto, limite);
    }
}

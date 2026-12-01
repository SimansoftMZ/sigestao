using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Converte datas: só aceita UTC na escrita (truncada ao microssegundo) e devolve sempre UTC na leitura.</summary>
[CLSCompliant(false)]
public sealed class UtcConverter : ValueConverter<DateTime, DateTime>
{
    /// <summary>Cria o conversor.</summary>
    public UtcConverter()
        : base(v => ParaBase(v), v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }

    private static DateTime ParaBase(DateTime valor) =>
        valor.Kind == DateTimeKind.Utc
            ? valor.AddTicks(-(valor.Ticks % 10))
            : throw new ArgumentException("A data deve estar em UTC.", nameof(valor));
}

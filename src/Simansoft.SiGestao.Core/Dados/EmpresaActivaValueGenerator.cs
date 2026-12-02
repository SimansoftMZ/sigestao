using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>
/// Dá ao <c>EmpresaId</c> de uma entidade nova a empresa activa, quando o EF gera as chaves e antes de ligar as navegações.
/// Sem ele, o EF daria um valor temporário (o <c>EmpresaId</c> é parte da chave alternativa, ADR 0025) e copiá-lo-ia
/// para uma entidade já gravada que passasse a referir a nova, o que a chave alternativa dela recusa.
/// </summary>
internal sealed class EmpresaActivaValueGenerator : ValueGenerator<Guid>
{
    public static readonly EmpresaActivaValueGenerator Instancia = new();

    public override bool GeneratesTemporaryValues => false;

    // Estável: sem isto, o EF marca o EmpresaId como desconhecido, por ser também chave estrangeira para Empresa.
    public override bool GeneratesStableValues => true;

    public override Guid Next(EntityEntry entry) => (entry.Context as SiGestaoDbContext)?.EmpresaActualId ?? Guid.Empty;
}

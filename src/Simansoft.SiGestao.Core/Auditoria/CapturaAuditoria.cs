using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Core.Auditoria;

/// <summary>Acrescenta ao contexto um <see cref="RegistoAuditoria"/> por entidade auditada criada, alterada ou eliminada.</summary>
internal static class CapturaAuditoria
{
    public static void Registar(DbContext contexto, ContextoAuditoria auditoria, IReadOnlyList<EntityEntry<Entidade>> entradas)
    {
        var momento = Momento(contexto, auditoria);
        foreach (var entrada in entradas)
        {
            var accao = entrada.State switch
            {
                EntityState.Added => "Criacao",
                EntityState.Modified => "Alteracao",
                EntityState.Deleted => "Eliminacao",
                _ => null,
            };

            // A marca no tipo é a que exclui os próprios registos de auditoria.
            if (accao is null
                || entrada.Metadata.EstaForaDaAuditoria()
                || EscritorDados.Escrever(entrada) is not { } dados)
            {
                continue;
            }

            Guid? empresaId = entrada.Entity switch
            {
                EntidadeDeEmpresa deEmpresa => deEmpresa.EmpresaId,
                Empresa empresa => empresa.Id,
                _ => null,
            };
            var registo = contexto.Add(new RegistoAuditoria(
                auditoria, momento, accao, dados, empresaId, Afectado(entrada), entrada.Metadata.GetTableName(), entrada.Entity.Id));

            // Entra depois do ciclo que preenche a versão.
            registo.Property(r => r.Versao).CurrentValue = 1;
        }
    }

    /// <summary>O <c>Momento</c> de um registo novo: o de um que esteja por gravar, para os da mesma gravação terem o mesmo, ou o do relógio.</summary>
    public static DateTime Momento(DbContext contexto, ContextoAuditoria auditoria) =>
        contexto.ChangeTracker.Entries<RegistoAuditoria>().FirstOrDefault(e => e.State == EntityState.Added)?.Entity.Momento
        ?? auditoria.Relogio.GetUtcNow().UtcDateTime;

    private static Guid? Afectado(EntityEntry<Entidade> entrada)
    {
        if (entrada.Entity is Utilizador utilizador)
        {
            return utilizador.Id;
        }

        var propriedade = entrada.Properties
            .FirstOrDefault(p => p.Metadata.FindAnnotation(ModeloExtensions.AnotacaoAfectaUtilizador) is not null);
        return propriedade is null
            ? null
            : (Guid?)(entrada.State == EntityState.Deleted ? propriedade.OriginalValue : propriedade.CurrentValue);
    }
}

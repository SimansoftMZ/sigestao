using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Faz o <c>SaveChanges</c> falhar com uma <see cref="DbUpdateException"/> quando há uma entidade do tipo armado por gravar (<c>Added</c>).</summary>
public sealed class FalhaGravacao : SaveChangesInterceptor
{
    private volatile Type? _tipo;

    /// <summary>Passa a falhar quando houver um <typeparamref name="T"/> adicionado.</summary>
    public void Armar<T>() => _tipo = typeof(T);

    /// <summary>Deixa de falhar.</summary>
    public void Desarmar() => _tipo = null;

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var tipo = _tipo;
        if (tipo is not null && eventData.Context!.ChangeTracker.Entries().Any(e => e.State == EntityState.Added && tipo.IsInstanceOfType(e.Entity)))
        {
            throw new DbUpdateException("Falha de gravação simulada pelo teste.");
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

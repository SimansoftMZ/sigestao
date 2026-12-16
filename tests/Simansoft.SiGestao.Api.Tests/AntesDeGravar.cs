using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Corre uma acção uma só vez, mesmo antes de o <c>SaveChanges</c> gravar, quando há uma entidade do tipo armado no estado indicado. A acção pode gravar um rival por outra ligação ou lançar uma excepção.</summary>
public sealed class AntesDeGravar : SaveChangesInterceptor
{
    private Func<DbContext, Task>? _accao;
    private volatile Type? _tipo;
    private volatile int _estado;

    /// <summary>Arma a acção para a próxima gravação com um <typeparamref name="T"/> no <paramref name="estado"/>.</summary>
    public void Armar<T>(EntityState estado, Func<DbContext, Task> accao)
    {
        _accao = accao;
        _estado = (int)estado;
        _tipo = typeof(T);
    }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var tipo = _tipo;
        if (tipo is not null && eventData.Context!.ChangeTracker.Entries().Any(e => (int)e.State == _estado && tipo.IsInstanceOfType(e.Entity)))
        {
            // Desarma antes de correr: a acção grava por outro contexto, que passa por este interceptor.
            _tipo = null;
            await _accao!(eventData.Context);
        }

        return result;
    }
}

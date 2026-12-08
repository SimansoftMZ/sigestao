using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Core.Numeracao;

/// <summary>Atribui o número seguinte de uma série, dentro da transacção do chamador.</summary>
public sealed class Numerador
{
    private readonly TimeProvider _relogio;

    /// <summary>Cria o numerador.</summary>
    /// <param name="relogio">Relógio para o dia actual da empresa.</param>
    public Numerador(TimeProvider relogio)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        _relogio = relogio;
    }

    /// <summary>Atribui o número seguinte da série, bloqueando-a até ao fim da transacção.</summary>
    /// <remarks>
    /// O numerador conta com o isolamento por omissão, READ COMMITTED (incluindo a variante por versões, RCSI).
    /// Com isolamento mais alto, o SGBD recusa a segunda transacção com erro de serialização ou impasse, em vez de repetir o número.
    /// Depois de qualquer excepção deste método, o chamador desfaz a transacção e, se quiser repetir, abre outra.
    /// </remarks>
    /// <param name="contexto">Contexto com transacção activa e sem alterações pendentes.</param>
    /// <param name="serieId">Identificador da série, na empresa activa.</param>
    /// <param name="data">Data do documento.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O número atribuído; só fica definitivo quando o chamador confirmar a transacção.</returns>
    /// <exception cref="InvalidOperationException">Não há transacção, há alterações pendentes, não há empresa activa ou a série esgotou os números do ano.</exception>
    /// <exception cref="ArgumentException">A série não existe ou a data é inválida.</exception>
    [CLSCompliant(false)]
    public async Task<NumeroDocumento> NumerarAsync(SiGestaoDbContext contexto, Guid serieId, DateOnly data, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        if (contexto.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Numerar exige uma transacção activa.");
        }

        contexto.ChangeTracker.DetectChanges();
        if (contexto.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Numerar exige um contexto sem alterações pendentes: numere antes de adicionar o documento.");
        }

        var empresaId = contexto.EmpresaActualId
            ?? throw new InvalidOperationException("Não há empresa activa para numerar.");

        // Passo 1: a data não pode ser posterior ao dia local da empresa. Recusa-se antes do bloqueio, para as outras transacções não esperarem.
        var empresa = await contexto.Set<Empresa>().AsNoTracking()
            .SingleAsync(e => e.Id == empresaId, ct)
            .ConfigureAwait(false);
        if (data > empresa.Hoje(_relogio))
        {
            throw new ArgumentException("A data do documento não pode ser posterior ao dia actual da empresa.", nameof(data));
        }

        // Passo 2: bloqueia a série.
        var linhas = await contexto.Set<Serie>()
            .Where(s => s.Id == serieId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Versao, x => x.Versao + 1), ct)
            .ConfigureAwait(false);
        if (linhas == 0)
        {
            throw new ArgumentException("A série não existe na empresa activa.", nameof(serieId));
        }

        var serie = await contexto.Set<Serie>().AsNoTracking()
            .SingleAsync(s => s.Id == serieId, ct)
            .ConfigureAwait(false);

        // Passo 3: avança ou cria o contador do ano.
        foreach (var entrada in contexto.ChangeTracker.Entries<ContadorSerie>().Where(e => e.Entity.SerieId == serieId).ToList())
        {
            entrada.State = EntityState.Detached;
        }

        var contador = await contexto.Set<ContadorSerie>().AsTracking()
            .SingleOrDefaultAsync(c => c.SerieId == serieId && c.Ano == data.Year, ct)
            .ConfigureAwait(false);
        if (contador is null)
        {
            // Os anos anteriores ao primeiro contador podem ter números do software anterior, com ou sem continuação.
            var primeiroAno = await contexto.Set<ContadorSerie>()
                .Where(c => c.SerieId == serieId)
                .MinAsync(c => (int?)c.Ano, ct)
                .ConfigureAwait(false);
            if (data.Year < primeiroAno)
            {
                throw new ArgumentException("A data do documento não pode ser de um ano anterior ao do primeiro contador da série.", nameof(data));
            }

            contador = new ContadorSerie(serieId, data.Year, 1, data);
            contexto.Add(contador);
        }
        else if (data < contador.UltimaData)
        {
            contexto.Entry(contador).State = EntityState.Detached;
            throw new ArgumentException("A data do documento não pode ser anterior à do último documento da série.", nameof(data));
        }
        else if (contador.UltimoNumero == int.MaxValue)
        {
            contexto.Entry(contador).State = EntityState.Detached;
            throw new InvalidOperationException("A série esgotou os números do ano do documento.");
        }
        else
        {
            contador.UltimoNumero += 1;
            contador.UltimaData = data;
        }

        // Passo 4: grava; se falhar, larga o contador.
        try
        {
            await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            contexto.Entry(contador).State = EntityState.Detached;
            throw;
        }

        return new NumeroDocumento(serie.TipoDocumento, serie.Codigo, data.Year, contador.UltimoNumero);
    }
}

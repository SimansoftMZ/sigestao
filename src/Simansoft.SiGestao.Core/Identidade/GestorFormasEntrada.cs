using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Conta as formas de entrar de um utilizador e recusa retirar a última.</summary>
/// <remarks>Corre na transacção do chamador, com a ordem do <see cref="GestorAcessos"/>: bloquear, ler, contar, gravar.</remarks>
internal static class GestorFormasEntrada
{
    internal const string MensagemUltimaFormaEntrada = "A conta tem de ficar com pelo menos uma forma de entrar.";

    /// <summary>Bloqueia o utilizador, relê-o e recusa se tiver uma forma de entrar ou menos; a forma a retirar conta sempre.</summary>
    /// <param name="contexto">Contexto com transacção activa e sem alterações pendentes.</param>
    /// <param name="utilizadorId">Utilizador.</param>
    /// <param name="chavesAcessoActivas">Se as chaves de acesso estão ligadas na instalação.</param>
    /// <param name="fornecedoresActivos">Fornecedores externos ligados na instalação.</param>
    /// <param name="ct">Token de cancelamento.</param>
    /// <returns>O utilizador relido (com seguimento), que o chamador altera e grava.</returns>
    /// <exception cref="InvalidOperationException">O contexto é inválido ou a conta não fica com outra forma de entrar.</exception>
    /// <exception cref="ArgumentException">O utilizador não existe.</exception>
    internal static async Task<Utilizador> BloquearParaRetirarAsync(SiGestaoDbContext contexto, Guid utilizadorId, bool chavesAcessoActivas, IReadOnlyCollection<string> fornecedoresActivos, CancellationToken ct)
    {
        GestorAcessos.ValidarContexto(contexto, false, nameof(GestorFormasEntrada));
        ArgumentNullException.ThrowIfNull(fornecedoresActivos);

        var linhas = await contexto.Set<Utilizador>()
            .Where(u => u.Id == utilizadorId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Versao, x => x.Versao + 1), ct)
            .ConfigureAwait(false);
        if (linhas == 0)
        {
            throw new ArgumentException("O utilizador não existe.", nameof(utilizadorId));
        }

        GestorAcessos.Largar<Utilizador>(contexto, utilizadorId);
        var utilizador = await contexto.Set<Utilizador>().AsTracking()
            .SingleOrDefaultAsync(u => u.Id == utilizadorId, ct)
            .ConfigureAwait(false)
            ?? throw new ArgumentException("O utilizador não existe.", nameof(utilizadorId));
        try
        {
            var formas = utilizador.HashPalavraPasse is null ? 0 : 1;
            if (chavesAcessoActivas)
            {
                formas += await contexto.Set<ChaveAcesso>().AsNoTracking().CountAsync(c => c.UtilizadorId == utilizadorId, ct).ConfigureAwait(false);
            }

            // Poucas linhas: filtra-se em memória, sem Contains sobre coleção parametrizada.
            var fornecedores = await contexto.Set<LoginExterno>().AsNoTracking()
                .Where(l => l.UtilizadorId == utilizadorId && l.RemovidoEm == null)
                .Select(l => l.Fornecedor)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            formas += fornecedores.Count(f => fornecedoresActivos.Contains(f));

            if (formas <= 1)
            {
                throw new InvalidOperationException(MensagemUltimaFormaEntrada);
            }
        }
        catch
        {
            contexto.Entry(utilizador).State = EntityState.Detached;
            throw;
        }

        return utilizador;
    }
}

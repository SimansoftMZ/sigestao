using Microsoft.Extensions.Logging;

namespace Simansoft.SiGestao.Api.Limites;

/// <summary>Contador de eventos por chave numa janela deslizante, com reserva: quem vai verificar reserva um lugar, conta-o se falhar e devolve-o caso contrário.</summary>
internal sealed partial class ContadorReservas(string nome, int limite, TimeSpan janela, TimeProvider relogio, ILogger logger, int tecto = 100_000)
{
    // ponytail: bloqueio único e varrimento O(n) só no tecto; bloqueio por chave se o perfil o pedir.
    private readonly Lock _bloqueio = new();
    private readonly Dictionary<string, Entrada> _chaves = [];

    /// <summary>Número de chaves guardadas.</summary>
    public int Chaves
    {
        get
        {
            lock (_bloqueio)
            {
                return _chaves.Count;
            }
        }
    }

    /// <summary>Reserva um lugar.</summary>
    /// <param name="chave">Chave do contador.</param>
    /// <param name="esperar">Se recusada, o tempo até haver lugar.</param>
    /// <returns>A reserva, ou nulo se o limite está cheio.</returns>
    public Reserva? Reservar(string chave, out TimeSpan esperar)
    {
        lock (_bloqueio)
        {
            var agora = relogio.GetUtcNow();
            if (_chaves.TryGetValue(chave, out var entrada))
            {
                Purgar(entrada, agora);
            }
            else
            {
                if (_chaves.Count >= tecto)
                {
                    Libertar(agora);
                }

                entrada = new Entrada();
            }

            if (entrada.Horas.Count + entrada.EmCurso >= limite)
            {
                esperar = entrada.Horas.Count > 0 ? entrada.Horas.Peek() + janela - agora : TimeSpan.FromSeconds(1);
                return null;
            }

            entrada.EmCurso++;
            _chaves[chave] = entrada;
            esperar = TimeSpan.Zero;
            return new Reserva(this, chave, entrada);
        }
    }

    private void Purgar(Entrada entrada, DateTimeOffset agora)
    {
        while (entrada.Horas.Count > 0 && entrada.Horas.Peek() + janela <= agora)
        {
            entrada.Horas.Dequeue();
        }
    }

    // Chamado com o bloqueio: apaga as chaves vazias e, se não chegar, as 10 % mais antigas sem reservas em curso.
    private void Libertar(DateTimeOffset agora)
    {
        foreach (var (chave, entrada) in _chaves.ToList())
        {
            Purgar(entrada, agora);
            if (entrada.Horas.Count == 0 && entrada.EmCurso == 0)
            {
                _chaves.Remove(chave);
            }
        }

        if (_chaves.Count >= tecto)
        {
            foreach (var chave in _chaves.Where(c => c.Value.EmCurso == 0).OrderBy(c => c.Value.Horas.Count > 0 ? c.Value.Horas.Last() : DateTimeOffset.MinValue).Take(Math.Max(1, tecto / 10)).Select(c => c.Key).ToList())
            {
                _chaves.Remove(chave);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Limite {Nome} atingido para a chave {Chave}.")]
    private partial void AvisarLimite(string nome, string chave);

    internal sealed class Entrada
    {
        public Queue<DateTimeOffset> Horas { get; } = new();

        public int EmCurso { get; set; }
    }

    private void Contar(Reserva reserva)
    {
        bool cheio;
        lock (_bloqueio)
        {
            if (!reserva.Resolver())
            {
                return;
            }

            reserva.Entrada.EmCurso--;
            reserva.Entrada.Horas.Enqueue(relogio.GetUtcNow());
            cheio = reserva.Entrada.Horas.Count == limite;
        }

        if (cheio)
        {
            AvisarLimite(nome, reserva.Chave);
        }
    }

    private void Devolver(Reserva reserva)
    {
        lock (_bloqueio)
        {
            if (!reserva.Resolver())
            {
                return;
            }

            reserva.Entrada.EmCurso--;
            Purgar(reserva.Entrada, relogio.GetUtcNow());
            // Tolera a chave já descartada ou substituída.
            if (reserva.Entrada.Horas.Count == 0 && reserva.Entrada.EmCurso == 0
                && _chaves.TryGetValue(reserva.Chave, out var actual) && ReferenceEquals(actual, reserva.Entrada))
            {
                _chaves.Remove(reserva.Chave);
            }
        }
    }

    /// <summary>Lugar reservado; <see cref="Contar"/> passa-o a evento e <see cref="Dispose"/> devolve-o se não foi contado.</summary>
    internal sealed class Reserva(ContadorReservas contador, string chave, Entrada entrada) : IDisposable
    {
        private bool _resolvida;

        internal string Chave => chave;

        internal Entrada Entrada => entrada;

        /// <summary>Regista o evento (uma só vez).</summary>
        public void Contar() => contador.Contar(this);

        /// <summary>Devolve o lugar, se não foi contado.</summary>
        public void Dispose() => contador.Devolver(this);

        // Chamado com o bloqueio do contador: true só à primeira.
        internal bool Resolver()
        {
            var primeira = !_resolvida;
            _resolvida = true;
            return primeira;
        }
    }
}

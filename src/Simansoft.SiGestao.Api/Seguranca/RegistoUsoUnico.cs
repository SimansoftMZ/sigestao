using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Valores de uso único até uma data (estado do registo de chaves de acesso, nonces): guarda o hash, não o valor. Em memória, por instância.</summary>
internal sealed partial class RegistoUsoUnico(TimeProvider relogio, ILogger<RegistoUsoUnico> logger, int tecto = 100_000)
{
    /// <summary>Prefixo do estado do registo de chaves de acesso.</summary>
    internal const string PrefixoRegistoChaveAcesso = "chave-acesso-registo:";

    /// <summary>Prefixo do estado da entrada com chave de acesso.</summary>
    internal const string PrefixoEntradaChaveAcesso = "chave-acesso-entrada:";

    /// <summary>Prefixo dos nonces da validação de tokens de fornecedores externos.</summary>
    internal const string PrefixoNonceExterno = "nonce-externo:";

    // ponytail: bloqueio único e varrimento O(n) só no tecto; partilhar entre instâncias se for preciso escalar.
    private readonly Lock _bloqueio = new();
    private readonly Dictionary<string, DateTimeOffset> _usados = [];

    /// <summary>Número de valores guardados.</summary>
    public int Entradas
    {
        get
        {
            lock (_bloqueio)
            {
                return _usados.Count;
            }
        }
    }

    /// <summary>Marca o valor como usado até <paramref name="validoAte"/>.</summary>
    /// <param name="prefixo">Uso do valor; o mesmo valor com outro prefixo é outro.</param>
    /// <param name="valor">Valor a usar uma só vez.</param>
    /// <param name="validoAte">Instante a partir do qual o valor já não precisa de se lembrar.</param>
    /// <returns>Falso se já foi usado ou se o registo está cheio de entradas válidas (falha fechada).</returns>
    public bool TentarUsar(string prefixo, string valor, DateTimeOffset validoAte)
    {
        var chave = prefixo + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(valor)));
        var agora = relogio.GetUtcNow();
        lock (_bloqueio)
        {
            if (_usados.TryGetValue(chave, out var ate) && ate > agora)
            {
                return false;
            }

            if (_usados.Count >= tecto)
            {
                foreach (var expirada in _usados.Where(e => e.Value <= agora).Select(e => e.Key).ToList())
                {
                    _usados.Remove(expirada);
                }

                if (_usados.Count >= tecto)
                {
                    AvisarCheio(prefixo, tecto);
                    return false;
                }
            }

            _usados[chave] = validoAte;
            return true;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "O registo de valores de uso único ({Prefixo}) está cheio com {Tecto} entradas válidas: pedidos recusados.")]
    private partial void AvisarCheio(string prefixo, int tecto);
}

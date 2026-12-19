using System.Text;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Associação de um utilizador a uma conta de um fornecedor externo de identidade.</summary>
public sealed class LoginExterno : Entidade
{
    internal static readonly string[] Fornecedores = ["Microsoft", "Google", "Apple", "Facebook"];

    private static readonly UTF8Encoding Utf8Estrito = new(false, throwOnInvalidBytes: true);

    internal LoginExterno(Guid utilizadorId, string fornecedor, string chaveFornecedor, string? email, DateTime criadoEm)
    {
        if (utilizadorId == Guid.Empty)
        {
            throw new ArgumentException("O utilizador do login externo é obrigatório.", nameof(utilizadorId));
        }

        ValidarFornecedor(fornecedor);

        if (email is { Length: 0 or > 256 } || (email is not null && email.Contains('\0')))
        {
            throw new ArgumentException("O email, se existir, tem entre 1 e 256 caracteres e não pode ter U+0000.", nameof(email));
        }

        UtilizadorId = utilizadorId;
        Fornecedor = fornecedor;
        ChaveFornecedor = Codificar(chaveFornecedor, nameof(chaveFornecedor));
        Email = email;
        CriadoEm = criadoEm;
    }

    // Usado pelo EF Core para materializar sem validar.
    private LoginExterno()
    {
        Fornecedor = string.Empty;
        ChaveFornecedor = [];
    }

    /// <summary>Utilizador associado.</summary>
    public Guid UtilizadorId { get; private set; }

    /// <summary>Fornecedor (Microsoft, Google, Apple ou Facebook).</summary>
    public string Fornecedor { get; private set; }

    /// <summary>Identificador da conta no fornecedor, em UTF-8 (1 a 1024 bytes).</summary>
    public byte[] ChaveFornecedor { get; private set; }

    /// <summary>Email dado pelo fornecedor, tal como veio.</summary>
    public string? Email { get; private set; }

    /// <summary>Instante UTC da associação.</summary>
    public DateTime CriadoEm { get; private set; }

    /// <summary>Instante UTC da última utilização, se houve.</summary>
    public DateTime? UltimaUtilizacaoEm { get; internal set; }

    /// <summary>Instante UTC da remoção; nulo se está activo.</summary>
    public DateTime? RemovidoEm { get; private set; }

    /// <summary>Marca a associação como removida.</summary>
    /// <exception cref="InvalidOperationException">Já está removida.</exception>
    internal void Remover(DateTime momento)
    {
        if (RemovidoEm is not null)
        {
            throw new InvalidOperationException("O login externo já foi removido.");
        }

        RemovidoEm = momento;
    }

    /// <summary>Volta a activar uma associação removida, para o utilizador indicado.</summary>
    /// <exception cref="InvalidOperationException">Não está removida.</exception>
    internal void Reactivar(Guid utilizadorId, DateTime momento)
    {
        if (utilizadorId == Guid.Empty)
        {
            throw new ArgumentException("O utilizador do login externo é obrigatório.", nameof(utilizadorId));
        }

        if (RemovidoEm is null)
        {
            throw new InvalidOperationException("O login externo não foi removido.");
        }

        UtilizadorId = utilizadorId;
        RemovidoEm = null;
        CriadoEm = momento;
        UltimaUtilizacaoEm = null;
    }

    /// <summary>Filtra pelo par fornecedor e chave (inclui removidos), comparando também o comprimento.</summary>
    internal static IQueryable<LoginExterno> ProcurarPorChave(IQueryable<LoginExterno> fonte, string fornecedor, string chaveFornecedor)
    {
        ArgumentNullException.ThrowIfNull(fonte);
        ValidarFornecedor(fornecedor);
        var bytes = Codificar(chaveFornecedor, nameof(chaveFornecedor));
        var comprimento = bytes.Length;
        return fonte.Where(l => l.Fornecedor == fornecedor && l.ChaveFornecedor == bytes && l.ChaveFornecedor.Length == comprimento);
    }

    private static void ValidarFornecedor(string fornecedor)
    {
        if (!Array.Exists(Fornecedores, f => string.Equals(f, fornecedor, StringComparison.Ordinal)))
        {
            throw new ArgumentException("O fornecedor não é suportado.", nameof(fornecedor));
        }
    }

    private static byte[] Codificar(string chave, string parametro)
    {
        if (string.IsNullOrEmpty(chave) || chave.Contains('\0'))
        {
            throw new ArgumentException("A chave do fornecedor é obrigatória e não pode ter U+0000.", parametro);
        }

        byte[] bytes;
        try
        {
            bytes = Utf8Estrito.GetBytes(chave);
        }
        catch (EncoderFallbackException)
        {
            throw new ArgumentException("A chave do fornecedor não é texto Unicode válido.", parametro);
        }

        return bytes.Length > 1024
            ? throw new ArgumentException("A chave do fornecedor tem no máximo 1024 bytes em UTF-8.", parametro)
            : bytes;
    }
}

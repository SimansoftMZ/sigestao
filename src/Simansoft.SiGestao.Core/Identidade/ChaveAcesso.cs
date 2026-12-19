using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Chave de acesso (passkey) registada por um utilizador.</summary>
public sealed class ChaveAcesso : Entidade
{
    private string _nome;

    internal ChaveAcesso(
        Guid utilizadorId,
        byte[] credencialId,
        byte[] chavePublica,
        long contador,
        string? transportes,
        byte[] aaguid,
        bool elegivelCopia,
        bool comCopia,
        bool utilizadorVerificado,
        byte[] objectoAtestacao,
        byte[] clientDataJson,
        string nome,
        DateTime criadaEm)
    {
        if (utilizadorId == Guid.Empty)
        {
            throw new ArgumentException("O utilizador da chave de acesso é obrigatório.", nameof(utilizadorId));
        }

        if (credencialId is null || credencialId.Length is 0 or > 1024)
        {
            throw new ArgumentException("O identificador da credencial deve ter entre 1 e 1024 bytes.", nameof(credencialId));
        }

        NaoVazio(chavePublica, nameof(chavePublica));
        NaoVazio(objectoAtestacao, nameof(objectoAtestacao));
        NaoVazio(clientDataJson, nameof(clientDataJson));
        if (contador is < 0 or > uint.MaxValue)
        {
            throw new ArgumentException("O contador deve estar entre 0 e 4294967295.", nameof(contador));
        }

        if (transportes is { Length: 0 or > 200 } || (transportes is not null && transportes.Contains('\0', StringComparison.Ordinal)))
        {
            throw new ArgumentException("Os transportes, se existirem, têm entre 1 e 200 caracteres, sem U+0000.", nameof(transportes));
        }

        if (aaguid is null || aaguid.Length != 16)
        {
            throw new ArgumentException("O AAGUID deve ter 16 bytes.", nameof(aaguid));
        }

        ValidarNome(nome);
        UtilizadorId = utilizadorId;
        CredencialId = [.. credencialId];
        ChavePublica = [.. chavePublica];
        Contador = contador;
        Transportes = transportes;
        Aaguid = [.. aaguid];
        ElegivelCopia = elegivelCopia;
        ComCopia = comCopia;
        UtilizadorVerificado = utilizadorVerificado;
        ObjectoAtestacao = [.. objectoAtestacao];
        ClientDataJson = [.. clientDataJson];
        _nome = nome;
        CriadaEm = criadaEm;
    }

    // Usado pelo EF Core para materializar sem validar.
    private ChaveAcesso()
    {
        CredencialId = [];
        ChavePublica = [];
        Aaguid = [];
        ObjectoAtestacao = [];
        ClientDataJson = [];
        _nome = string.Empty;
    }

    /// <summary>Utilizador dono da chave.</summary>
    public Guid UtilizadorId { get; private set; }

    /// <summary>Identificador da credencial (1 a 1024 bytes).</summary>
    public byte[] CredencialId { get; private set; }

    /// <summary>Chave pública da credencial.</summary>
    public byte[] ChavePublica { get; private set; }

    /// <summary>Contador de assinaturas (0 a uint.MaxValue).</summary>
    public long Contador { get; internal set; }

    /// <summary>Transportes separados por vírgulas; nulo se não há.</summary>
    public string? Transportes { get; private set; }

    /// <summary>AAGUID do autenticador (16 bytes).</summary>
    public byte[] Aaguid { get; private set; }

    /// <summary>Indica se a credencial pode ser copiada (sincronizável).</summary>
    public bool ElegivelCopia { get; private set; }

    /// <summary>Indica se a credencial tem cópia.</summary>
    public bool ComCopia { get; internal set; }

    /// <summary>Indica se o utilizador foi verificado no último uso.</summary>
    public bool UtilizadorVerificado { get; internal set; }

    /// <summary>Objecto de atestação do registo.</summary>
    public byte[] ObjectoAtestacao { get; private set; }

    /// <summary>ClientDataJSON do registo.</summary>
    public byte[] ClientDataJson { get; private set; }

    /// <summary>Nome dado à chave (1 a 100 caracteres, sem espaços nas pontas).</summary>
    /// <exception cref="ArgumentException">O nome é inválido.</exception>
    public string Nome
    {
        get => _nome;
        internal set
        {
            ValidarNome(value);
            _nome = value;
        }
    }

    /// <summary>Instante UTC do registo.</summary>
    public DateTime CriadaEm { get; private set; }

    /// <summary>Instante UTC da última utilização, se houve.</summary>
    public DateTime? UltimaUtilizacaoEm { get; internal set; }

    /// <summary>Filtra pela credencial, comparando também o comprimento (a comparação de <c>byte[]</c> pode ignorar zeros à direita).</summary>
    internal static IQueryable<ChaveAcesso> ProcurarPorCredencial(IQueryable<ChaveAcesso> fonte, byte[] credencialId)
    {
        ArgumentNullException.ThrowIfNull(fonte);
        ArgumentNullException.ThrowIfNull(credencialId);
        var comprimento = credencialId.Length;
        return fonte.Where(c => c.CredencialId == credencialId && c.CredencialId.Length == comprimento);
    }

    private static void NaoVazio(byte[] valor, string parametro)
    {
        if (valor is null || valor.Length == 0)
        {
            throw new ArgumentException("O valor é obrigatório.", parametro);
        }
    }

    private static void ValidarNome(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 100 || nome.Contains('\0') || char.IsWhiteSpace(nome[0]) || char.IsWhiteSpace(nome[^1]))
        {
            throw new ArgumentException("O nome da chave deve ter entre 1 e 100 caracteres, sem espaços no início nem no fim.", nameof(nome));
        }
    }
}

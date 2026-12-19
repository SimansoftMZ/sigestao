using System.Buffers.Binary;
using System.Buffers.Text;
using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Text.Json;

namespace Simansoft.SiGestao.Testing.Passkeys;

/// <summary>
/// Autenticador de passkeys em software (ES256, atestação <c>none</c>) que produz credenciais e asserções
/// aceites pelo <c>PasskeyHandler</c> do ASP.NET Core Identity. Só para testes; uma instância por credencial.
/// Não é seguro entre threads.
/// </summary>
/// <param name="origem">Origem (por exemplo <c>https://sigestao.test</c>) escrita no <c>clientDataJSON</c>.</param>
public sealed class AutenticadorPasskeyFalso(string origem) : IDisposable
{
    private const byte UP = 0x01;
    private const byte UV = 0x04;
    private const byte BE = 0x08;
    private const byte BS = 0x10;
    private const byte AT = 0x40;

    private readonly ECDsa _chave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly byte[] _credencialId = RandomNumberGenerator.GetBytes(16);
    private long _contador;
    private string? _utilizadorId;

    /// <summary>Origem escrita no <c>clientDataJSON</c>.</summary>
    public string Origem { get; } = ValidarOrigem(origem);

    /// <summary>Identificador da credencial (16 bytes aleatórios).</summary>
    public ReadOnlyMemory<byte> CredencialId => _credencialId;

    /// <summary>Contador escrito tal qual em cada operação seguinte, entre 0 e <see cref="uint.MaxValue"/>.</summary>
    public long Contador
    {
        get => _contador;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, uint.MaxValue);
            _contador = value;
        }
    }

    /// <summary>Flag <c>BE</c> (credencial elegível para cópia). Não valida combinações.</summary>
    public bool ElegivelCopia { get; set; }

    /// <summary>Flag <c>BS</c> (credencial copiada). Não valida combinações.</summary>
    public bool Copiada { get; set; }

    /// <summary>Cria a credencial a partir das opções de criação e devolve o <c>RegistrationResponseJSON</c>.</summary>
    public string CriarCredencial(string opcoesCriacaoJson)
    {
        using var doc = JsonDocument.Parse(opcoesCriacaoJson);
        var raiz = doc.RootElement;
        var desafio = raiz.GetProperty("challenge").GetString()!;
        var rpId = raiz.TryGetProperty("rp", out var rp) && rp.TryGetProperty("id", out var id) && id.GetString() is { } s
            ? s
            : new Uri(Origem).Host;
        _utilizadorId = raiz.GetProperty("user").GetProperty("id").GetString();

        var parametros = _chave.ExportParameters(false);
        var cose = new CborWriter(CborConformanceMode.Ctap2Canonical);
        cose.WriteStartMap(5);
        cose.WriteInt32(1);
        cose.WriteInt32(2);
        cose.WriteInt32(3);
        cose.WriteInt32(-7);
        cose.WriteInt32(-1);
        cose.WriteInt32(1);
        cose.WriteInt32(-2);
        cose.WriteByteString(parametros.Q.X!);
        cose.WriteInt32(-3);
        cose.WriteByteString(parametros.Q.Y!);
        cose.WriteEndMap();

        var dados = DadosAutenticador(rpId, AT, [.. new byte[16], (byte)(_credencialId.Length >> 8), (byte)_credencialId.Length, .. _credencialId, .. cose.Encode()]);

        var atestacao = new CborWriter(CborConformanceMode.Ctap2Canonical);
        atestacao.WriteStartMap(3);
        atestacao.WriteTextString("fmt");
        atestacao.WriteTextString("none");
        atestacao.WriteTextString("attStmt");
        atestacao.WriteStartMap(0);
        atestacao.WriteEndMap();
        atestacao.WriteTextString("authData");
        atestacao.WriteByteString(dados);
        atestacao.WriteEndMap();

        var clientData = ClientData("webauthn.create", desafio);
        var credId = Base64Url.EncodeToString(_credencialId);

        using var saida = new MemoryStream();
        using (var w = new Utf8JsonWriter(saida))
        {
            w.WriteStartObject();
            w.WriteString("id", credId);
            w.WriteString("rawId", credId);
            w.WriteString("type", "public-key");
            w.WriteStartObject("response");
            w.WriteString("clientDataJSON", Base64Url.EncodeToString(clientData));
            w.WriteString("attestationObject", Base64Url.EncodeToString(atestacao.Encode()));
            w.WriteStartArray("transports");
            w.WriteStringValue("internal");
            w.WriteEndArray();
            w.WriteEndObject();
            w.WriteStartObject("clientExtensionResults");
            w.WriteEndObject();
            w.WriteString("authenticatorAttachment", "platform");
            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(saida.ToArray());
    }

    /// <summary>Cria uma asserção a partir das opções de pedido e devolve o <c>AuthenticationResponseJSON</c>.</summary>
    public string CriarAssercao(string opcoesPedidoJson)
    {
        if (_utilizadorId is null)
        {
            throw new InvalidOperationException("Chame CriarCredencial antes de CriarAssercao.");
        }

        using var doc = JsonDocument.Parse(opcoesPedidoJson);
        var desafio = doc.RootElement.GetProperty("challenge").GetString()!;
        var rpId = doc.RootElement.GetProperty("rpId").GetString()!;

        var dados = DadosAutenticador(rpId, 0, []);
        var clientData = ClientData("webauthn.get", desafio);
        var assinatura = _chave.SignData([.. dados, .. SHA256.HashData(clientData)], HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        var credId = Base64Url.EncodeToString(_credencialId);

        using var saida = new MemoryStream();
        using (var w = new Utf8JsonWriter(saida))
        {
            w.WriteStartObject();
            w.WriteString("id", credId);
            w.WriteString("rawId", credId);
            w.WriteString("type", "public-key");
            w.WriteStartObject("response");
            w.WriteString("clientDataJSON", Base64Url.EncodeToString(clientData));
            w.WriteString("authenticatorData", Base64Url.EncodeToString(dados));
            w.WriteString("signature", Base64Url.EncodeToString(assinatura));
            w.WriteString("userHandle", _utilizadorId);
            w.WriteEndObject();
            w.WriteStartObject("clientExtensionResults");
            w.WriteEndObject();
            w.WriteString("authenticatorAttachment", "platform");
            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(saida.ToArray());
    }

    /// <inheritdoc />
    public void Dispose() => _chave.Dispose();

    private byte[] DadosAutenticador(string rpId, byte flagsExtra, byte[] resto)
    {
        var flags = (byte)(UP | UV | flagsExtra | (ElegivelCopia ? BE : 0) | (Copiada ? BS : 0));
        var contador = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(contador, (uint)_contador);
        return [.. SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rpId)), flags, .. contador, .. resto];
    }

    private byte[] ClientData(string tipo, string desafio)
    {
        using var saida = new MemoryStream();
        using (var w = new Utf8JsonWriter(saida))
        {
            w.WriteStartObject();
            w.WriteString("type", tipo);
            w.WriteString("challenge", desafio);
            w.WriteString("origin", Origem);
            w.WriteBoolean("crossOrigin", false);
            w.WriteEndObject();
        }

        return saida.ToArray();
    }

    private static string ValidarOrigem(string origem)
    {
        ArgumentNullException.ThrowIfNull(origem);
        if (!Uri.TryCreate(origem, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("A origem tem de ser um URL absoluto http ou https.", nameof(origem));
        }

        return origem;
    }
}

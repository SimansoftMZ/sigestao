using System.Globalization;
using System.Text;

using Microsoft.Extensions.Configuration;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Opções <c>Identidade:*</c>: o auto-registo (desligado por omissão), o limite de registos concluídos por IP e por dia e as formas de entrar; estas são nulas quando desligadas.</summary>
internal sealed record OpcoesIdentidade(bool AutoRegisto = false, int RegistosPorIpPorDia = 5)
{
    public OpcoesChavesAcesso? ChavesAcesso { get; init; }

    public OpcoesClientIds? Google { get; init; }

    public OpcoesClientIds? Apple { get; init; }

    public OpcoesMicrosoft? Microsoft { get; init; }

    public OpcoesFacebook? Facebook { get; init; }

    /// <summary>Fornecedores externos cuja forma de entrar está activa, pela ordem de <see cref="FormaEntrada"/>.</summary>
    public IReadOnlyList<string> FornecedoresActivos =>
        [.. Enum.GetValues<FormaEntrada>().Where(f => f != FormaEntrada.ChaveAcesso && Activa(f)).Select(f => f.ToString())];

    public bool Activa(FormaEntrada forma) => forma switch
    {
        FormaEntrada.ChaveAcesso => ChavesAcesso is not null,
        FormaEntrada.Microsoft => Microsoft is not null,
        FormaEntrada.Google => Google is not null,
        FormaEntrada.Apple => Apple is not null,
        FormaEntrada.Facebook => Facebook is not null,
        _ => false,
    };

    // Lido à mão, sem binder (AOT).
    public static OpcoesIdentidade Ler(IConfiguration? configuracao)
    {
        string? Valor(string chave) => configuracao?[chave] is { } v && !string.IsNullOrWhiteSpace(v) ? v : null;

        var autoRegisto = false;
        if (Valor("Identidade:AutoRegisto") is { } texto && !bool.TryParse(texto, out autoRegisto))
        {
            throw new InvalidOperationException("O valor de Identidade:AutoRegisto tem de ser true ou false.");
        }

        var limite = 5;
        if (Valor("Identidade:RegistosPorIpPorDia") is { } limiteTexto
            && (!int.TryParse(limiteTexto, NumberStyles.None, CultureInfo.InvariantCulture, out limite) || limite < 1))
        {
            throw new InvalidOperationException("O valor de Identidade:RegistosPorIpPorDia tem de ser um número inteiro maior que zero.");
        }

        configuracao ??= new ConfigurationBuilder().Build();
        return new OpcoesIdentidade(autoRegisto, limite)
        {
            ChavesAcesso = LerChavesAcesso(configuracao),
            Google = LerLista(configuracao, "Identidade:Externos:Google:ClientIds") is { } google ? new OpcoesClientIds(google) : null,
            Apple = LerLista(configuracao, "Identidade:Externos:Apple:ClientIds") is { } apple ? new OpcoesClientIds(apple) : null,
            Microsoft = LerMicrosoft(configuracao),
            Facebook = LerFacebook(configuracao),
        };
    }

    private static InvalidOperationException Invalida(string chave, string regra) => new($"O valor de {chave} {regra}.");

    private static string? Texto(IConfiguration configuracao, string chave) =>
        configuracao[chave] is { } v && !string.IsNullOrWhiteSpace(v) ? v : null;

    // Lista de valores não vazios; nula se não houver nenhum.
    private static List<string>? LerLista(IConfiguration configuracao, string chave)
    {
        var seccao = configuracao.GetSection(chave);
        if (!string.IsNullOrWhiteSpace(seccao.Value))
        {
            throw Invalida(chave, "tem de ser uma lista, com um valor por posição (:0, :1, …)");
        }

        var itens = new List<string>();
        foreach (var filho in seccao.GetChildren())
        {
            if (string.IsNullOrWhiteSpace(filho.Value))
            {
                throw Invalida(filho.Path, "não pode ser vazio");
            }

            itens.Add(filho.Value);
        }

        return itens.Count == 0 ? null : itens;
    }

    private static OpcoesChavesAcesso? LerChavesAcesso(IConfiguration configuracao)
    {
        const string ChaveOrigens = "Identidade:Passkeys:Origens";
        var dominio = Texto(configuracao, "Identidade:Passkeys:Dominio");
        var origens = LerLista(configuracao, ChaveOrigens);
        if (dominio is null)
        {
            return origens is null ? null : throw Invalida(ChaveOrigens, "só se usa com Identidade:Passkeys:Dominio");
        }

        if (Uri.CheckHostName(dominio) != UriHostNameType.Dns || dominio.Any(char.IsAsciiLetterUpper))
        {
            throw Invalida("Identidade:Passkeys:Dominio", "tem de ser um nome DNS em minúsculas");
        }

        if (origens is null)
        {
            throw Invalida(ChaveOrigens, "tem de ter pelo menos uma origem");
        }

        foreach (var origem in origens)
        {
            var android = origem.StartsWith("android:apk-key-hash:", StringComparison.Ordinal)
                && origem.Length > "android:apk-key-hash:".Length
                && origem["android:apk-key-hash:".Length..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
            var web = Uri.TryCreate(origem, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && origem == uri.GetLeftPart(UriPartial.Authority)
                && uri.UserInfo.Length == 0
                && (uri.Host == dominio || uri.Host.EndsWith("." + dominio, StringComparison.Ordinal));
            if (!android && !web)
            {
                throw Invalida(ChaveOrigens, $"tem a origem «{origem}» inválida: use https://<host>[:porta] do domínio, ou android:apk-key-hash:<base64url>");
            }
        }

        return new OpcoesChavesAcesso(dominio, origens);
    }

    private static OpcoesMicrosoft? LerMicrosoft(IConfiguration configuracao)
    {
        const string ChaveInquilinos = "Identidade:Externos:Microsoft:Inquilinos";
        var clientId = Texto(configuracao, "Identidade:Externos:Microsoft:ClientId");
        var texto = LerLista(configuracao, ChaveInquilinos);
        if (clientId is null)
        {
            return texto is null ? null : throw Invalida(ChaveInquilinos, "só se usa com Identidade:Externos:Microsoft:ClientId");
        }

        if (!Guid.TryParseExact(clientId, "D", out _))
        {
            throw Invalida("Identidade:Externos:Microsoft:ClientId", "tem de ser um GUID");
        }

        var inquilinos = new List<Guid>();
        foreach (var inquilino in texto ?? [])
        {
            inquilinos.Add(Guid.TryParseExact(inquilino, "D", out var guid) ? guid : throw Invalida(ChaveInquilinos, "só pode ter GUID"));
        }

        return new OpcoesMicrosoft(clientId, inquilinos);
    }

    // v<dígitos>.<dígitos>
    private static bool VersaoGraphValida(string versao) =>
        versao.Length > 0 && versao[0] == 'v' && versao[1..].Split('.') is [{ Length: > 0 } a, { Length: > 0 } b] && a.All(char.IsAsciiDigit) && b.All(char.IsAsciiDigit);

    private static OpcoesFacebook? LerFacebook(IConfiguration configuracao)
    {
        var appId = Texto(configuracao, "Identidade:Externos:Facebook:AppId");
        var segredo = Texto(configuracao, "Identidade:Externos:Facebook:AppSecret");
        if (appId is null && segredo is null)
        {
            return null;
        }

        if (appId is null || segredo is null)
        {
            throw Invalida("Identidade:Externos:Facebook", "tem de ter o AppId e o AppSecret, ou nenhum");
        }

        if (!appId.All(char.IsAsciiDigit))
        {
            throw Invalida("Identidade:Externos:Facebook:AppId", "tem de ser numérico");
        }

        var versao = Texto(configuracao, "Identidade:Externos:Facebook:VersaoGraph");
        return versao is null || VersaoGraphValida(versao)
            ? new OpcoesFacebook(appId, segredo) { VersaoGraph = versao ?? OpcoesFacebook.VersaoGraphOmissao }
            : throw Invalida("Identidade:Externos:Facebook:VersaoGraph", "tem de ter o formato v<dígitos>.<dígitos>");
    }
}

/// <summary>Passkeys: o domínio (RP ID) e as origens aceites.</summary>
internal sealed record OpcoesChavesAcesso(string Dominio, IReadOnlyList<string> Origens);

/// <summary>Client IDs aceites de um fornecedor externo (Google, Apple).</summary>
internal sealed record OpcoesClientIds(IReadOnlyList<string> ClientIds);

/// <summary>Microsoft: o client ID e os inquilinos aceites.</summary>
internal sealed record OpcoesMicrosoft(string ClientId, IReadOnlyList<Guid> Inquilinos);

/// <summary>Facebook: a aplicação; o segredo nunca sai no <see cref="object.ToString"/>.</summary>
internal sealed record OpcoesFacebook(string AppId, string AppSecret)
{
    /// <summary>Versão da Graph API por omissão.</summary>
    internal const string VersaoGraphOmissao = "v27.0";

    /// <summary>Versão da Graph API usada nos pedidos.</summary>
    public string VersaoGraph { get; init; } = VersaoGraphOmissao;

    private bool PrintMembers(StringBuilder construtor)
    {
        construtor.Append("AppId = ").Append(AppId);
        return true;
    }
}

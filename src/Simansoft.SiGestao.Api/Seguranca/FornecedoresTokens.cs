using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

internal sealed class OpcoesTokenConfirmacaoEmail : DataProtectionTokenProviderOptions
{
}

internal sealed class OpcoesTokenRecuperacao : DataProtectionTokenProviderOptions
{
}

/// <summary>Nomes dos fornecedores de tokens; separam também os propósitos da Data Protection.</summary>
internal static class NomesFornecedoresTokens
{
    public const string ConfirmacaoEmail = "ConfirmacaoEmail";
    public const string Recuperacao = "Recuperacao";
}

// Um tipo por fornecedor: o Identity resolve-os pelo tipo, sem reflexão no registo.
internal sealed class FornecedorTokenConfirmacaoEmail(IDataProtectionProvider protecao, IOptions<OpcoesTokenConfirmacaoEmail> opcoes, ILogger<DataProtectorTokenProvider<Utilizador>> logger)
    : DataProtectorTokenProvider<Utilizador>(protecao, opcoes, logger);

internal sealed class FornecedorTokenRecuperacao(IDataProtectionProvider protecao, IOptions<OpcoesTokenRecuperacao> opcoes, ILogger<DataProtectorTokenProvider<Utilizador>> logger)
    : DataProtectorTokenProvider<Utilizador>(protecao, opcoes, logger);

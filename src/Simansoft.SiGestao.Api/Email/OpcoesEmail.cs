using System.Globalization;
using System.Text;

using Microsoft.Extensions.Configuration;

namespace Simansoft.SiGestao.Api.Email;

internal enum SegurancaSmtp
{
    Nenhuma,
    StartTls,
    SslTls,
}

internal sealed record OpcoesEmail(
    string? Servidor,
    int Porta,
    SegurancaSmtp Seguranca,
    string? Utilizador,
    string? PalavraPasse,
    string? RemetenteEndereco,
    string? RemetenteNome,
    string? UrlCliente)
{
    // Só o servidor: a palavra-passe não pode sair em ToString().
    private bool PrintMembers(StringBuilder construtor)
    {
        construtor.Append("Servidor = ").Append(Servidor);
        return true;
    }

    // Lido à mão, sem binder (AOT).
    public static OpcoesEmail Ler(IConfiguration? configuracao)
    {
        string? Valor(string chave) => configuracao?[chave] is { } v && !string.IsNullOrWhiteSpace(v) ? v : null;

        var seguranca = SegurancaSmtp.StartTls;
        if (Valor("Email:Smtp:Seguranca") is { } texto)
        {
            seguranca = texto switch
            {
                "Nenhuma" => SegurancaSmtp.Nenhuma,
                "StartTls" => SegurancaSmtp.StartTls,
                "SslTls" => SegurancaSmtp.SslTls,
                _ => throw new InvalidOperationException("O valor de Email:Smtp:Seguranca tem de ser Nenhuma, StartTls ou SslTls."),
            };
        }

        var porta = seguranca == SegurancaSmtp.SslTls ? 465 : 587;
        if (Valor("Email:Smtp:Porta") is { } portaTexto
            && !int.TryParse(portaTexto, NumberStyles.None, CultureInfo.InvariantCulture, out porta))
        {
            throw new InvalidOperationException("O valor de Email:Smtp:Porta tem de ser um número inteiro.");
        }

        if (porta is < 1 or > 65535)
        {
            throw new InvalidOperationException("O valor de Email:Smtp:Porta tem de estar entre 1 e 65535.");
        }

        return new OpcoesEmail(
            Valor("Email:Smtp:Servidor"),
            porta,
            seguranca,
            Valor("Email:Smtp:Utilizador"),
            Valor("Email:Smtp:PalavraPasse"),
            Valor("Email:Remetente:Endereco"),
            Valor("Email:Remetente:Nome"),
            Valor("Email:UrlCliente"));
    }
}

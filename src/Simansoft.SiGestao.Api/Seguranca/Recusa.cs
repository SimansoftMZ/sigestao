namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Mensagens de recusa para o cliente.</summary>
internal static class Recusa
{
    /// <summary>A mensagem da excepção sem o sufixo « (Parameter '…')», que segue a língua do runtime.</summary>
    public static string Mensagem(ArgumentException e)
    {
        var sufixo = new ArgumentException(string.Empty, e.ParamName).Message;
        return sufixo.Length > 0 && e.Message.EndsWith(sufixo, StringComparison.Ordinal) ? e.Message[..^sufixo.Length] : e.Message;
    }
}

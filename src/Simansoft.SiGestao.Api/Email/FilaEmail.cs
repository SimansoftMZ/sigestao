using System.Threading.Channels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Email;

internal sealed partial class FilaEmail
{
    private readonly Channel<MensagemEmail> _canal = Channel.CreateBounded<MensagemEmail>(new BoundedChannelOptions(1000)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
    });

    private readonly ILogger<FilaEmail> _logger;

    public FilaEmail(ILogger<FilaEmail> logger, IServiceProvider servicos)
    {
        _logger = logger;
        using var ambito = servicos.CreateScope();
        Disponivel = ambito.ServiceProvider.GetService<IEnviadorEmail>() is not (null or EnviadorEmailIndisponivel);
    }

    public bool Disponivel { get; }

    public ChannelReader<MensagemEmail> Leitor => _canal.Reader;

    // Não espera: com a fila cheia a mensagem perde-se e fica o aviso.
    public bool Enfileirar(MensagemEmail mensagem)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        if (_canal.Writer.TryWrite(mensagem))
        {
            return true;
        }

        FilaCheia(_logger, mensagem.Tipo);
        return false;
    }

    // Só avisa emails confirmados, e sem envio não avisa.
    public void Avisar(Utilizador utilizador, Func<string, MensagemEmail> modelo)
    {
        if (Disponivel && utilizador is { EmailConfirmado: true, Email: { } email })
        {
            Enfileirar(modelo(email));
        }
    }

    // Só o tipo: o endereço nunca vai para os logs.
    public void AvisoLimitado(string tipo) => EnvioLimitado(_logger, tipo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Limite de envios atingido: mensagem do tipo {Tipo} não enviada.")]
    private static partial void EnvioLimitado(ILogger logger, string tipo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fila de email cheia: mensagem do tipo {Tipo} descartada.")]
    private static partial void FilaCheia(ILogger logger, string tipo);
}

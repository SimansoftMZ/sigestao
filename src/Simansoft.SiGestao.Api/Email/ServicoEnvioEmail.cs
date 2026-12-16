using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Simansoft.SiGestao.Api.Email;

internal sealed partial class ServicoEnvioEmail(FilaEmail fila, IServiceProvider servicos, IServiceScopeFactory ambitos, ILogger<ServicoEnvioEmail> logger) : BackgroundService
{
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        if (fila.Disponivel)
        {
            var opcoes = servicos.GetRequiredService<OpcoesEmail>();
            if (opcoes.RemetenteEndereco is null)
            {
                throw new InvalidOperationException("Falta a configuração Email:Remetente:Endereco.");
            }

            if (opcoes.UrlCliente is null)
            {
                throw new InvalidOperationException("Falta a configuração Email:UrlCliente.");
            }
        }

        return base.StartAsync(cancellationToken);
    }

    // ponytail: um envio de cada vez; paralelizar se a fila não escoar.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!fila.Disponivel)
        {
            return;
        }

        try
        {
            await foreach (var mensagem in fila.Leitor.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var ambito = ambitos.CreateScope();
                    await ambito.ServiceProvider.GetRequiredService<IEnviadorEmail>().EnviarAsync(mensagem, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // Sem a excepção: a mensagem do SMTP pode trazer o endereço.
                    FalhaEnvio(logger, mensagem.Tipo, ex.GetType().Name);
                }
            }
        }
        catch (Exception) when (stoppingToken.IsCancellationRequested)
        {
            // Paragem: termina em silêncio, qualquer que seja a excepção.
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao enviar email do tipo {Tipo} ({TipoExcepcao}).")]
    private static partial void FalhaEnvio(ILogger logger, string tipo, string tipoExcepcao);
}

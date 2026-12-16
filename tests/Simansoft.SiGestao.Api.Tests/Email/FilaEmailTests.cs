using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Simansoft.SiGestao.Api.Email;

namespace Simansoft.SiGestao.Api.Tests.Email;

public class FilaEmailTests
{
    [Fact]
    public async Task Enfileirar_FilaCom1000Mensagens_DescartaARegista()
    {
        var logs = new LogsCapturados();
        var servicos = new ServiceCollection();
        servicos.AddLogging(b => b.AddProvider(logs));
        servicos.AddSingleton<FilaEmail>();
        await using var fornecedor = servicos.BuildServiceProvider();
        var fila = fornecedor.GetRequiredService<FilaEmail>();
        static MensagemEmail Nova() => new("confirmacao-email", "ana@exemplo.co.mz", "Assunto", "Texto", "<p>Html</p>");

        for (var i = 0; i < 1000; i++)
        {
            Assert.True(fila.Enfileirar(Nova()));
        }

        Assert.False(fila.Enfileirar(Nova()));
        var aviso = Assert.Single(logs.Registos, r => r.Mensagem.Contains("confirmacao-email", StringComparison.Ordinal));
        Assert.DoesNotContain("ana@exemplo.co.mz", aviso.Mensagem, StringComparison.Ordinal);
    }
}

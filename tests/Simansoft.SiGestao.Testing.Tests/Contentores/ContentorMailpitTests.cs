using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;

using Simansoft.SiGestao.Api;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Testing.Contentores;

[assembly: AssemblyFixture(typeof(ContentorMailpit))]

namespace Simansoft.SiGestao.Testing.Tests.Contentores;

[Trait("Contentor", "Mailpit")]
public class ContentorMailpitTests(ContentorMailpit mailpit)
{
    private sealed class ContextoMinimo(DbContextOptions<ContextoMinimo> opcoes, EmpresaActual empresaActual, ContextoAuditoria contextoAuditoria)
        : SiGestaoDbContext(opcoes, empresaActual, contextoAuditoria);

    [Fact]
    public async Task EnviarAsync_EnviadorSmtpParaMailpit_DevolveTextoEHtmlPelaApi()
    {
        var ct = TestContext.Current.CancellationToken;
        await mailpit.IniciarAsync(ct);
        var configuracao = new Dictionary<string, string?>
        {
            ["Email:Smtp:Servidor"] = mailpit.Servidor,
            ["Email:Smtp:Porta"] = mailpit.PortaSmtp.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Email:Smtp:Seguranca"] = "Nenhuma",
            ["Email:Remetente:Endereco"] = "no-reply@exemplo.test",
            ["Email:UrlCliente"] = "https://app.exemplo.test",
        };
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new HostingEnvironment { ApplicationName = "Testes", ContentRootPath = AppContext.BaseDirectory });
        servicos.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuracao).Build());
        servicos.AddSiGestao<ContextoMinimo>();
        await using var fornecedor = servicos.BuildServiceProvider();
        var assunto = $"Teste {Guid.NewGuid():N}";

        await fornecedor.GetRequiredService<IEnviadorEmail>()
            .EnviarAsync(new MensagemEmail("teste", "ana@exemplo.test", assunto, "Olá em texto", "<p>Olá em HTML</p>"), ct);

        var mensagens = await mailpit.LerMensagensAsync(ct);
        var recebida = Assert.Single(mensagens, m => m.Assunto == assunto);
        Assert.Equal("no-reply@exemplo.test", recebida.De);
        Assert.Equal(["ana@exemplo.test"], recebida.Para);
        Assert.Contains("Olá em texto", recebida.Texto, StringComparison.Ordinal);
        Assert.Contains("<p>Olá em HTML</p>", recebida.Html, StringComparison.Ordinal);
    }
}

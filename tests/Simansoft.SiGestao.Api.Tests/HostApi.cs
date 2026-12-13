using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Host mínimo sobre o <see cref="TestServer"/>, com o <c>AddSiGestao</c> e o <c>MapSiGestao</c>, numa base partilhada por SGBD.</summary>
public sealed class HostApi : IAsyncDisposable
{
    /// <summary>Palavra-passe de teste (mais de 12 caracteres, sem regras de composição).</summary>
    public const string PalavraPasseDeTeste = "palavra-passe-de-teste";

    /// <summary>Palavra-passe que nunca é a de nenhum utilizador.</summary>
    public const string PalavraPasseErrada = "outra-palavra-errada";

    // Uma base por SGBD para todo o assembly, criada uma vez.
    private static readonly ConcurrentDictionary<string, Lazy<Task<string>>> Bases = new();

    private readonly WebApplication _aplicacao;

    private HostApi(WebApplication aplicacao, HttpClient cliente, RelogioAjustavel relogio, LogsCapturados logs)
    {
        _aplicacao = aplicacao;
        Cliente = cliente;
        Relogio = relogio;
        Logs = logs;
    }

    public HttpClient Cliente { get; }

    public RelogioAjustavel Relogio { get; }

    public LogsCapturados Logs { get; }

    public IServiceProvider Servicos => _aplicacao.Services;

    public static async Task<HostApi> CriarAsync(ContentoresSgbd contentores, string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = await Bases.GetOrAdd(sgbd, _ => new Lazy<Task<string>>(() => CriarBaseAsync(contentor))).Value;
        var relogio = new RelogioAjustavel();
        var logs = new LogsCapturados();

        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Logging.ClearProviders();
        construtor.Logging.SetMinimumLevel(LogLevel.Trace);
        construtor.Services.AddSingleton<ILoggerProvider>(logs);
        construtor.Services.AddScoped<EmpresaActual>();
        construtor.Services.AddDbContext<ContextoApiTeste>(o => contentor.Configurar(o, cadeia));
        construtor.Services.AddSingleton<TimeProvider>(relogio);
        construtor.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        construtor.Services.AddSiGestao<ContextoApiTeste>();

        var aplicacao = construtor.Build();
        aplicacao.MapSiGestao();
        await aplicacao.StartAsync(ct);
        return new HostApi(aplicacao, aplicacao.GetTestClient(), relogio, logs);
    }

    /// <summary>Lê o corpo da resposta como JSON.</summary>
    public static async Task<JsonDocument> LerAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

    /// <summary>Confere o estado, o tipo <c>application/problem+json</c> e o <c>detail</c> exacto de uma recusa.</summary>
    public static async Task ConferirProblemaAsync(HttpResponseMessage resposta, int estado, string detalhe)
    {
        Assert.Equal(estado, (int)resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        using var documento = await LerAsync(resposta);
        Assert.Equal(detalhe, documento.RootElement.GetProperty("detail").GetString());
    }

    /// <summary>Cria um utilizador com email único, pelo <see cref="UserManager{TUser}"/>; sem palavra-passe indicada usa a <see cref="PalavraPasseDeTeste"/>.</summary>
    public async Task<Utilizador> CriarUtilizadorAsync(string? palavraPasse = null)
    {
        var utilizador = NovoUtilizador();
        await using var ambito = Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var resultado = await gestor.CreateAsync(utilizador, palavraPasse ?? PalavraPasseDeTeste);
        Assert.True(resultado.Succeeded, string.Join(';', resultado.Errors.Select(e => e.Code)));
        return utilizador;
    }

    /// <summary>Grava um utilizador pelo contexto, sem palavra-passe.</summary>
    public async Task<Utilizador> GravarUtilizadorAsync()
    {
        var utilizador = NovoUtilizador();
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        contexto.Add(utilizador);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return utilizador;
    }

    /// <summary>Chama <c>entrar</c>; <paramref name="email"/> ou <paramref name="palavraPasse"/> podem ser nulos para testar a validação.</summary>
    public Task<HttpResponseMessage> EntrarAsync(string? email, string? palavraPasse) =>
        Cliente.PostAsync(
            "/v1/seguranca/autenticacao/entrar",
            JsonContent.Create(new PedidoEntrar(email!, palavraPasse!), SiGestaoJsonContext.Default.PedidoEntrar),
            TestContext.Current.CancellationToken);

    /// <summary>Chama <c>renovar</c>.</summary>
    public Task<HttpResponseMessage> RenovarAsync(string? tokenRenovacao) =>
        Cliente.PostAsync(
            "/v1/seguranca/autenticacao/renovar",
            JsonContent.Create(new PedidoRenovar(tokenRenovacao!), SiGestaoJsonContext.Default.PedidoRenovar),
            TestContext.Current.CancellationToken);

    /// <summary>Lê o utilizador num contexto novo, sem tracking; nulo se não existir.</summary>
    public async Task<Utilizador?> LerUtilizadorAsync(Guid id)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await contexto.Set<Utilizador>().AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id, TestContext.Current.CancellationToken);
    }

    /// <summary>Desactiva o utilizador pelo <see cref="GestorAcessos"/>, numa transacção.</summary>
    public async Task DesactivarAsync(Guid id)
    {
        var ct = TestContext.Current.CancellationToken;
        var actual = await LerUtilizadorAsync(id) ?? throw new InvalidOperationException("O utilizador não existe.");
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
        await GestorAcessos.AlterarUtilizadorAsync(contexto, id, actual.Versao, actual.Nome, false, actual.AdministradorInstalacao, ct);
        await transaccao.CommitAsync(ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        await _aplicacao.DisposeAsync();
    }

    private static Utilizador NovoUtilizador() => new("Utilizador de teste", $"{Guid.NewGuid():N}@exemplo.test");

    private static async Task<string> CriarBaseAsync(ContentorSgbd contentor)
    {
        var cadeia = contentor.NovaBase();
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<ContextoApiTeste>(), cadeia);
        await using var contexto = new ContextoApiTeste(opcoes.Options, new EmpresaActual());
        await contexto.Database.EnsureCreatedAsync(CancellationToken.None);
        return cadeia;
    }
}

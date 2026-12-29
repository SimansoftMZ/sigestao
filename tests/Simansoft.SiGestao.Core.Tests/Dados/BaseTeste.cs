using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Dados;

/// <summary>Base nova num SGBD, com as empresas A e B já gravadas.</summary>
public sealed class BaseTeste
{
    private readonly ContentorSgbd _contentor;
    private readonly string _cadeia;

    private BaseTeste(ContentorSgbd contentor, string cadeia, Empresa a, Empresa b)
    {
        _contentor = contentor;
        _cadeia = cadeia;
        A = a.Id;
        B = b.Id;
    }

    public Guid A { get; }

    public Guid B { get; }

    /// <summary>Cria a base; a do SQL Server é apagada no fim do teste, a não ser que seja <paramref name="partilhada"/>.</summary>
    public static async Task<BaseTeste> CriarAsync(ContentoresSgbd contentores, string sgbd, bool partilhada = false)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        var a = new Empresa("Empresa A", "MZ", "400000001", "Africa/Maputo");
        var b = new Empresa("Empresa B", "MZ", "400000009", "Europe/Lisbon");
        var resultado = new BaseTeste(contentor, cadeia, a, b);

        // Cada base aberta prende memória que o SQL Server não liberta (ver docs/guias/testes.md); o PostgreSQL não precisa.
        if (!partilhada && sgbd == ContentoresSgbd.SqlServer)
        {
            ApagarBasesAttribute.Registar(resultado);
        }

        await using var contexto = resultado.Abrir(null);
        await contexto.Database.EnsureCreatedAsync(ct);
        contexto.AddRange(a, b);
        await contexto.SaveChangesAsync(ct);
        return resultado;
    }

    /// <summary>Apaga a base.</summary>
    public void Apagar()
    {
        using var contexto = Abrir(null);
        contexto.Database.EnsureDeleted();
    }

    /// <summary>Abre um contexto, com os interceptores dados; sem <paramref name="empresa"/> fica sem empresa activa.</summary>
    public ContextoTeste Abrir(Guid? empresa, params IInterceptor[] interceptores) =>
        Abrir(empresa, new ContextoAuditoria(TimeProvider.System), interceptores);

    /// <summary>Abre um contexto com o <see cref="ContextoAuditoria"/> dado.</summary>
    public ContextoTeste Abrir(Guid? empresa, ContextoAuditoria contextoAuditoria, params IInterceptor[] interceptores)
    {
        var activa = new EmpresaActual();
        if (empresa is { } id)
        {
            activa.Definir(id);
        }

        var opcoes = _contentor.Configurar(new DbContextOptionsBuilder<ContextoTeste>(), _cadeia);
        opcoes.AddInterceptors(interceptores);
        return new ContextoTeste(opcoes.Options, activa, contextoAuditoria);
    }

    /// <summary>Grava registos novos como se fossem da empresa dada.</summary>
    public async Task<RegistoTeste[]> GravarAsync(Guid empresa, int quantidade)
    {
        var registos = Enumerable.Range(0, quantidade).Select(_ => new RegistoTeste()).ToArray();
        await using var contexto = Abrir(empresa);
        contexto.AddRange(registos);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return registos;
    }

    /// <summary>Lê todos os registos, de todas as empresas.</summary>
    public async Task<List<RegistoTeste>> LerTodosAsync()
    {
        await using var contexto = Abrir(null);
        return await contexto.Set<RegistoTeste>().IgnoreQueryFilters().AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);
    }
}

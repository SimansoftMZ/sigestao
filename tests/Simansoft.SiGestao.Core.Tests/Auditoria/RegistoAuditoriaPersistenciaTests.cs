using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

public class RegistoAuditoriaPersistenciaTests(ContentoresSgbd contentores)
{
    private const string Prova = "Teste.Prova";
    private const string Recusa = "Um registo de auditoria não se altera nem se apaga.";

    public enum Lote
    {
        Eliminar,
        EliminarPelaBase,
        ActualizarVersao,
        ActualizarOutroCampo,
    }

    public static IEnumerable<TheoryDataRow<string, bool>> Operacoes => Sgbds.Com(false, true);

    public static IEnumerable<TheoryDataRow<string, Lote>> Lotes =>
        Sgbds.Com(Lote.Eliminar, Lote.EliminarPelaBase, Lote.ActualizarVersao, Lote.ActualizarOutroCampo);

    private static readonly DateTime Momento = new(2026, 3, 1, 10, 20, 30, 123, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static RegistoAuditoria Novo(Guid? empresa = null) =>
        new(new ContextoAuditoria(TimeProvider.System), Momento, Prova, "{}", empresa);

    private static async Task GravarAsync(BaseTeste bd, params RegistoAuditoria[] registos)
    {
        await using var contexto = bd.Abrir(null);
        contexto.AddRange(registos);
        await contexto.SaveChangesAsync(Ct);
    }

    private static async Task ExigirIntactoAsync(BaseTeste bd, Guid id)
    {
        await using var contexto = bd.Abrir(null);
        var registo = await contexto.Set<RegistoAuditoria>().AsNoTracking().SingleAsync(r => r.Id == id, Ct);
        Assert.Equal(Prova, registo.Accao);
        Assert.Equal(1, registo.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_RegistoGravado_DevolveCampos(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var auditoria = new ContextoAuditoria(TimeProvider.System)
        {
            AutorId = Guid.CreateVersion7(),
            Ip = new string('f', 45),
            Origem = OrigemAuditoria.Api,
        };
        var dados = "{\"Texto\":\"" + new string('x', 5000) + "\"}";
        var gravado = new RegistoAuditoria(
            auditoria, Momento, Prova, dados, bd.A, Guid.CreateVersion7(), "RegistoTeste", Guid.CreateVersion7());
        await GravarAsync(bd, gravado);

        await using var contexto = bd.Abrir(bd.A);
        var lido = await contexto.Set<RegistoAuditoria>().AsNoTracking().SingleAsync(r => r.Id == gravado.Id, Ct);

        Assert.Equal(Momento, lido.Momento);
        Assert.Equal(DateTimeKind.Utc, lido.Momento.Kind);
        Assert.Equal(bd.A, lido.EmpresaId);
        Assert.Equal(auditoria.AutorId, lido.AutorId);
        Assert.Equal(gravado.AfectadoId, lido.AfectadoId);
        Assert.Equal("Api", lido.Origem);
        Assert.Equal(auditoria.Ip, lido.Ip);
        Assert.Equal(auditoria.Correlacao, lido.Correlacao);
        Assert.Equal(Prova, lido.Accao);
        Assert.Equal("RegistoTeste", lido.Entidade);
        Assert.Equal(gravado.EntidadeId, lido.EntidadeId);
        Assert.Equal(dados, lido.Dados);
        Assert.Equal(1, lido.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_ComESemEmpresaActiva_SoVeOsRegistosDela(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deA = Novo(bd.A);
        var deB = Novo(bd.B);
        var semEmpresa = Novo();
        await GravarAsync(bd, deA, deB, semEmpresa);

        foreach (var (empresa, esperado) in new (Guid?, Guid)[] { (bd.A, deA.Id), (bd.B, deB.Id), (null, semEmpresa.Id) })
        {
            await using var contexto = bd.Abrir(empresa);
            var vistos = await contexto.Set<RegistoAuditoria>().AsNoTracking()
                .Where(r => r.Accao == Prova).Select(r => r.Id).ToListAsync(Ct);
            Assert.Equal(esperado, Assert.Single(vistos));
        }
    }

    [Theory]
    [MemberData(nameof(Operacoes))]
    public async Task SaveChanges_RegistoAlteradoOuEliminado_LancaEMantemLinha(string sgbd, bool eliminar)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var gravado = Novo();
        await GravarAsync(bd, gravado);
        await using var contexto = bd.Abrir(null);
        var registo = await contexto.Set<RegistoAuditoria>().SingleAsync(r => r.Id == gravado.Id, Ct);
        if (eliminar)
        {
            contexto.Remove(registo);
        }
        else
        {
            contexto.Entry(registo).Property(r => r.Accao).CurrentValue = "Teste.Outra";
        }

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(Ct));

        Assert.Equal(Recusa, excepcao.Message);
        await ExigirIntactoAsync(bd, gravado.Id);
    }

    [Theory]
    [MemberData(nameof(Lotes))]
    public async Task EscritaEmLote_RegistoAuditoria_LancaEMantemLinha(string sgbd, Lote lote)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var gravado = Novo();
        await GravarAsync(bd, gravado);
        await using var contexto = bd.Abrir(null);
        var registos = contexto.Set<RegistoAuditoria>();

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => lote switch
        {
            Lote.Eliminar => registos.ExecuteDeleteAsync(Ct),
            Lote.EliminarPelaBase => registos.Cast<Entidade>().ExecuteDeleteAsync(Ct),
            Lote.ActualizarVersao => registos.ExecuteUpdateAsync(s => s.SetProperty(r => r.Versao, r => r.Versao + 1), Ct),
            _ => registos.ExecuteUpdateAsync(s => s.SetProperty(r => r.Accao, "Teste.Outra"), Ct),
        });

        // O tipo base também é o da série, cuja regra recusa primeiro.
        if (lote != Lote.EliminarPelaBase)
        {
            Assert.Equal(Recusa, excepcao.Message);
        }

        await ExigirIntactoAsync(bd, gravado.Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CopiarDe_DepoisDeGravar_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var auditoria = new ContextoAuditoria(TimeProvider.System);
        await using var contexto = bd.Abrir(bd.A, auditoria);
        contexto.Add(new RegistoTeste());
        await contexto.SaveChangesAsync(Ct);

        Assert.Throws<InvalidOperationException>(() => auditoria.CopiarDe(new ContextoAuditoria(TimeProvider.System)));
    }
}

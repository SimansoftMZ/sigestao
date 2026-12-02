using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class EscritaTests(ContentoresSgbd contentores)
{
    public enum Operacao
    {
        Novo,
        Alterado,
        Eliminado,
    }

    public static IEnumerable<TheoryDataRow<string, Operacao>> TodosComOperacao =>
        Sgbds.Com(Operacao.Novo, Operacao.Alterado, Operacao.Eliminado);

    public static IEnumerable<TheoryDataRow<string, Operacao>> AlterarEEliminar =>
        Sgbds.Com(Operacao.Alterado, Operacao.Eliminado);

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_NovoSemEmpresaId_RecebeEmpresaActiva(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var registo = new RegistoTeste();
        contexto.Add(registo);

        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(bd.A, registo.EmpresaId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_SemEmpresaActiva_Lanca(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);
        contexto.Add(new RegistoTeste());

        await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Empty(await bd.LerTodosAsync());
    }

    [Theory]
    [MemberData(nameof(TodosComOperacao))]
    public async Task SaveChanges_EmpresaIdDeOutraEmpresa_Lanca(string sgbd, Operacao operacao)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var existente = (await bd.GravarAsync(bd.B, 1))[0];
        await using var contexto = bd.Abrir(bd.A);
        var forjado = new RegistoTeste { Descricao = "forjado" };
        var entrada = contexto.Entry(forjado);
        entrada.Property(e => e.EmpresaId).CurrentValue = bd.B;
        if (operacao == Operacao.Novo)
        {
            contexto.Add(forjado);
        }
        else
        {
            entrada.Property(e => e.Id).CurrentValue = existente.Id;
            contexto.Attach(forjado);
            if (operacao == Operacao.Alterado)
            {
                forjado.Descricao = "alterado";
            }
            else
            {
                contexto.Remove(forjado);
            }
        }

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.DoesNotContain(bd.B.ToString(), ex.Message, StringComparison.OrdinalIgnoreCase);
        var linhas = await bd.LerTodosAsync();
        var linha = Assert.Single(linhas);
        Assert.Equal(existente.Id, linha.Id);
        Assert.Equal("teste", linha.Descricao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_EmpresaIdMudado_Lanca(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.A, 1);
        await using var contexto = bd.Abrir(bd.A);
        var registo = await contexto.Set<RegistoTeste>().SingleAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            contexto.Entry(registo).Property(e => e.EmpresaId).CurrentValue = bd.B;
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
    }

    [Theory]
    [MemberData(nameof(AlterarEEliminar))]
    public async Task SaveChanges_AnexadoComIdDeOutraEmpresa_LancaConcorrenciaELinhaIntacta(string sgbd, Operacao operacao)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deB = (await bd.GravarAsync(bd.B, 1))[0];
        await using var contexto = bd.Abrir(bd.A);
        var forjado = new RegistoTeste { Descricao = "forjado" };
        var entrada = contexto.Entry(forjado);
        entrada.Property(e => e.Id).CurrentValue = deB.Id;
        entrada.Property(e => e.EmpresaId).CurrentValue = bd.A;
        if (operacao == Operacao.Alterado)
        {
            contexto.Update(forjado);
        }
        else
        {
            contexto.Attach(forjado);
            contexto.Remove(forjado);
        }

        entrada.Property(e => e.Versao).OriginalValue = deB.Versao;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        var linha = Assert.Single(await bd.LerTodosAsync());
        Assert.Equal(deB.Id, linha.Id);
        Assert.Equal(bd.B, linha.EmpresaId);
        Assert.Equal("teste", linha.Descricao);
        Assert.Equal(deB.Versao, linha.Versao);
    }

    [Theory]
    [MemberData(nameof(AlterarEEliminar))]
    public async Task SaveChanges_EmpresaIdOriginalDeOutraEmpresa_Lanca(string sgbd, Operacao operacao)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deB = (await bd.GravarAsync(bd.B, 1))[0];
        await using var contexto = bd.Abrir(bd.A);
        var forjado = new RegistoTeste { Descricao = "forjado" };
        var entrada = contexto.Entry(forjado);
        entrada.Property(e => e.Id).CurrentValue = deB.Id;
        entrada.Property(e => e.EmpresaId).CurrentValue = bd.B;
        entrada.Property(e => e.Versao).CurrentValue = deB.Versao;
        contexto.Attach(forjado);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            entrada.Property(e => e.EmpresaId).CurrentValue = bd.A;
            if (operacao == Operacao.Alterado)
            {
                forjado.Descricao = "alterado";
            }
            else
            {
                contexto.Remove(forjado);
            }

            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        var linha = Assert.Single(await bd.LerTodosAsync());
        Assert.Equal(deB.Id, linha.Id);
        Assert.Equal(bd.B, linha.EmpresaId);
        Assert.Equal("teste", linha.Descricao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChangesSincrono_EmpresaIdDeOutraEmpresa_Lanca(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var forjado = new RegistoTeste { Descricao = "forjado" };
        contexto.Entry(forjado).Property(e => e.EmpresaId).CurrentValue = bd.B;
        contexto.Add(forjado);

        Assert.Throws<InvalidOperationException>(() => contexto.SaveChanges());

        Assert.Empty(await bd.LerTodosAsync());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChangesAsync_Recusa_DevolveTarefaComFalha(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var forjado = new RegistoTeste { Descricao = "forjado" };
        contexto.Entry(forjado).Property(e => e.EmpresaId).CurrentValue = bd.B;
        contexto.Add(forjado);

        var tarefa = contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidOperationException>(() => tarefa);
    }
}

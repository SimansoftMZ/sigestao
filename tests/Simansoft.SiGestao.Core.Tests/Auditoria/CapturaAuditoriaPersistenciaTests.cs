using System.Collections.Concurrent;
using System.Text.Json.Nodes;

using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

/// <summary>A captura no <c>SaveChanges</c>. Uma base por SGBD para toda a classe; cada teste lê os registos pela sua correlação.</summary>
public class CapturaAuditoriaPersistenciaTests(ContentoresSgbd contentores)
{
    public enum Falha
    {
        Conflito,
        Isolamento,
        ErroDaBase,
        Cancelamento,
    }

    public enum Desfeita
    {
        Conflito,
        TransaccaoRevertida,
    }

    public enum EventoRecusado
    {
        CodigoCriacao,
        CodigoEmMinusculas,
        CodigoComTresPartes,
        EmpresaQueNaoEActiva,
        SemEmpresaActiva,
        Bytes,
    }

    private const string AccaoProva = "Seguranca.Prova";

    private static readonly ConcurrentDictionary<string, Lazy<Task<BaseTeste>>> Bases = new();

    public static IEnumerable<TheoryDataRow<string, bool>> Gravacoes => Sgbds.Com(false, true);

    public static IEnumerable<TheoryDataRow<string, Falha>> Falhas =>
        Sgbds.Com(Falha.Conflito, Falha.Isolamento, Falha.ErroDaBase, Falha.Cancelamento);

    public static IEnumerable<TheoryDataRow<string, Desfeita>> GravacoesDesfeitas =>
        Sgbds.Com(Desfeita.Conflito, Desfeita.TransaccaoRevertida);

    public static IEnumerable<TheoryDataRow<string, EventoRecusado>> EventosRecusados =>
        Sgbds.Com(
            EventoRecusado.CodigoCriacao,
            EventoRecusado.CodigoEmMinusculas,
            EventoRecusado.CodigoComTresPartes,
            EventoRecusado.EmpresaQueNaoEActiva,
            EventoRecusado.SemEmpresaActiva,
            EventoRecusado.Bytes);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<BaseTeste> BaseAsync(string sgbd) =>
        Bases.GetOrAdd(sgbd, _ => new Lazy<Task<BaseTeste>>(() => BaseTeste.CriarAsync(contentores, sgbd, partilhada: true))).Value;

    private static ContextoAuditoria NovaAuditoria() => new(TimeProvider.System);

    private static async Task<List<RegistoAuditoria>> LerAsync(BaseTeste bd, ContextoAuditoria auditoria)
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<RegistoAuditoria>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.Correlacao == auditoria.Correlacao)
            .ToListAsync(Ct);
    }

    private static async Task GravarAsync(DbContext contexto, bool sincrono)
    {
        if (sincrono)
        {
            contexto.SaveChanges();
        }
        else
        {
            await contexto.SaveChangesAsync(Ct);
        }
    }

    private static string NovoEmail() => $"{Guid.NewGuid():N}@exemplo.test";

    private static async Task<Utilizador> GravarUtilizadorAsync(BaseTeste bd)
    {
        var utilizador = new Utilizador("Ana", NovoEmail());
        await using var contexto = bd.Abrir(null);
        contexto.Add(utilizador);
        await contexto.SaveChangesAsync(Ct);
        return utilizador;
    }

    private static void ExigirSemRegistosPendentes(DbContext contexto) =>
        Assert.DoesNotContain(contexto.ChangeTracker.Entries<RegistoAuditoria>(), e => e.State == EntityState.Added);

    [Theory]
    [MemberData(nameof(Gravacoes))]
    public async Task SaveChanges_CriarAlterarEliminar_UmRegistoPorEntidade(string sgbd, bool sincrono)
    {
        var bd = await BaseAsync(sgbd);
        var (criacao, alteracao, eliminacao) = (new ContextoAuditoria(new RelogioQueAvanca()), NovaAuditoria(), NovaAuditoria());
        var primeiro = new RegistoTeste();
        var segundo = new RegistoTeste { Descricao = "segundo" };

        await using (var contexto = bd.Abrir(bd.A, criacao))
        {
            contexto.AddRange(primeiro, segundo);
            await GravarAsync(contexto, sincrono);
        }

        await using (var contexto = bd.Abrir(bd.A, alteracao))
        {
            var lido = await contexto.Set<RegistoTeste>().SingleAsync(r => r.Id == primeiro.Id, Ct);
            lido.Descricao = "alterado";
            await GravarAsync(contexto, sincrono);
        }

        await using (var contexto = bd.Abrir(bd.A, eliminacao))
        {
            contexto.Remove(await contexto.Set<RegistoTeste>().SingleAsync(r => r.Id == primeiro.Id, Ct));
            await GravarAsync(contexto, sincrono);
        }

        var criados = await LerAsync(bd, criacao);
        Assert.Equal(new[] { primeiro.Id, segundo.Id }.Order(), criados.Select(r => r.EntidadeId!.Value).Order());
        Assert.Single(criados.Select(r => r.Momento).Distinct());
        Assert.All(criados, r => Assert.Equal(("Criacao", "RegistoTeste", (Guid?)bd.A, 1), (r.Accao, r.Entidade, r.EmpresaId, r.Versao)));
        var dados = LeituraDados.Ler(Assert.Single(criados, r => r.EntidadeId == segundo.Id).Dados);
        string[] campos = ["Descricao", "Momento", "MomentoOpcional"];
        Assert.Equal(campos, dados.Select(c => c.Key).Order(StringComparer.Ordinal));
        LeituraDados.Igual("""{"depois":"segundo"}""", dados["Descricao"]!.ToJsonString());

        var alterado = Assert.Single(await LerAsync(bd, alteracao));
        Assert.Equal(("Alteracao", "RegistoTeste", (Guid?)primeiro.Id, (Guid?)bd.A, 1),
            (alterado.Accao, alterado.Entidade, alterado.EntidadeId, alterado.EmpresaId, alterado.Versao));
        LeituraDados.Igual("""{"Descricao":{"antes":"teste","depois":"alterado"}}""", alterado.Dados);

        var eliminado = Assert.Single(await LerAsync(bd, eliminacao));
        Assert.Equal(("Eliminacao", "RegistoTeste", (Guid?)primeiro.Id, (Guid?)bd.A, 1),
            (eliminado.Accao, eliminado.Entidade, eliminado.EntidadeId, eliminado.EmpresaId, eliminado.Versao));
        var antes = LeituraDados.Ler(eliminado.Dados);
        Assert.Equal(campos, antes.Select(c => c.Key).Order(StringComparer.Ordinal));
        LeituraDados.Igual("""{"antes":"alterado"}""", antes["Descricao"]!.ToJsonString());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_EmpresaCriadaEAlterada_RegistoComOSeuId(string sgbd)
    {
        var bd = await BaseAsync(sgbd);
        var (criacao, alteracao) = (NovaAuditoria(), NovaAuditoria());
        var empresa = new Empresa("Empresa C", "PT", Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(), "Africa/Maputo");
        await using (var contexto = bd.Abrir(null, criacao))
        {
            contexto.Add(empresa);
            await contexto.SaveChangesAsync(Ct);
        }

        await using (var contexto = bd.Abrir(empresa.Id, alteracao))
        {
            var lida = await contexto.Set<Empresa>().SingleAsync(e => e.Id == empresa.Id, Ct);
            lida.Nome = "Empresa D";
            await contexto.SaveChangesAsync(Ct);
        }

        var criada = Assert.Single(await LerAsync(bd, criacao));
        Assert.Equal(("Criacao", "Empresa", (Guid?)empresa.Id, (Guid?)empresa.Id), (criada.Accao, criada.Entidade, criada.EntidadeId, criada.EmpresaId));
        var alterada = Assert.Single(await LerAsync(bd, alteracao));
        Assert.Equal(("Alteracao", (Guid?)empresa.Id), (alterada.Accao, alterada.EmpresaId));
        LeituraDados.Igual("""{"Nome":{"antes":"Empresa C","depois":"Empresa D"}}""", alterada.Dados);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_UtilizadorEAcesso_AfectadoId(string sgbd)
    {
        var bd = await BaseAsync(sgbd);
        var (criacao, mudanca, eliminacao) = (NovaAuditoria(), NovaAuditoria(), NovaAuditoria());
        var antigo = new Utilizador("Antigo", NovoEmail());
        var novo = await GravarUtilizadorAsync(bd);
        var perfil = new Perfil($"P{Guid.NewGuid():N}", [], new CatalogoPermissoes(PermissoesBase.Todas));
        var acesso = new Acesso(antigo.Id, perfil.Id);
        var login = new LoginExterno(antigo.Id, "Google", Guid.NewGuid().ToString("N"), null, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));

        await using (var contexto = bd.Abrir(bd.A, criacao))
        {
            contexto.AddRange(antigo, perfil, acesso, login);
            await contexto.SaveChangesAsync(Ct);
        }

        await using (var contexto = bd.Abrir(null, mudanca))
        {
            var lido = await contexto.Set<LoginExterno>().SingleAsync(l => l.Id == login.Id, Ct);
            var momento = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);
            lido.Remover(momento);
            lido.Reactivar(novo.Id, momento);
            await contexto.SaveChangesAsync(Ct);
        }

        await using (var contexto = bd.Abrir(bd.A, eliminacao))
        {
            contexto.Remove(await contexto.Set<Acesso>().SingleAsync(a => a.Id == acesso.Id, Ct));
            await contexto.SaveChangesAsync(Ct);
        }

        var criados = await LerAsync(bd, criacao);
        var doUtilizador = Assert.Single(criados, r => r.EntidadeId == antigo.Id);
        Assert.Equal(("Utilizador", (Guid?)antigo.Id, (Guid?)null), (doUtilizador.Entidade, doUtilizador.AfectadoId, doUtilizador.EmpresaId));
        var doAcesso = Assert.Single(criados, r => r.EntidadeId == acesso.Id);
        Assert.Equal(((Guid?)antigo.Id, (Guid?)bd.A), (doAcesso.AfectadoId, doAcesso.EmpresaId));
        var doLogin = Assert.Single(criados, r => r.EntidadeId == login.Id);
        Assert.Equal(((Guid?)antigo.Id, (Guid?)null), (doLogin.AfectadoId, doLogin.EmpresaId));
        Assert.Null(Assert.Single(criados, r => r.EntidadeId == perfil.Id).AfectadoId);

        var mudado = Assert.Single(await LerAsync(bd, mudanca));
        Assert.Equal((Guid?)novo.Id, mudado.AfectadoId);
        var dono = LeituraDados.Ler(mudado.Dados)["UtilizadorId"]!;
        Assert.Equal(antigo.Id, Guid.Parse(dono["antes"]!.GetValue<string>()));
        Assert.Equal(novo.Id, Guid.Parse(dono["depois"]!.GetValue<string>()));

        Assert.Equal((Guid?)antigo.Id, Assert.Single(await LerAsync(bd, eliminacao)).AfectadoId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_SoVersaoSoCamposForaOuContadorSerie_SemRegisto(string sgbd)
    {
        var bd = await BaseAsync(sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var registo = Assert.Single(await bd.GravarAsync(bd.A, 1));
        var serie = new Serie("FT", Guid.NewGuid().ToString("N")[..10].ToUpperInvariant());
        await using (var contexto = bd.Abrir(bd.A))
        {
            contexto.Add(serie);
            await contexto.SaveChangesAsync(Ct);
        }

        // Cada gravação leva um controlo, que é o único registo que deve ficar.
        var (soVersao, soFora, soContador) = (NovaAuditoria(), NovaAuditoria(), NovaAuditoria());
        var controlos = new[] { new RegistoTeste(), new RegistoTeste(), new RegistoTeste() };

        await using (var contexto = bd.Abrir(bd.A, soVersao))
        {
            contexto.Update(await contexto.Set<RegistoTeste>().SingleAsync(r => r.Id == registo.Id, Ct));
            contexto.Add(controlos[0]);
            await contexto.SaveChangesAsync(Ct);
        }

        await using (var contexto = bd.Abrir(bd.A, soFora))
        {
            var lido = await contexto.Set<Utilizador>().SingleAsync(u => u.Id == utilizador.Id, Ct);
            lido.TentativasFalhadas = 3;
            lido.BloqueadoAte = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
            contexto.Add(controlos[1]);
            await contexto.SaveChangesAsync(Ct);
        }

        await using (var contexto = bd.Abrir(bd.A, soContador))
        {
            contexto.Add(new ContadorSerie(serie.Id, 2026, 1, new DateOnly(2026, 7, 1)));
            contexto.Add(controlos[2]);
            await contexto.SaveChangesAsync(Ct);
        }

        Assert.Equal(controlos[0].Id, Assert.Single(await LerAsync(bd, soVersao)).EntidadeId);
        Assert.Equal(controlos[1].Id, Assert.Single(await LerAsync(bd, soFora)).EntidadeId);
        Assert.Equal(controlos[2].Id, Assert.Single(await LerAsync(bd, soContador)).EntidadeId);
    }

    [Theory]
    [MemberData(nameof(Gravacoes))]
    public async Task SaveChanges_DependentesSeguidos_RegistaCascataENulo(string sgbd, bool carregarDepois)
    {
        var bd = await BaseAsync(sgbd);
        var principal = new RegistoTeste();
        var outro = new RegistoTeste();
        var emCascata = new LinhaTeste { RegistoId = principal.Id };
        var anulada = new LinhaTeste { RegistoId = outro.Id, RegistoOpcionalId = principal.Id };
        await using (var contexto = bd.Abrir(bd.A))
        {
            contexto.AddRange(principal, outro, emCascata, anulada);
            await contexto.SaveChangesAsync(Ct);
        }

        var auditoria = NovaAuditoria();
        await using (var contexto = bd.Abrir(bd.A, auditoria))
        {
            var lido = await contexto.Set<RegistoTeste>().SingleAsync(r => r.Id == principal.Id, Ct);
            Task Carregar() => contexto.Set<LinhaTeste>()
                .Where(l => l.Id == emCascata.Id || l.Id == anulada.Id)
                .LoadAsync(Ct);
            if (!carregarDepois)
            {
                await Carregar();
            }

            contexto.Remove(lido);
            if (carregarDepois)
            {
                await Carregar();
            }

            await contexto.SaveChangesAsync(Ct);
        }

        var registos = await LerAsync(bd, auditoria);
        Assert.Equal(3, registos.Count);
        Assert.Equal("Eliminacao", Assert.Single(registos, r => r.EntidadeId == principal.Id).Accao);
        Assert.Equal("Eliminacao", Assert.Single(registos, r => r.EntidadeId == emCascata.Id).Accao);
        var nulo = Assert.Single(registos, r => r.EntidadeId == anulada.Id);
        Assert.Equal("Alteracao", nulo.Accao);
        LeituraDados.Igual(
            new JsonObject { ["RegistoOpcionalId"] = new JsonObject { ["antes"] = principal.Id, ["depois"] = null } }.ToJsonString(),
            nulo.Dados);
    }

    [Theory]
    [MemberData(nameof(Falhas))]
    public async Task SaveChanges_FalhaENovaTentativa_UmSoRegisto(string sgbd, Falha falha)
    {
        var bd = await BaseAsync(sgbd);
        var registo = Assert.Single(await bd.GravarAsync(bd.A, 1));
        var existente = await GravarUtilizadorAsync(bd);
        var auditoria = NovaAuditoria();
        await using var contexto = bd.Abrir(bd.A, auditoria);
        var lido = await contexto.Set<RegistoTeste>().SingleAsync(r => r.Id == registo.Id, Ct);
        lido.Descricao = "alterado";

        switch (falha)
        {
            case Falha.Conflito:
                await using (var rival = bd.Abrir(bd.A))
                {
                    var deRival = await rival.Set<RegistoTeste>().SingleAsync(r => r.Id == registo.Id, Ct);
                    deRival.Descricao = "rival";
                    await rival.SaveChangesAsync(Ct);
                }

                await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => contexto.SaveChangesAsync(Ct));
                ExigirSemRegistosPendentes(contexto);
                await contexto.Entry(lido).ReloadAsync(Ct);
                lido.Descricao = "alterado";
                break;

            case Falha.Isolamento:
                var deB = await contexto.Set<Empresa>().SingleAsync(e => e.Id == bd.B, Ct);
                deB.Nome = "Não é a activa";
                await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(Ct));
                ExigirSemRegistosPendentes(contexto);
                contexto.Entry(deB).State = EntityState.Detached;
                break;

            case Falha.ErroDaBase:
                var repetido = contexto.Add(new Utilizador("Outra", existente.Email));
                await Assert.ThrowsAnyAsync<DbUpdateException>(() => contexto.SaveChangesAsync(Ct));
                ExigirSemRegistosPendentes(contexto);
                repetido.State = EntityState.Detached;
                break;

            default:
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => contexto.SaveChangesAsync(new CancellationToken(canceled: true)));
                ExigirSemRegistosPendentes(contexto);
                break;
        }

        await contexto.SaveChangesAsync(Ct);

        Assert.Equal(registo.Id, Assert.Single(await LerAsync(bd, auditoria)).EntidadeId);
    }

    [Theory]
    [MemberData(nameof(Gravacoes))]
    public async Task SaveChanges_SemAceitarAlteracoes_NovaGravacaoUmSoRegisto(string sgbd, bool sincrono)
    {
        var bd = await BaseAsync(sgbd);
        var auditoria = NovaAuditoria();
        await using var contexto = bd.Abrir(bd.A, auditoria);
        var registo = new RegistoTeste();
        contexto.Add(registo);
        await using (var transaccao = await contexto.Database.BeginTransactionAsync(Ct))
        {
            if (sincrono)
            {
                contexto.SaveChanges(acceptAllChangesOnSuccess: false);
            }
            else
            {
                await contexto.SaveChangesAsync(acceptAllChangesOnSuccess: false, Ct);
            }

            ExigirSemRegistosPendentes(contexto);
            await transaccao.RollbackAsync(Ct);
        }

        await GravarAsync(contexto, sincrono);

        Assert.Equal(registo.Id, Assert.Single(await LerAsync(bd, auditoria)).EntidadeId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_TransaccaoRevertida_SemRegistos(string sgbd)
    {
        var bd = await BaseAsync(sgbd);
        var auditoria = NovaAuditoria();
        await using (var contexto = bd.Abrir(bd.A, auditoria))
        {
            await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
            contexto.Add(new RegistoTeste());
            await contexto.SaveChangesAsync(Ct);

            // Lido dentro da transacção: o registo foi gravado nela.
            Assert.Equal(1, await contexto.Set<RegistoAuditoria>().IgnoreQueryFilters().AsNoTracking()
                .CountAsync(r => r.Correlacao == auditoria.Correlacao, Ct));
            await transaccao.RollbackAsync(Ct);
        }

        Assert.Empty(await LerAsync(bd, auditoria));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Registar_ComAlteracao_GravaNaMesmaGravacao(string sgbd)
    {
        var bd = await BaseAsync(sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);
        var auditoria = new ContextoAuditoria(new RelogioQueAvanca())
        {
            AutorId = Guid.CreateVersion7(),
            Ip = "203.0.113.5",
            Origem = OrigemAuditoria.Api,
        };
        var (afectado, outroAfectado) = (utilizador.Id, Guid.CreateVersion7());

        await using (var contexto = bd.Abrir(bd.A, auditoria))
        {
            var lido = await contexto.Set<Utilizador>().SingleAsync(u => u.Id == utilizador.Id, Ct);
            lido.Nome = "Nome alterado";
            GestorAuditoria.Registar(contexto, AccaoProva, afectado, bd.A, ("Texto", "abc"), ("Numero", 7), ("Nulo", null));
            GestorAuditoria.Registar(contexto, "Seguranca.OutraProva", outroAfectado, null);
            await contexto.SaveChangesAsync(Ct);
        }

        var registos = await LerAsync(bd, auditoria);
        Assert.Equal(3, registos.Count);
        Assert.Single(registos.Select(r => r.Momento).Distinct());
        Assert.All(registos, r => Assert.Equal((auditoria.AutorId, "203.0.113.5", "Api", 1), (r.AutorId, r.Ip, r.Origem, r.Versao)));
        var alteracao = Assert.Single(registos, r => r.Accao == "Alteracao");
        Assert.Equal(((Guid?)utilizador.Id, (Guid?)null), (alteracao.EntidadeId, alteracao.EmpresaId));

        var comEmpresa = Assert.Single(registos, r => r.Accao == AccaoProva);
        Assert.Equal(((Guid?)afectado, (Guid?)bd.A, (string?)null, (Guid?)null), (comEmpresa.AfectadoId, comEmpresa.EmpresaId, comEmpresa.Entidade, comEmpresa.EntidadeId));
        LeituraDados.Igual("""{"Texto":"abc","Numero":7,"Nulo":null}""", comEmpresa.Dados);

        var semEmpresa = Assert.Single(registos, r => r.Accao == "Seguranca.OutraProva");
        Assert.Equal(((Guid?)outroAfectado, (Guid?)null, (string?)null, (Guid?)null), (semEmpresa.AfectadoId, semEmpresa.EmpresaId, semEmpresa.Entidade, semEmpresa.EntidadeId));
        Assert.Equal("{}", semEmpresa.Dados);
    }

    [Theory]
    [MemberData(nameof(GravacoesDesfeitas))]
    public async Task Registar_GravacaoFalhadaOuRevertida_SemEvento(string sgbd, Desfeita desfeita)
    {
        var bd = await BaseAsync(sgbd);
        var registo = Assert.Single(await bd.GravarAsync(bd.A, 1));
        var auditoria = NovaAuditoria();
        await using var contexto = bd.Abrir(bd.A, auditoria);
        var lido = await contexto.Set<RegistoTeste>().SingleAsync(r => r.Id == registo.Id, Ct);
        lido.Descricao = "alterado";
        GestorAuditoria.Registar(contexto, AccaoProva, null, bd.A);

        if (desfeita == Desfeita.Conflito)
        {
            await using (var rival = bd.Abrir(bd.A))
            {
                var deRival = await rival.Set<RegistoTeste>().SingleAsync(r => r.Id == registo.Id, Ct);
                deRival.Descricao = "rival";
                await rival.SaveChangesAsync(Ct);
            }

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => contexto.SaveChangesAsync(Ct));
            ExigirSemRegistosPendentes(contexto);
            await contexto.Entry(lido).ReloadAsync(Ct);
            lido.Descricao = "alterado";
        }
        else
        {
            await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
            await contexto.SaveChangesAsync(acceptAllChangesOnSuccess: false, Ct);
            ExigirSemRegistosPendentes(contexto);
            await transaccao.RollbackAsync(Ct);
        }

        await contexto.SaveChangesAsync(Ct);
        Assert.DoesNotContain(await LerAsync(bd, auditoria), r => r.Accao == AccaoProva);

        GestorAuditoria.Registar(contexto, AccaoProva, null, bd.A);
        await contexto.SaveChangesAsync(Ct);

        Assert.Single(await LerAsync(bd, auditoria), r => r.Accao == AccaoProva);
    }

    [Theory]
    [MemberData(nameof(EventosRecusados))]
    public async Task Registar_Invalido_LancaSemAcrescentar(string sgbd, EventoRecusado caso)
    {
        var bd = await BaseAsync(sgbd);
        await using var contexto = bd.Abrir(caso == EventoRecusado.SemEmpresaActiva ? null : bd.A);
        void Registar(string accao, Guid? empresa, params (string Nome, object? Valor)[] dados) =>
            GestorAuditoria.Registar(contexto, accao, null, empresa, dados);

        switch (caso)
        {
            case EventoRecusado.CodigoCriacao:
                Assert.Throws<ArgumentException>(() => Registar("Criacao", null));
                break;
            case EventoRecusado.CodigoEmMinusculas:
                Assert.Throws<ArgumentException>(() => Registar("seguranca.Prova", null));
                break;
            case EventoRecusado.CodigoComTresPartes:
                Assert.Throws<ArgumentException>(() => Registar("A.B.C", null));
                break;
            case EventoRecusado.EmpresaQueNaoEActiva:
                Assert.Throws<InvalidOperationException>(() => Registar(AccaoProva, bd.B));
                break;
            case EventoRecusado.SemEmpresaActiva:
                Assert.Throws<InvalidOperationException>(() => Registar(AccaoProva, bd.A));
                break;
            default:
                // Um campo válido antes do recusado: nada pode ficar acrescentado a meio.
                Assert.Throws<NotSupportedException>(() => Registar(AccaoProva, null, ("Texto", "abc"), ("Bytes", new byte[] { 1, 2 })));
                break;
        }

        Assert.Empty(contexto.ChangeTracker.Entries());
    }

    // Um instante diferente em cada leitura: só quem o lê uma vez dá o mesmo Momento a toda a gravação.
    private sealed class RelogioQueAvanca : TimeProvider
    {
        private DateTimeOffset _agora = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _agora = _agora.AddSeconds(1);
    }
}

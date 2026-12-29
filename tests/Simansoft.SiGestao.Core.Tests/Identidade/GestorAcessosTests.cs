using System.Runtime.CompilerServices;

using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Tests.Auditoria;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class GestorAcessosTests(ContentoresSgbd contentores)
{
    public enum Operacao
    {
        CriarAdministrador,
        Dar,
        Mudar,
        Retirar,
        Alterar,
        ApagarPerfil,
    }

    public enum CasoApagarPerfil
    {
        Administrador,
        ComAcesso,
        ComPendente,
        ComPendenteExpirado,
        NaoCabe,
        Inexistente,
        DeOutraEmpresa,
    }

    public enum Escrita
    {
        Mudar,
        Retirar,
    }

    public enum DarCabe
    {
        ItDaAcessosGerir,
        ItDaConsulta,
        ItDaIt,
        AdministradorDaAdministrador,
        AdministradorDaCompleto,
    }

    public enum DarNaoCabe
    {
        ItDaGerirEPerfis,
        ItDaAdministrador,
        CompletoDaAdministrador,
    }

    public enum Inexistente
    {
        Perfil,
        PerfilDeOutraEmpresa,
        Utilizador,
    }

    public enum MudarNaoCabe
    {
        ItMudaAdministradorParaConsulta,
        ItMudaConsultaParaAdministrador,
        ItMudaOSeuParaAdministrador,
        ItMudaOSeuParaPerfisGerir,
    }

    public enum RetirarNaoCabe
    {
        Administrador,
        ComPerfisGerir,
    }

    public enum RetirarCabe
    {
        Outro,
        Proprio,
    }

    public enum Tentativa
    {
        Desactivar,
        RetirarMarca,
        Ambos,
    }

    public enum SemPerda
    {
        SoNomeDeAdministradorActivo,
        AdministradorInactivoPerdeMarca,
        AdministradorInactivoReactivado,
        NormalRecebeMarca,
    }

    public enum Bloqueio
    {
        ComBloqueio,
        SemBloqueio,
    }

    internal const string SemTransaccao = "O GestorAcessos exige uma transacção activa.";
    internal const string Pendentes = "O GestorAcessos exige um contexto sem alterações pendentes.";
    internal const string SemEmpresa = "Não há empresa activa para gerir acessos.";
    internal const string JaTemAdministrador = "A empresa activa já tem perfil Administrador.";
    internal const string JaTemAcesso = "O utilizador já tem acesso à empresa activa.";
    internal const string UltimoAdministrador = "A empresa tem de ficar com pelo menos um acesso com o perfil Administrador.";
    internal const string UltimoAdministradorInstalacao = "A instalação tem de ficar com pelo menos um administrador activo.";
    internal const string UtilizadorInexistente = "O utilizador não existe.";
    internal const string PerfilInexistente = "O perfil não existe na empresa activa.";
    internal const string AcessoInexistente = "O acesso não existe na empresa activa.";
    internal const string SemAcesso = "O autor não tem acesso à empresa activa.";
    internal const string NaoCabe = "O perfil não cabe nas permissões do autor.";
    internal const string AcessoAlterado = "O acesso foi alterado entretanto; leia-o de novo.";
    internal const string UtilizadorAlterado = "O utilizador foi alterado entretanto; leia-o de novo.";

    internal const string PerfilAdministradorNaoSeApaga = "O perfil Administrador não se apaga.";
    internal const string PerfilTemAcessos = "O perfil tem acessos.";
    internal const string PerfilTemConvites = "O perfil tem convites pendentes.";

    private const string Gerir = "Acessos.Gerir";
    private const string Redefinir = "Utilizadores.RedefinirPalavraPasse";

    private static readonly string[] Quatro = ["Empresa.Alterar", "Perfis.Gerir", Gerir, Redefinir];

    internal static readonly RelogioFixo Relogio = new(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero));

    private static readonly CatalogoPermissoes Catalogo = new(PermissoesBase.Todas);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static IEnumerable<TheoryDataRow<string, DarCabe>> CasosDarCabe =>
        Sgbds.Com(DarCabe.ItDaAcessosGerir, DarCabe.ItDaConsulta, DarCabe.ItDaIt, DarCabe.AdministradorDaAdministrador, DarCabe.AdministradorDaCompleto);

    public static IEnumerable<TheoryDataRow<string, DarNaoCabe>> CasosDarNaoCabe =>
        Sgbds.Com(DarNaoCabe.ItDaGerirEPerfis, DarNaoCabe.ItDaAdministrador, DarNaoCabe.CompletoDaAdministrador);

    public static IEnumerable<TheoryDataRow<string, Inexistente>> CasosInexistente =>
        Sgbds.Com(Inexistente.Perfil, Inexistente.PerfilDeOutraEmpresa, Inexistente.Utilizador);

    public static IEnumerable<TheoryDataRow<string, Inexistente>> CasosPerfilInexistente =>
        Sgbds.Com(Inexistente.Perfil, Inexistente.PerfilDeOutraEmpresa);

    public static IEnumerable<TheoryDataRow<string, MudarNaoCabe>> CasosMudarNaoCabe =>
        Sgbds.Com(
            MudarNaoCabe.ItMudaAdministradorParaConsulta,
            MudarNaoCabe.ItMudaConsultaParaAdministrador,
            MudarNaoCabe.ItMudaOSeuParaAdministrador,
            MudarNaoCabe.ItMudaOSeuParaPerfisGerir);

    public static IEnumerable<TheoryDataRow<string, RetirarNaoCabe>> CasosRetirarNaoCabe =>
        Sgbds.Com(RetirarNaoCabe.Administrador, RetirarNaoCabe.ComPerfisGerir);

    public static IEnumerable<TheoryDataRow<string, RetirarCabe>> CasosRetirarCabe =>
        Sgbds.Com(RetirarCabe.Outro, RetirarCabe.Proprio);

    public static IEnumerable<TheoryDataRow<string, Escrita>> CasosEscrita =>
        Sgbds.Com(Escrita.Mudar, Escrita.Retirar);

    public static IEnumerable<TheoryDataRow<string, Tentativa>> CasosTentativa =>
        Sgbds.Com(Tentativa.Desactivar, Tentativa.RetirarMarca, Tentativa.Ambos);

    public static IEnumerable<TheoryDataRow<string, Tentativa>> CasosDesactivarOuRetirarMarca =>
        Sgbds.Com(Tentativa.Desactivar, Tentativa.RetirarMarca);

    public static IEnumerable<TheoryDataRow<string, SemPerda>> CasosSemPerda =>
        Sgbds.Com(SemPerda.SoNomeDeAdministradorActivo, SemPerda.AdministradorInactivoPerdeMarca, SemPerda.AdministradorInactivoReactivado, SemPerda.NormalRecebeMarca);

    public static IEnumerable<TheoryDataRow<string, Bloqueio>> CasosBloqueio =>
        Sgbds.Com(Bloqueio.ComBloqueio, Bloqueio.SemBloqueio);

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosOperacao =>
        Sgbds.Com(Operacao.CriarAdministrador, Operacao.Dar, Operacao.Mudar, Operacao.Retirar, Operacao.Alterar, Operacao.ApagarPerfil);

    public static IEnumerable<TheoryDataRow<string, CasoApagarPerfil>> CasosApagarPerfil =>
        Sgbds.Com(
            CasoApagarPerfil.Administrador,
            CasoApagarPerfil.ComAcesso,
            CasoApagarPerfil.ComPendente,
            CasoApagarPerfil.ComPendenteExpirado,
            CasoApagarPerfil.NaoCabe,
            CasoApagarPerfil.Inexistente,
            CasoApagarPerfil.DeOutraEmpresa);

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosDarMudarRetirar =>
        Sgbds.Com(Operacao.Dar, Operacao.Mudar, Operacao.Retirar);

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosOperacaoDeAcessos =>
        Sgbds.Com(Operacao.CriarAdministrador, Operacao.Dar, Operacao.Mudar, Operacao.Retirar, Operacao.ApagarPerfil);

    internal static async Task<Utilizador> GravarUtilizadorAsync(BaseTeste bd, string nome = "Ana", bool administradorInstalacao = false, bool activo = true, bool emailConfirmado = false)
    {
        var utilizador = new Utilizador(nome, $"{Guid.NewGuid():N}@exemplo.test", administradorInstalacao) { Activo = activo, EmailConfirmado = emailConfirmado };
        await using var contexto = bd.Abrir(null);
        contexto.Add(utilizador);
        await contexto.SaveChangesAsync(Ct);
        return utilizador;
    }

    internal static async Task<Perfil> GravarPerfilAsync(BaseTeste bd, Guid empresa, string nome, params string[] codigos)
    {
        var perfil = new Perfil(nome, codigos, Catalogo);
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(perfil);
        await contexto.SaveChangesAsync(Ct);
        return perfil;
    }

    // Grava o acesso directamente, sem passar pelo gestor.
    internal static async Task<Acesso> GravarAcessoAsync(BaseTeste bd, Guid empresa, Guid utilizadorId, Guid perfilId)
    {
        var acesso = new Acesso(utilizadorId, perfilId);
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(acesso);
        await contexto.SaveChangesAsync(Ct);
        return acesso;
    }

    // Grava o convite directamente, sem passar pelo gestor; o relógio dá o instante de criação (e, por isso, a expiração).
    internal static async Task<Convite> GravarConviteAsync(
        BaseTeste bd, Guid empresa, string email, Guid perfilId, Guid convidadoPorId, EstadoConvite estado = EstadoConvite.Pendente, TimeProvider? relogio = null)
    {
        var convite = new Convite(email, perfilId, convidadoPorId, relogio ?? Relogio) { Estado = estado };
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(convite);
        await contexto.SaveChangesAsync(Ct);
        return convite;
    }

    // Um utilizador novo com acesso à empresa, com o perfil dado.
    internal static async Task<Acesso> NovoAcessoAsync(BaseTeste bd, Guid empresa, Guid perfilId, string nome = "Utilizador")
    {
        var utilizador = await GravarUtilizadorAsync(bd, nome);
        return await GravarAcessoAsync(bd, empresa, utilizador.Id, perfilId);
    }

    /// <summary>Empresa com o Administrador (criado pelo gestor, com o utilizador «Admin»), o perfil «IT» e o perfil «Consulta».</summary>
    internal static async Task<Cenario> CriarCenarioAsync(BaseTeste bd, Guid empresa)
    {
        var admin = await GravarUtilizadorAsync(bd, "Admin");
        var acesso = await ExecutarAsync(bd, empresa, c => GestorAcessos.CriarPerfilAdministradorAsync(c, admin.Id, Ct));
        var it = await GravarPerfilAsync(bd, empresa, "IT", Gerir, Redefinir);
        var consulta = await GravarPerfilAsync(bd, empresa, "Consulta");
        return new Cenario(admin, acesso, acesso.PerfilId, it.Id, consulta.Id);
    }

    // Opera numa transacção própria, com commit.
    internal static async Task<T> ExecutarAsync<T>(BaseTeste bd, Guid? empresa, Func<ContextoTeste, Task<T>> operacao)
    {
        await using var contexto = bd.Abrir(empresa);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
        var resultado = await operacao(contexto);
        await transaccao.CommitAsync(Ct);
        return resultado;
    }

    internal static async Task ConfirmarAsync(BaseTeste bd, Guid? empresa, Func<ContextoTeste, Task> operacao)
    {
        await using var contexto = bd.Abrir(empresa);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
        await operacao(contexto);
        await transaccao.CommitAsync(Ct);
    }

    internal static async Task<List<T>> LerAsync<T>(BaseTeste bd)
        where T : class
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<T>().IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct);
    }

    // Retrato da identidade (acessos, utilizadores, perfis e permissões), para provar que uma recusa não mudou nada.
    internal static async Task<string[]> LerEstadoAsync(BaseTeste bd)
    {
        var acessos = (await LerAsync<Acesso>(bd)).Select(a => $"A {a.Id} {a.EmpresaId} {a.UtilizadorId} {a.PerfilId} {a.Versao}");
        var utilizadores = (await LerAsync<Utilizador>(bd))
            .Select(u => $"U {u.Id} {u.Nome} {u.Activo} {u.AdministradorInstalacao} {u.CarimboSeguranca} {u.Versao}");
        var perfis = (await LerAsync<Perfil>(bd)).Select(p => $"P {p.Id} {p.EmpresaId} {p.Nome} {p.Administrador} {p.Versao}");
        var permissoes = (await LerAsync<PerfilPermissao>(bd)).Select(p => $"PP {p.Id} {p.PerfilId} {p.Permissao} {p.Versao}");
        var convites = (await LerAsync<Convite>(bd))
            .Select(c => $"C {c.Id} {c.EmpresaId} {c.EmailNormalizado} {c.PerfilId} {c.Estado} {c.ExpiraEm:O} {c.Versao}");
        return [.. acessos.Concat(utilizadores).Concat(perfis).Concat(permissoes).Concat(convites).Order(StringComparer.Ordinal)];
    }

    // Entidade (por identidade de objecto) e estado de cada entrada seguida, depois de DetectChanges.
    private static string[] RetratoDoChangeTracker(ContextoTeste contexto)
    {
        contexto.ChangeTracker.DetectChanges();
        return [.. contexto.ChangeTracker.Entries()
            .Select(e => $"{e.Entity.GetType().Name} {RuntimeHelpers.GetHashCode(e.Entity)} {e.State}")
            .Order(StringComparer.Ordinal)];
    }

    // Opera numa transacção que se desfaz no fim e devolve a excepção. Confere:
    // - o retrato do ChangeTracker igual ao de antes da operação (depois de «preparar»): o gestor não deixa seguido nada que lá não estivesse;
    // - o estado da base igual ao de antes: com transacção, esta asserção só prova que nada ficou confirmado (a transacção é desfeita antes de ler);
    //   sem transacção, prova que a operação não gravou nada.
    internal static async Task<TEx> RecusarAsync<TEx>(
        BaseTeste bd, Guid? empresa, Func<ContextoTeste, Task> operacao, bool comTransaccao = true, Action<ContextoTeste>? preparar = null)
        where TEx : Exception
    {
        var antes = await LerEstadoAsync(bd);
        TEx ex;
        await using (var contexto = bd.Abrir(empresa))
        {
            await using var transaccao = comTransaccao ? await contexto.Database.BeginTransactionAsync(Ct) : null;
            preparar?.Invoke(contexto);
            var retratoAntes = RetratoDoChangeTracker(contexto);
            ex = await Assert.ThrowsAsync<TEx>(() => operacao(contexto));
            Assert.Equal(retratoAntes, RetratoDoChangeTracker(contexto));
        }

        Assert.Equal(antes, await LerEstadoAsync(bd));
        return ex;
    }

    internal static void AssertArgumento(ArgumentException ex, string parametro, string mensagem)
    {
        Assert.Equal(parametro, ex.ParamName);
        Assert.StartsWith(mensagem, ex.Message, StringComparison.Ordinal);
    }

    // Opera sobre um acesso: muda-o para o perfil dado (com a versão 1) ou retira-o.
    internal static Task EscreverAsync(ContextoTeste contexto, Escrita escrita, Guid autorId, Guid acessoId, Guid perfilId) =>
        escrita == Escrita.Mudar
            ? GestorAcessos.MudarAcessoAsync(contexto, autorId, acessoId, 1, perfilId, Ct)
            : GestorAcessos.RetirarAcessoAsync(contexto, autorId, acessoId, Ct);

    private static async Task<(Cenario Cen, Acesso Alvo, Utilizador Livre)> PrepararOperacaoAsync(BaseTeste bd)
    {
        var cen = await CriarCenarioAsync(bd, bd.A);
        var alvo = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Alvo");
        var livre = await GravarUtilizadorAsync(bd, "Livre");
        return (cen, alvo, livre);
    }

    private static Task ChamarAsync(ContextoTeste contexto, Operacao operacao, Cenario cen, Acesso alvo, Utilizador livre) =>
        operacao switch
        {
            Operacao.CriarAdministrador => GestorAcessos.CriarPerfilAdministradorAsync(contexto, livre.Id, Ct),
            Operacao.Dar => GestorAcessos.DarAcessoAsync(contexto, cen.Admin.Id, livre.Id, cen.PerfilConsulta, Ct),
            Operacao.Mudar => GestorAcessos.MudarAcessoAsync(contexto, cen.Admin.Id, alvo.Id, 1, cen.PerfilIt, Ct),
            Operacao.Retirar => GestorAcessos.RetirarAcessoAsync(contexto, cen.Admin.Id, alvo.Id, Ct),
            Operacao.ApagarPerfil => GestorAcessos.ApagarPerfilAsync(contexto, cen.Admin.Id, cen.PerfilIt, Ct),
            _ => GestorAcessos.AlterarUtilizadorAsync(contexto, livre.Id, 1, "Novo", false, false, Ct),
        };

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarPerfilAdministradorAsync_EmpresaSemAdministrador_GravaPerfilEAcesso(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd);

        var devolvido = await ExecutarAsync(bd, bd.A, c => GestorAcessos.CriarPerfilAdministradorAsync(c, utilizador.Id, Ct));

        var perfil = Assert.Single(await LerAsync<Perfil>(bd));
        Assert.Equal(("Administrador", true, 1, bd.A), (perfil.Nome, perfil.Administrador, perfil.Versao, perfil.EmpresaId));
        Assert.Empty(await LerAsync<PerfilPermissao>(bd));
        var acesso = Assert.Single(await LerAsync<Acesso>(bd));
        Assert.Equal((utilizador.Id, perfil.Id, 1, bd.A), (acesso.UtilizadorId, acesso.PerfilId, acesso.Versao, acesso.EmpresaId));
        Assert.Equal(acesso.Id, devolvido.Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarPerfilAdministradorAsync_EmpresaJaTemAdministrador_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var outro = await GravarUtilizadorAsync(bd, "Outro");

        var ex = await RecusarAsync<InvalidOperationException>(bd, bd.A, c => GestorAcessos.CriarPerfilAdministradorAsync(c, outro.Id, Ct));

        Assert.Equal(JaTemAdministrador, ex.Message);
        Assert.Single(await LerAsync<Perfil>(bd), p => p.Administrador);
        Assert.Equal(cen.AcessoAdmin.Id, Assert.Single(await LerAsync<Acesso>(bd)).Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarPerfilAdministradorAsync_UtilizadorInexistente_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);

        var ex = await RecusarAsync<ArgumentException>(bd, bd.A, c => GestorAcessos.CriarPerfilAdministradorAsync(c, Guid.CreateVersion7(), Ct));

        AssertArgumento(ex, "utilizadorId", UtilizadorInexistente);
        Assert.Empty(await LerAsync<Perfil>(bd));
        Assert.Empty(await LerAsync<Acesso>(bd));
    }

    [Theory]
    [MemberData(nameof(CasosDarCabe))]
    public async Task DarAcessoAsync_PerfilQueCabeNoAutor_Grava(string sgbd, DarCabe caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var completo = await GravarPerfilAsync(bd, bd.A, "Completo", Quatro);
        var apenasGerir = await GravarPerfilAsync(bd, bd.A, "Gerir", Gerir);
        var autorIt = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor");
        var alvo = await GravarUtilizadorAsync(bd, "Alvo");
        var (autorId, perfilId) = caso switch
        {
            DarCabe.ItDaAcessosGerir => (autorIt.UtilizadorId, apenasGerir.Id),
            DarCabe.ItDaConsulta => (autorIt.UtilizadorId, cen.PerfilConsulta),
            DarCabe.ItDaIt => (autorIt.UtilizadorId, cen.PerfilIt),
            DarCabe.AdministradorDaAdministrador => (cen.Admin.Id, cen.PerfilAdministrador),
            _ => (cen.Admin.Id, completo.Id),
        };

        var devolvido = await ExecutarAsync(bd, bd.A, c => GestorAcessos.DarAcessoAsync(c, autorId, alvo.Id, perfilId, Ct));

        var gravado = Assert.Single(await LerAsync<Acesso>(bd), a => a.UtilizadorId == alvo.Id);
        Assert.Equal((perfilId, bd.A, 1), (gravado.PerfilId, gravado.EmpresaId, gravado.Versao));
        Assert.Equal(gravado.Id, devolvido.Id);
    }

    [Theory]
    [MemberData(nameof(CasosDarNaoCabe))]
    public async Task DarAcessoAsync_PerfilQueNaoCabeNoAutor_LancaUnauthorizedAccessException(string sgbd, DarNaoCabe caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var gerirEPerfis = await GravarPerfilAsync(bd, bd.A, "GerirEPerfis", Gerir, "Perfis.Gerir");
        var completo = await GravarPerfilAsync(bd, bd.A, "Completo", Quatro);
        var autorIt = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor IT");
        var autorCompleto = await NovoAcessoAsync(bd, bd.A, completo.Id, "Autor completo");
        var alvo = await GravarUtilizadorAsync(bd, "Alvo");
        var (autorId, perfilId) = caso switch
        {
            DarNaoCabe.ItDaGerirEPerfis => (autorIt.UtilizadorId, gerirEPerfis.Id),
            DarNaoCabe.ItDaAdministrador => (autorIt.UtilizadorId, cen.PerfilAdministrador),
            _ => (autorCompleto.UtilizadorId, cen.PerfilAdministrador),
        };

        var ex = await RecusarAsync<UnauthorizedAccessException>(bd, bd.A, c => GestorAcessos.DarAcessoAsync(c, autorId, alvo.Id, perfilId, Ct));

        Assert.Equal(NaoCabe, ex.Message);
        Assert.DoesNotContain(await LerAsync<Acesso>(bd), a => a.UtilizadorId == alvo.Id);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DarAcessoAsync_UtilizadorJaTemAcesso_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var existente = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Existente");

        var ex = await RecusarAsync<InvalidOperationException>(
            bd, bd.A, c => GestorAcessos.DarAcessoAsync(c, cen.Admin.Id, existente.UtilizadorId, cen.PerfilIt, Ct));

        Assert.Equal(JaTemAcesso, ex.Message);
        Assert.Equal(cen.PerfilConsulta, Assert.Single(await LerAsync<Acesso>(bd), a => a.UtilizadorId == existente.UtilizadorId).PerfilId);
    }

    [Theory]
    [MemberData(nameof(CasosInexistente))]
    public async Task DarAcessoAsync_PerfilOuUtilizadorInexistente_LancaArgumentException(string sgbd, Inexistente caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var deB = await GravarPerfilAsync(bd, bd.B, "Consulta");
        var alvo = await GravarUtilizadorAsync(bd, "Alvo");
        var (utilizadorId, perfilId, parametro, mensagem) = caso switch
        {
            Inexistente.Perfil => (alvo.Id, Guid.CreateVersion7(), "perfilId", PerfilInexistente),
            Inexistente.PerfilDeOutraEmpresa => (alvo.Id, deB.Id, "perfilId", PerfilInexistente),
            _ => (Guid.CreateVersion7(), cen.PerfilConsulta, "utilizadorId", UtilizadorInexistente),
        };

        var ex = await RecusarAsync<ArgumentException>(bd, bd.A, c => GestorAcessos.DarAcessoAsync(c, cen.Admin.Id, utilizadorId, perfilId, Ct));

        AssertArgumento(ex, parametro, mensagem);
        Assert.Single(await LerAsync<Acesso>(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DarAcessoAsync_AutorSemAcessoNaEmpresa_LancaUnauthorizedAccessException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var consultaDeB = await GravarPerfilAsync(bd, bd.B, "Consulta");
        var autor = await NovoAcessoAsync(bd, bd.B, consultaDeB.Id, "Autor");
        var alvo = await GravarUtilizadorAsync(bd, "Alvo");

        var ex = await RecusarAsync<UnauthorizedAccessException>(
            bd, bd.A, c => GestorAcessos.DarAcessoAsync(c, autor.UtilizadorId, alvo.Id, cen.PerfilConsulta, Ct));

        Assert.Equal(SemAcesso, ex.Message);
        Assert.DoesNotContain(await LerAsync<Acesso>(bd), a => a.UtilizadorId == alvo.Id);
    }

    [Theory]
    [MemberData(nameof(CasosMudarNaoCabe))]
    public async Task MudarAcessoAsync_PerfilQueNaoCabe_LancaUnauthorizedAccessException(string sgbd, MudarNaoCabe caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var perfisGerir = await GravarPerfilAsync(bd, bd.A, "PerfisGerir", "Perfis.Gerir");
        var autor = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor");
        var outro = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Outro");
        var (acessoId, perfilId) = caso switch
        {
            MudarNaoCabe.ItMudaAdministradorParaConsulta => (cen.AcessoAdmin.Id, cen.PerfilConsulta),
            MudarNaoCabe.ItMudaConsultaParaAdministrador => (outro.Id, cen.PerfilAdministrador),
            MudarNaoCabe.ItMudaOSeuParaAdministrador => (autor.Id, cen.PerfilAdministrador),
            _ => (autor.Id, perfisGerir.Id),
        };

        var ex = await RecusarAsync<UnauthorizedAccessException>(
            bd, bd.A, c => GestorAcessos.MudarAcessoAsync(c, autor.UtilizadorId, acessoId, 1, perfilId, Ct));

        Assert.Equal(NaoCabe, ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosRetirarNaoCabe))]
    public async Task RetirarAcessoAsync_PerfilQueNaoCabe_LancaUnauthorizedAccessException(string sgbd, RetirarNaoCabe caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var perfisGerir = await GravarPerfilAsync(bd, bd.A, "PerfisGerir", "Perfis.Gerir");
        var autor = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor");
        var comPerfisGerir = await NovoAcessoAsync(bd, bd.A, perfisGerir.Id, "Com Perfis.Gerir");
        var acessoId = caso == RetirarNaoCabe.Administrador ? cen.AcessoAdmin.Id : comPerfisGerir.Id;

        var ex = await RecusarAsync<UnauthorizedAccessException>(
            bd, bd.A, c => GestorAcessos.RetirarAcessoAsync(c, autor.UtilizadorId, acessoId, Ct));

        Assert.Equal(NaoCabe, ex.Message);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarAcessoAsync_PerfilQueCabe_GravaComVersaoSeguinte(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var apenasGerir = await GravarPerfilAsync(bd, bd.A, "Gerir", Gerir);
        var autor = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor");
        var alvo = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Alvo");

        var devolvido = await ExecutarAsync(bd, bd.A, c => GestorAcessos.MudarAcessoAsync(c, autor.UtilizadorId, alvo.Id, 1, apenasGerir.Id, Ct));

        var acessos = await LerAsync<Acesso>(bd);
        var mudado = Assert.Single(acessos, a => a.Id == alvo.Id);
        Assert.Equal((apenasGerir.Id, 2), (mudado.PerfilId, mudado.Versao));
        Assert.Equal(alvo.Id, devolvido.Id);
        Assert.Equal(cen.PerfilIt, Assert.Single(acessos, a => a.Id == autor.Id).PerfilId);
    }

    [Theory]
    [MemberData(nameof(CasosRetirarCabe))]
    public async Task RetirarAcessoAsync_PerfilQueCabe_Apaga(string sgbd, RetirarCabe caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var autor = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor");
        var outro = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Outro");
        var alvoId = caso == RetirarCabe.Outro ? outro.Id : autor.Id;

        await ConfirmarAsync(bd, bd.A, c => GestorAcessos.RetirarAcessoAsync(c, autor.UtilizadorId, alvoId, Ct));

        var acessos = await LerAsync<Acesso>(bd);
        Assert.DoesNotContain(acessos, a => a.Id == alvoId);
        Assert.Equal(2, acessos.Count);
    }

    [Theory]
    [MemberData(nameof(CasosEscrita))]
    public async Task MudarOuRetirarAcesso_AcessoInexistente_LancaArgumentException(string sgbd, Escrita escrita)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var consultaDeB = await GravarPerfilAsync(bd, bd.B, "Consulta");
        var deB = await NovoAcessoAsync(bd, bd.B, consultaDeB.Id, "De B");

        var ex = await RecusarAsync<ArgumentException>(bd, bd.A, c => EscreverAsync(c, escrita, cen.Admin.Id, deB.Id, cen.PerfilConsulta));

        AssertArgumento(ex, "acessoId", AcessoInexistente);
    }

    [Theory]
    [MemberData(nameof(CasosPerfilInexistente))]
    public async Task MudarAcessoAsync_PerfilNovoInexistente_LancaArgumentException(string sgbd, Inexistente caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var deB = await GravarPerfilAsync(bd, bd.B, "Consulta");
        var alvo = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Alvo");
        var perfilId = caso == Inexistente.Perfil ? Guid.CreateVersion7() : deB.Id;

        var ex = await RecusarAsync<ArgumentException>(bd, bd.A, c => GestorAcessos.MudarAcessoAsync(c, cen.Admin.Id, alvo.Id, 1, perfilId, Ct));

        AssertArgumento(ex, "perfilId", PerfilInexistente);
        Assert.Equal(cen.PerfilConsulta, Assert.Single(await LerAsync<Acesso>(bd), a => a.Id == alvo.Id).PerfilId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarAcessoAsync_VersaoAntiga_LancaDbUpdateConcurrencyException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var autor = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor");
        var alvo = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Alvo");

        var ex = await RecusarAsync<DbUpdateConcurrencyException>(
            bd, bd.A, c => GestorAcessos.MudarAcessoAsync(c, autor.UtilizadorId, alvo.Id, 0, cen.PerfilIt, Ct));

        Assert.Equal(AcessoAlterado, ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosEscrita))]
    public async Task MudarOuRetirarAcesso_UltimoAdministrador_LancaInvalidOperationException(string sgbd, Escrita escrita)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);

        var ex = await RecusarAsync<InvalidOperationException>(
            bd, bd.A, c => EscreverAsync(c, escrita, cen.Admin.Id, cen.AcessoAdmin.Id, cen.PerfilConsulta));

        Assert.Equal(UltimoAdministrador, ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosEscrita))]
    public async Task MudarOuRetirarAcesso_DoisAdministradores_Grava(string sgbd, Escrita escrita)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var segundo = await NovoAcessoAsync(bd, bd.A, cen.PerfilAdministrador, "Segundo");

        await ConfirmarAsync(bd, bd.A, c => EscreverAsync(c, escrita, cen.Admin.Id, segundo.Id, cen.PerfilConsulta));

        var acessos = await LerAsync<Acesso>(bd);
        Assert.Equal(cen.AcessoAdmin.Id, Assert.Single(acessos, a => a.PerfilId == cen.PerfilAdministrador).Id);
        Assert.Equal(escrita == Escrita.Mudar ? 2 : 1, acessos.Count);
    }

    [Theory]
    [MemberData(nameof(CasosTentativa))]
    public async Task AlterarUtilizadorAsync_UltimoAdministradorInstalacaoActivo_LancaInvalidOperationException(string sgbd, Tentativa tentativa)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var unico = await GravarUtilizadorAsync(bd, "Ana", administradorInstalacao: true);
        var activo = tentativa == Tentativa.RetirarMarca;
        var marca = tentativa == Tentativa.Desactivar;

        var ex = await RecusarAsync<InvalidOperationException>(
            bd, null, c => GestorAcessos.AlterarUtilizadorAsync(c, unico.Id, 1, "Ana", activo, marca, Ct));

        Assert.Equal(UltimoAdministradorInstalacao, ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosDesactivarOuRetirarMarca))]
    public async Task AlterarUtilizadorAsync_DoisAdministradoresInstalacao_GravaDescontandoOBloqueio(string sgbd, Tentativa tentativa)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var alvo = await GravarUtilizadorAsync(bd, "Ana", administradorInstalacao: true);
        var outro = await GravarUtilizadorAsync(bd, "Outro", administradorInstalacao: true);
        var carimboAntes = Assert.Single(await LerAsync<Utilizador>(bd), u => u.Id == alvo.Id).CarimboSeguranca;
        var activo = tentativa == Tentativa.RetirarMarca;
        var marca = tentativa == Tentativa.Desactivar;

        var devolvido = await ExecutarAsync(bd, null, c => GestorAcessos.AlterarUtilizadorAsync(c, alvo.Id, 1, "Ana Maria", activo, marca, Ct));

        var utilizadores = await LerAsync<Utilizador>(bd);
        var lido = Assert.Single(utilizadores, u => u.Id == alvo.Id);
        Assert.Equal(("Ana Maria", activo, marca, 3), (lido.Nome, lido.Activo, lido.AdministradorInstalacao, lido.Versao));
        Assert.NotEqual(carimboAntes, lido.CarimboSeguranca);
        Assert.Equal(alvo.Id, devolvido.Id);
        var restante = Assert.Single(utilizadores, u => u.Id == outro.Id);
        Assert.Equal((true, true, 2), (restante.Activo, restante.AdministradorInstalacao, restante.Versao));
    }

    [Theory]
    [MemberData(nameof(CasosBloqueio))]
    public async Task AlterarUtilizadorAsync_VersaoAntiga_LancaDbUpdateConcurrencyException(string sgbd, Bloqueio caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var administrador = await GravarUtilizadorAsync(bd, "Ana", administradorInstalacao: true);
        await GravarUtilizadorAsync(bd, "Outro", administradorInstalacao: true);
        var normal = await GravarUtilizadorAsync(bd, "Normal");
        var comBloqueio = caso == Bloqueio.ComBloqueio;
        var alvo = comBloqueio ? administrador : normal;

        var ex = await RecusarAsync<DbUpdateConcurrencyException>(
            bd, null, c => GestorAcessos.AlterarUtilizadorAsync(c, alvo.Id, 0, comBloqueio ? "Ana" : "Novo nome", !comBloqueio, comBloqueio, Ct));

        Assert.Equal(UtilizadorAlterado, ex.Message);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizadorAsync_UtilizadorSemMarca_NaoBloqueiaAdministradores(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var primeiro = await GravarUtilizadorAsync(bd, "Primeiro", administradorInstalacao: true);
        var segundo = await GravarUtilizadorAsync(bd, "Segundo", administradorInstalacao: true);
        var normal = await GravarUtilizadorAsync(bd, "Normal");

        await ConfirmarAsync(bd, null, c => GestorAcessos.AlterarUtilizadorAsync(c, normal.Id, 1, "Normal", false, false, Ct));

        var utilizadores = await LerAsync<Utilizador>(bd);
        var lido = Assert.Single(utilizadores, u => u.Id == normal.Id);
        Assert.Equal((false, 2), (lido.Activo, lido.Versao));
        Assert.All(utilizadores.Where(u => u.Id == primeiro.Id || u.Id == segundo.Id), u => Assert.Equal(1, u.Versao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizadorAsync_UtilizadorInexistente_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);

        var ex = await RecusarAsync<ArgumentException>(
            bd, null, c => GestorAcessos.AlterarUtilizadorAsync(c, Guid.CreateVersion7(), 1, "Ana", true, false, Ct));

        AssertArgumento(ex, "utilizadorId", UtilizadorInexistente);
    }

    [Theory]
    [MemberData(nameof(CasosOperacao))]
    public async Task Operar_SemTransaccao_LancaInvalidOperationException(string sgbd, Operacao operacao)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var (cen, alvo, livre) = await PrepararOperacaoAsync(bd);

        var ex = await RecusarAsync<InvalidOperationException>(bd, bd.A, c => ChamarAsync(c, operacao, cen, alvo, livre), comTransaccao: false);

        Assert.Equal(SemTransaccao, ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosOperacao))]
    public async Task Operar_ComAlteracoesPendentes_LancaInvalidOperationException(string sgbd, Operacao operacao)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var (cen, alvo, livre) = await PrepararOperacaoAsync(bd);

        var ex = await RecusarAsync<InvalidOperationException>(
            bd, bd.A, c => ChamarAsync(c, operacao, cen, alvo, livre), preparar: c => c.Add(new Perfil("Pendente", [], Catalogo)));

        Assert.Equal(Pendentes, ex.Message);
    }

    [Theory]
    [MemberData(nameof(CasosOperacaoDeAcessos))]
    public async Task Operar_SemEmpresaActiva_LancaInvalidOperationException(string sgbd, Operacao operacao)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var (cen, alvo, livre) = await PrepararOperacaoAsync(bd);

        var ex = await RecusarAsync<InvalidOperationException>(bd, null, c => ChamarAsync(c, operacao, cen, alvo, livre));

        Assert.Equal(SemEmpresa, ex.Message);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarUtilizadorAsync_NomeInvalido_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var utilizador = await GravarUtilizadorAsync(bd, "Ana");

        var ex = await RecusarAsync<ArgumentException>(
            bd, null, c => GestorAcessos.AlterarUtilizadorAsync(c, utilizador.Id, 1, "", true, false, Ct));

        Assert.Equal("nome", ex.ParamName);
        var lido = Assert.Single(await LerAsync<Utilizador>(bd));
        Assert.Equal(("Ana", 1), (lido.Nome, lido.Versao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarPerfilAdministradorAsync_UtilizadorJaTemAcesso_LancaDbUpdateExceptionELargaOQueAcrescentou(string sgbd)
    {
        // Limite conhecido: o gestor não confere o acesso existente; quem o recusa é o índice único IX_Acesso_Empresa_Utilizador.
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var consulta = await GravarPerfilAsync(bd, bd.A, "Consulta");
        var existente = await NovoAcessoAsync(bd, bd.A, consulta.Id, "Existente");

        await RecusarAsync<DbUpdateException>(bd, bd.A, c => GestorAcessos.CriarPerfilAdministradorAsync(c, existente.UtilizadorId, Ct));

        Assert.DoesNotContain(await LerAsync<Perfil>(bd), p => p.Administrador);
        Assert.Equal(consulta.Id, Assert.Single(await LerAsync<Acesso>(bd)).PerfilId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarAcessoAsync_MesmoPerfil_NaoGravaNemSobeAVersao(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var alvo = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Alvo");

        var devolvido = await ExecutarAsync(bd, bd.A, c => GestorAcessos.MudarAcessoAsync(c, cen.Admin.Id, alvo.Id, 1, cen.PerfilConsulta, Ct));

        Assert.Equal(alvo.Id, devolvido.Id);
        var lido = Assert.Single(await LerAsync<Acesso>(bd), a => a.Id == alvo.Id);
        Assert.Equal((cen.PerfilConsulta, 1), (lido.PerfilId, lido.Versao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task MudarAcessoAsync_AcessoJaSeguidoPeloChamador_GravaEDevolveOutraInstancia(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var alvo = await NovoAcessoAsync(bd, bd.A, cen.PerfilConsulta, "Alvo");

        await using var contexto = bd.Abrir(bd.A);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
        var doChamador = await contexto.Set<Acesso>().AsTracking().SingleAsync(a => a.Id == alvo.Id, Ct);

        var devolvido = await GestorAcessos.MudarAcessoAsync(contexto, cen.Admin.Id, alvo.Id, 1, cen.PerfilIt, Ct);
        await transaccao.CommitAsync(Ct);

        Assert.NotSame(doChamador, devolvido);
        Assert.Equal(EntityState.Detached, contexto.Entry(doChamador).State);
        Assert.Equal(alvo.Id, devolvido.Id);
        var lido = Assert.Single(await LerAsync<Acesso>(bd), a => a.Id == alvo.Id);
        Assert.Equal((cen.PerfilIt, 2), (lido.PerfilId, lido.Versao));
    }

    [Theory]
    [MemberData(nameof(CasosSemPerda))]
    public async Task AlterarUtilizadorAsync_SemPerderEstadoNemMarca_NaoBloqueiaAdministradores(string sgbd, SemPerda caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var primeiro = await GravarUtilizadorAsync(bd, "Primeiro", administradorInstalacao: true);
        await GravarUtilizadorAsync(bd, "Segundo", administradorInstalacao: true);
        var alvo = caso switch
        {
            SemPerda.SoNomeDeAdministradorActivo => primeiro,
            SemPerda.AdministradorInactivoPerdeMarca or SemPerda.AdministradorInactivoReactivado =>
                await GravarUtilizadorAsync(bd, "Alvo", administradorInstalacao: true, activo: false),
            _ => await GravarUtilizadorAsync(bd, "Alvo"),
        };
        var carimboAntes = Assert.Single(await LerAsync<Utilizador>(bd), u => u.Id == alvo.Id).CarimboSeguranca;
        var (activo, marca) = caso switch
        {
            SemPerda.SoNomeDeAdministradorActivo => (true, true),
            SemPerda.AdministradorInactivoPerdeMarca => (false, false),
            _ => (true, true),
        };

        var devolvido = await ExecutarAsync(bd, null, c => GestorAcessos.AlterarUtilizadorAsync(c, alvo.Id, 1, "Novo nome", activo, marca, Ct));

        var utilizadores = await LerAsync<Utilizador>(bd);
        var lido = Assert.Single(utilizadores, u => u.Id == alvo.Id);
        Assert.Equal(("Novo nome", activo, marca, 2), (lido.Nome, lido.Activo, lido.AdministradorInstalacao, lido.Versao));
        Assert.Equal(alvo.Id, devolvido.Id);
        if (caso == SemPerda.SoNomeDeAdministradorActivo)
        {
            Assert.Equal(carimboAntes, lido.CarimboSeguranca);
        }
        else
        {
            Assert.NotEqual(carimboAntes, lido.CarimboSeguranca);
        }

        Assert.All(utilizadores.Where(u => u.Id != alvo.Id), u => Assert.Equal(1, u.Versao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DarAcessoAsync_ComConvitesPendentesDoEmail_CancelaOsPendentes(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var consultaDeB = await GravarPerfilAsync(bd, bd.B, "Consulta");
        var alvo = await GravarUtilizadorAsync(bd, "Alvo");
        var pendente = await GravarConviteAsync(bd, bd.A, alvo.Email, cen.PerfilConsulta, cen.Admin.Id);
        var deB = await GravarConviteAsync(bd, bd.B, alvo.Email, consultaDeB.Id, cen.Admin.Id);
        var deOutroEmail = await GravarConviteAsync(bd, bd.A, "outro@exemplo.test", cen.PerfilConsulta, cen.Admin.Id);
        var aceite = await GravarConviteAsync(bd, bd.A, alvo.Email, cen.PerfilConsulta, cen.Admin.Id, EstadoConvite.Aceite);

        await ExecutarAsync(bd, bd.A, c => GestorAcessos.DarAcessoAsync(c, cen.Admin.Id, alvo.Id, cen.PerfilConsulta, Ct));

        var convites = await LerAsync<Convite>(bd);
        var cancelado = Assert.Single(convites, c => c.Id == pendente.Id);
        Assert.Equal((EstadoConvite.Cancelado, 2), (cancelado.Estado, cancelado.Versao));
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(convites, deB.Id));
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(convites, deOutroEmail.Id));
        Assert.Equal((EstadoConvite.Aceite, 1), Estado(convites, aceite.Id));
        Assert.Single(await LerAsync<Acesso>(bd), a => a.UtilizadorId == alvo.Id);
        var registo = Assert.Single(await LerAsync<RegistoAuditoria>(bd), r => r.Entidade == "Convite" && r.Accao == "Alteracao");
        Assert.Equal(pendente.Id, registo.EntidadeId);
        LeituraDados.Igual(
            $$$"""{"Estado":{"antes":{{{(int)EstadoConvite.Pendente}}},"depois":{{{(int)EstadoConvite.Cancelado}}}}}""",
            registo.Dados);
    }

    private static (EstadoConvite Estado, int Versao) Estado(List<Convite> convites, Guid id)
    {
        var convite = Assert.Single(convites, c => c.Id == id);
        return (convite.Estado, convite.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task DarAcessoAsync_PendenteQueNaoCabeNoAutor_LancaUnauthorizedAccessException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var autorIt = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor IT");
        var alvo = await GravarUtilizadorAsync(bd, "Alvo");
        var pendente = await GravarConviteAsync(bd, bd.A, alvo.Email, cen.PerfilAdministrador, cen.Admin.Id);

        var ex = await RecusarAsync<UnauthorizedAccessException>(
            bd, bd.A, c => GestorAcessos.DarAcessoAsync(c, autorIt.UtilizadorId, alvo.Id, cen.PerfilConsulta, Ct));

        Assert.Equal(NaoCabe, ex.Message);
        Assert.DoesNotContain(await LerAsync<Acesso>(bd), a => a.UtilizadorId == alvo.Id);
        Assert.Equal((EstadoConvite.Pendente, 1), Estado(await LerAsync<Convite>(bd), pendente.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ApagarPerfilAsync_SemUso_ApagaEPoeANuloOsConvitesFechados(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var perfil = await GravarPerfilAsync(bd, bd.A, "Contas", "Perfis.Gerir", Gerir);
        var outro = await GravarPerfilAsync(bd, bd.A, "Outro", "Perfis.Gerir");
        var aceite = await GravarConviteAsync(bd, bd.A, "aceite@exemplo.test", perfil.Id, cen.Admin.Id, EstadoConvite.Aceite);
        var cancelado = await GravarConviteAsync(bd, bd.A, "cancelado@exemplo.test", perfil.Id, cen.Admin.Id, EstadoConvite.Cancelado);

        await ConfirmarAsync(bd, bd.A, c => GestorAcessos.ApagarPerfilAsync(c, cen.Admin.Id, perfil.Id, Ct));

        Assert.DoesNotContain(await LerAsync<Perfil>(bd), p => p.Id == perfil.Id);
        Assert.DoesNotContain(await LerAsync<PerfilPermissao>(bd), p => p.PerfilId == perfil.Id);
        Assert.Contains(await LerAsync<Perfil>(bd), p => p.Id == outro.Id);
        Assert.Single(await LerAsync<PerfilPermissao>(bd), p => p.PerfilId == outro.Id);
        var convites = await LerAsync<Convite>(bd);
        Assert.Equal(2, convites.Count);
        Assert.All(new[] { aceite.Id, cancelado.Id }, id =>
        {
            var lido = Assert.Single(convites, c => c.Id == id);
            Assert.Null(lido.PerfilId);
            Assert.Equal((bd.A, 2), (lido.EmpresaId, lido.Versao));
        });
        var registos = (await LerAsync<RegistoAuditoria>(bd)).Where(r => r.Accao != "Criacao").ToList();
        var doPerfil = Assert.Single(registos, r => r.Entidade == "Perfil" && r.EntidadeId == perfil.Id);
        Assert.Equal("Eliminacao", doPerfil.Accao);
        var dasPermissoes = registos.Where(r => r.Entidade == "PerfilPermissao").ToList();
        Assert.Equal(2, dasPermissoes.Count);
        Assert.All(dasPermissoes, r =>
        {
            Assert.Equal("Eliminacao", r.Accao);
            Assert.Equal(perfil.Id, Guid.Parse(LeituraDados.Ler(r.Dados)["PerfilId"]!["antes"]!.GetValue<string>()));
        });
        Assert.All(new[] { aceite.Id, cancelado.Id }, id =>
        {
            var registo = Assert.Single(registos, r => r.EntidadeId == id);
            Assert.Equal("Alteracao", registo.Accao);
            LeituraDados.Igual($$$"""{"PerfilId":{"antes":"{{{perfil.Id}}}","depois":null}}""", registo.Dados);
        });
    }

    [Theory]
    [MemberData(nameof(CasosApagarPerfil))]
    public async Task ApagarPerfilAsync_PorCaso_Lanca(string sgbd, CasoApagarPerfil caso)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var cen = await CriarCenarioAsync(bd, bd.A);
        var comPerfisGerir = await GravarPerfilAsync(bd, bd.A, "PerfisGerir", "Perfis.Gerir");
        var comAcesso = await GravarPerfilAsync(bd, bd.A, "ComAcesso");
        await NovoAcessoAsync(bd, bd.A, comAcesso.Id, "Com acesso");
        var comPendente = await GravarPerfilAsync(bd, bd.A, "ComPendente");
        await GravarConviteAsync(bd, bd.A, "pendente@exemplo.test", comPendente.Id, cen.Admin.Id);
        var comExpirado = await GravarPerfilAsync(bd, bd.A, "ComExpirado");
        await GravarConviteAsync(
            bd, bd.A, "expirado@exemplo.test", comExpirado.Id, cen.Admin.Id, relogio: new RelogioFixo(Relogio.GetUtcNow().AddDays(-8)));
        var deB = await GravarPerfilAsync(bd, bd.B, "Contas");
        var autorIt = await NovoAcessoAsync(bd, bd.A, cen.PerfilIt, "Autor IT");
        var (autorId, perfilId) = caso switch
        {
            CasoApagarPerfil.Administrador => (cen.Admin.Id, cen.PerfilAdministrador),
            CasoApagarPerfil.ComAcesso => (cen.Admin.Id, comAcesso.Id),
            CasoApagarPerfil.ComPendente => (cen.Admin.Id, comPendente.Id),
            CasoApagarPerfil.ComPendenteExpirado => (cen.Admin.Id, comExpirado.Id),
            CasoApagarPerfil.NaoCabe => (autorIt.UtilizadorId, comPerfisGerir.Id),
            CasoApagarPerfil.Inexistente => (cen.Admin.Id, Guid.CreateVersion7()),
            _ => (cen.Admin.Id, deB.Id),
        };
        Task Apagar(ContextoTeste c) => GestorAcessos.ApagarPerfilAsync(c, autorId, perfilId, Ct);

        switch (caso)
        {
            case CasoApagarPerfil.NaoCabe:
                Assert.Equal(NaoCabe, (await RecusarAsync<UnauthorizedAccessException>(bd, bd.A, Apagar)).Message);
                break;
            case CasoApagarPerfil.Inexistente or CasoApagarPerfil.DeOutraEmpresa:
                AssertArgumento(await RecusarAsync<ArgumentException>(bd, bd.A, Apagar), "perfilId", PerfilInexistente);
                break;
            default:
                var mensagem = caso switch
                {
                    CasoApagarPerfil.Administrador => PerfilAdministradorNaoSeApaga,
                    CasoApagarPerfil.ComAcesso => PerfilTemAcessos,
                    _ => PerfilTemConvites,
                };
                Assert.Equal(mensagem, (await RecusarAsync<InvalidOperationException>(bd, bd.A, Apagar)).Message);
                break;
        }
    }

    [Theory]
    [MemberData(nameof(CasosDarMudarRetirar))]
    public async Task DarMudarOuRetirarAcesso_EmpresaSemAdministrador_LancaInvalidOperationException(string sgbd, Operacao operacao)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var consulta = await GravarPerfilAsync(bd, bd.A, "Consulta");
        var autor = await NovoAcessoAsync(bd, bd.A, consulta.Id, "Autor");
        var alvo = await NovoAcessoAsync(bd, bd.A, consulta.Id, "Alvo");
        var livre = await GravarUtilizadorAsync(bd, "Livre");
        var cenB = await CriarCenarioAsync(bd, bd.B);
        var versaoAntes = Assert.Single(await LerAsync<Perfil>(bd), p => p.Id == cenB.PerfilAdministrador).Versao;

        var ex = await RecusarAsync<InvalidOperationException>(bd, bd.A, c => operacao switch
        {
            Operacao.Dar => GestorAcessos.DarAcessoAsync(c, autor.UtilizadorId, livre.Id, consulta.Id, Ct),
            Operacao.Mudar => GestorAcessos.MudarAcessoAsync(c, autor.UtilizadorId, alvo.Id, 1, consulta.Id, Ct),
            _ => GestorAcessos.RetirarAcessoAsync(c, autor.UtilizadorId, alvo.Id, Ct),
        });

        Assert.Equal("A empresa activa não tem perfil Administrador.", ex.Message);
        Assert.Equal(versaoAntes, Assert.Single(await LerAsync<Perfil>(bd), p => p.Id == cenB.PerfilAdministrador).Versao);
    }

    /// <summary>Uma empresa com o perfil Administrador, o seu utilizador e os perfis «IT» e «Consulta».</summary>
    internal sealed record Cenario(Utilizador Admin, Acesso AcessoAdmin, Guid PerfilAdministrador, Guid PerfilIt, Guid PerfilConsulta);
}

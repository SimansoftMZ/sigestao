using System.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.SampleData.Cenarios;

namespace Simansoft.SiGestao.SampleData;

/// <summary>Grava um <see cref="Cenario"/> numa base sem empresas.</summary>
public static class Semeador
{
    /// <summary>
    /// Semeia o cenário; recusa se a base já tem empresas ou utilizadores. As empresas e os utilizadores gravam-se com um contexto sem empresa activa
    /// e as séries de cada empresa com um contexto próprio, na mesma ligação e na mesma transacção.
    /// </summary>
    /// <param name="criarContexto">Cria um contexto novo para a <see cref="EmpresaActual"/> recebida.</param>
    /// <param name="cenario">Cenário a gravar.</param>
    /// <param name="catalogo">Catálogo que valida as permissões dos perfis.</param>
    /// <param name="calcularHash">Devolve o hash da palavra-passe dos utilizadores, com sal novo em cada chamada; obrigatória se o cenário tem utilizadores.</param>
    /// <param name="cancelamento">Cancelamento.</param>
    [CLSCompliant(false)]
    public static async Task SemearAsync(Func<EmpresaActual, SiGestaoDbContext> criarContexto, Cenario cenario, CatalogoPermissoes catalogo, Func<string>? calcularHash, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(criarContexto);
        ArgumentNullException.ThrowIfNull(cenario);
        ArgumentNullException.ThrowIfNull(catalogo);

        var ficticios = cenario.CriarUtilizadores();
        if (ficticios.Count > 0)
        {
            ArgumentNullException.ThrowIfNull(calcularHash);
        }

        // Antes da transacção: o PBKDF2 não deve segurar bloqueios.
        var utilizadores = ficticios
            .Select(f => new Utilizador(f.Nome, f.Email, f.AdministradorInstalacao) { HashPalavraPasse = calcularHash!(), EmailConfirmado = true })
            .ToList();

        await using var raiz = criarContexto(new EmpresaActual());
        await using var transaccao = await raiz.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancelamento);
        if (await raiz.Set<Empresa>().AnyAsync(cancelamento))
        {
            throw new InvalidOperationException("A base já tem empresas; o semear só corre numa base sem empresas.");
        }

        if (await raiz.Set<Utilizador>().AnyAsync(cancelamento))
        {
            throw new InvalidOperationException("A base já tem utilizadores; o semear só corre numa base vazia.");
        }

        var empresas = cenario.CriarEmpresas();
        raiz.Set<Empresa>().AddRange(empresas);
        raiz.Set<Utilizador>().AddRange(utilizadores);
        await raiz.SaveChangesAsync(cancelamento);

        foreach (var empresa in empresas)
        {
            var series = cenario.CriarSeries(empresa);
            var perfis = cenario.CriarPerfis(empresa);
            var acessos = cenario.CriarAcessos(empresa);
            var convites = cenario.CriarConvites(empresa);
            if (series.Count == 0 && perfis.Count == 0 && acessos.Count == 0 && convites.Count == 0)
            {
                continue;
            }

            var actual = new EmpresaActual();
            actual.Definir(empresa.Id);
            await using var contexto = criarContexto(actual);
            contexto.Database.SetDbConnection(raiz.Database.GetDbConnection());
            await contexto.Database.UseTransactionAsync(transaccao.GetDbTransaction(), cancelamento);
            contexto.Set<Serie>().AddRange(series.Select(s => new Serie(s.TipoDocumento, s.Codigo, s.UltimoNumero, s.UltimaData)));
            await contexto.SaveChangesAsync(cancelamento);

            if (perfis.Count > 0 || acessos.Count > 0 || convites.Count > 0)
            {
                await SemearAcessosAsync(contexto, empresa, utilizadores, perfis, acessos, convites, catalogo, cancelamento);
            }
        }

        await transaccao.CommitAsync(cancelamento);
    }

    private static async Task SemearAcessosAsync(
        SiGestaoDbContext contexto,
        Empresa empresa,
        List<Utilizador> utilizadores,
        IReadOnlyList<PerfilFicticio> perfis,
        IReadOnlyList<AcessoFicticio> acessos,
        IReadOnlyList<ConviteFicticio> convites,
        CatalogoPermissoes catalogo,
        CancellationToken cancelamento)
    {
        Utilizador Procurar(string email) =>
            utilizadores.FirstOrDefault(u => string.Equals(u.EmailNormalizado, email.Normalize(), StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"O utilizador {email} do cenário não existe.");

        var primeiro = acessos.FirstOrDefault(a => a.Perfil == Perfil.NomeAdministrador)
            ?? throw new InvalidOperationException($"A empresa {empresa.NumeroFiscal} do cenário não tem acesso com o perfil Administrador.");
        var autor = Procurar(primeiro.Email);
        var acessoAdministrador = await GestorAcessos.CriarPerfilAdministradorAsync(contexto, autor.Id, cancelamento);
        await contexto.SaveChangesAsync(cancelamento);

        var criados = perfis.ToDictionary(p => p.Nome, p => new Perfil(p.Nome, p.Permissoes, catalogo), StringComparer.Ordinal);
        contexto.Set<Perfil>().AddRange(criados.Values);
        await contexto.SaveChangesAsync(cancelamento);

        Guid ResolverPerfil(string nome) => nome == Perfil.NomeAdministrador
            ? acessoAdministrador.PerfilId
            : criados.TryGetValue(nome, out var perfil)
                ? perfil.Id
                : throw new InvalidOperationException($"O perfil {nome} do cenário não existe na empresa {empresa.NumeroFiscal}.");

        foreach (var acesso in acessos.Where(a => !ReferenceEquals(a, primeiro)))
        {
            await GestorAcessos.DarAcessoAsync(contexto, autor.Id, Procurar(acesso.Email).Id, ResolverPerfil(acesso.Perfil), cancelamento);
        }

        foreach (var convite in convites)
        {
            var (_, acesso) = await GestorConvites.ConvidarAsync(contexto, autor.Id, convite.Email, ResolverPerfil(convite.Perfil), TimeProvider.System, cancelamento);
            if (acesso is not null)
            {
                throw new InvalidOperationException($"Um convite do cenário na empresa {empresa.NumeroFiscal} é para uma conta que já existe.");
            }
        }
    }
}

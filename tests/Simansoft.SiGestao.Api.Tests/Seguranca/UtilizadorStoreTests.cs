using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

/// <summary>Testa o store (interno ao <c>Api</c>) pelo <see cref="UserManager{TUser}"/> e pelo <see cref="IUserStore{TUser}"/> do contentor.</summary>
public class UtilizadorStoreTests(ContentoresSgbd contentores)
{
    public enum Operacao
    {
        Delete,
        OutroEmail,
        OutroNome,
    }

    public enum Gravacao
    {
        Create,
        Update,
    }

    public static IEnumerable<TheoryDataRow<string, Gravacao>> CasosGravacao => Sgbds.Com(Gravacao.Create, Gravacao.Update);

    public static IEnumerable<TheoryDataRow<string, Operacao>> CasosOperacao => Sgbds.Com(Operacao.Delete, Operacao.OutroEmail, Operacao.OutroNome);

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CreateAsync_ComPalavraPasse_GravaHashECarimboNovo(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = new Utilizador("Ana", $"{Guid.NewGuid():N}@exemplo.test");
        var carimboDoConstrutor = utilizador.CarimboSeguranca;
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            Assert.True((await gestor.CreateAsync(utilizador, HostApi.PalavraPasseDeTeste)).Succeeded);
        }

        var lido = (await host.LerUtilizadorAsync(utilizador.Id))!;

        Assert.NotNull(lido.HashPalavraPasse);
        Assert.Equal(PasswordVerificationResult.Success, new PasswordHasher<Utilizador>().VerifyHashedPassword(lido, lido.HashPalavraPasse, HostApi.PalavraPasseDeTeste));
        Assert.NotEqual(carimboDoConstrutor, lido.CarimboSeguranca);
        Assert.Equal(1, lido.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task FindAsync_EmailNoutraCapitalizacaoOuId_DevolveOUtilizador(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await using var ambito = host.Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();

        var porEmail = await gestor.FindByEmailAsync(utilizador.Email.ToUpperInvariant());
        var porNome = await gestor.FindByNameAsync(utilizador.Email.ToUpperInvariant());
        var porId = await gestor.FindByIdAsync(utilizador.Id.ToString());

        Assert.Equal(utilizador.Id, porEmail?.Id);
        Assert.Equal(utilizador.Id, porNome?.Id);
        Assert.Equal(utilizador.Id, porId?.Id);
        Assert.Equal(utilizador.Email, await gestor.GetUserNameAsync(porId!));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Bloqueio_CamposDoIdentity_GravaELe(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var fim = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds());
        await using var ambito = host.Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var carregado = (await gestor.FindByIdAsync(utilizador.Id.ToString()))!;

        Assert.True((await gestor.AccessFailedAsync(carregado)).Succeeded);
        Assert.Equal(1, (await host.LerUtilizadorAsync(utilizador.Id))!.TentativasFalhadas);

        Assert.True((await gestor.SetLockoutEndDateAsync(carregado, fim)).Succeeded);
        var bloqueado = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(fim.UtcDateTime, bloqueado.BloqueadoAte);
        Assert.Equal(DateTimeKind.Utc, bloqueado.BloqueadoAte!.Value.Kind);

        Assert.True((await gestor.ResetAccessFailedCountAsync(carregado)).Succeeded);
        Assert.Equal(0, (await host.LerUtilizadorAsync(utilizador.Id))!.TentativasFalhadas);
        Assert.True(await gestor.GetLockoutEnabledAsync(carregado));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task UpdateSecurityStampAsync_Utilizador_GravaCarimboNovoESobeVersao(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var carregado = (await gestor.FindByIdAsync(utilizador.Id.ToString()))!;
            Assert.True((await gestor.UpdateSecurityStampAsync(carregado)).Succeeded);
        }

        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;

        Assert.NotEqual(antes.CarimboSeguranca, depois.CarimboSeguranca);
        Assert.Equal(antes.Versao + 1, depois.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task UpdateAsync_VersaoAntiga_DevolveConcurrencyFailure(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await using var primeiro = host.Servicos.CreateAsyncScope();
        await using var segundo = host.Servicos.CreateAsyncScope();
        var gestor1 = primeiro.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var gestor2 = segundo.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var u1 = (await gestor1.FindByIdAsync(utilizador.Id.ToString()))!;
        var u2 = (await gestor2.FindByIdAsync(utilizador.Id.ToString()))!;
        Assert.True((await gestor1.UpdateSecurityStampAsync(u1)).Succeeded);

        var resultado = await gestor2.UpdateSecurityStampAsync(u2);

        Assert.False(resultado.Succeeded);
        var erro = Assert.Single(resultado.Errors);
        var original = new IdentityErrorDescriber().ConcurrencyFailure();
        Assert.Equal(original.Code, erro.Code);
        Assert.False(string.IsNullOrWhiteSpace(erro.Description));
        Assert.NotEqual(original.Description, erro.Description);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task UpdateAsync_DepoisDeFalhaDeConcorrencia_VoltaAFalhar(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await using var primeiro = host.Servicos.CreateAsyncScope();
        await using var segundo = host.Servicos.CreateAsyncScope();
        var gestor1 = primeiro.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var gestor2 = segundo.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var u1 = (await gestor1.FindByIdAsync(utilizador.Id.ToString()))!;
        var u2 = (await gestor2.FindByIdAsync(utilizador.Id.ToString()))!;
        Assert.True((await gestor1.UpdateSecurityStampAsync(u1)).Succeeded);
        var gravado = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.False((await gestor2.UpdateSecurityStampAsync(u2)).Succeeded);

        var resultado = await gestor2.UpdateSecurityStampAsync(u2);

        Assert.False(resultado.Succeeded);
        var erro = Assert.Single(resultado.Errors);
        Assert.Equal(new IdentityErrorDescriber().ConcurrencyFailure().Code, erro.Code);
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(gravado.CarimboSeguranca, depois.CarimboSeguranca);
        Assert.Equal(gravado.Versao, depois.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task UpdateAsync_InstanciaNaoSeguida_Grava(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;
        // A operação altera a instância em memória: guardam-se os valores de antes.
        var (carimboAntes, versaoAntes) = (antes.CarimboSeguranca, antes.Versao);
        await using var ambito = host.Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();

        var resultado = await gestor.UpdateSecurityStampAsync(antes);

        Assert.True(resultado.Succeeded, string.Join(';', resultado.Errors.Select(e => e.Code)));
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.NotEqual(carimboAntes, depois.CarimboSeguranca);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
        Assert.Equal(versaoAntes + 1, depois.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CreateAsync_PalavraPasseCom11Caracteres_Recusa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = new Utilizador("Ana", $"{Guid.NewGuid():N}@exemplo.test");
        await using var ambito = host.Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();

        var resultado = await gestor.CreateAsync(utilizador, "abcdefghijk");

        Assert.False(resultado.Succeeded);
        var erro = Assert.Single(resultado.Errors);
        var original = new IdentityErrorDescriber().PasswordTooShort(12);
        Assert.Equal("PasswordTooShort", erro.Code);
        Assert.NotEqual(original.Description, erro.Description);
        Assert.Null(await host.LerUtilizadorAsync(utilizador.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CreateAsync_PalavraPasseCom12SoLetras_Aceita(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = new Utilizador("Ana", $"{Guid.NewGuid():N}@exemplo.test");
        await using var ambito = host.Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();

        var resultado = await gestor.CreateAsync(utilizador, "abcdefghijkl");

        Assert.True(resultado.Succeeded);
        Assert.NotNull(await host.LerUtilizadorAsync(utilizador.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CreateAsync_EmailRepetido_DevolveErrosEmPortugues(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var primeiro = await host.CriarUtilizadorAsync();
        var repetido = new Utilizador("Outra", primeiro.Email.ToUpperInvariant());
        await using var ambito = host.Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();

        var resultado = await gestor.CreateAsync(repetido, HostApi.PalavraPasseDeTeste);

        Assert.False(resultado.Succeeded);
        var original = new IdentityErrorDescriber();
        var nome = Assert.Single(resultado.Errors, e => e.Code == "DuplicateUserName");
        var email = Assert.Single(resultado.Errors, e => e.Code == "DuplicateEmail");
        Assert.False(string.IsNullOrWhiteSpace(nome.Description));
        Assert.False(string.IsNullOrWhiteSpace(email.Description));
        Assert.NotEqual(original.DuplicateUserName(repetido.Email).Description, nome.Description);
        Assert.NotEqual(original.DuplicateEmail(repetido.Email).Description, email.Description);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EmailConfirmado_LigarEDesligar_GravaELeComCarimboNovo(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.False(antes.EmailConfirmado);
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var store = (IUserEmailStore<Utilizador>)ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
            var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;
            Assert.False(await store.GetEmailConfirmedAsync(carregado, ct));
            await store.SetEmailConfirmedAsync(carregado, true, ct);
            Assert.True((await store.UpdateAsync(carregado, ct)).Succeeded);
        }

        var ligado = (await host.LerUtilizadorAsync(utilizador.Id))!;

        Assert.True(ligado.EmailConfirmado);
        Assert.NotEqual(antes.CarimboSeguranca, ligado.CarimboSeguranca);
        Assert.Equal(antes.Versao + 1, ligado.Versao);
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var novo = (await gestor.FindByIdAsync(utilizador.Id.ToString()))!;
            Assert.True(await gestor.IsEmailConfirmedAsync(novo));
        }

        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var store = (IUserEmailStore<Utilizador>)ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
            var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;
            await store.SetEmailConfirmedAsync(carregado, false, ct);
            Assert.True((await store.UpdateAsync(carregado, ct)).Succeeded);
        }

        var desligado = (await host.LerUtilizadorAsync(utilizador.Id))!;

        Assert.False(desligado.EmailConfirmado);
        Assert.NotEqual(ligado.CarimboSeguranca, desligado.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(CasosOperacao))]
    public async Task Store_OperacaoNaoSuportada_LancaNotSupportedException(string sgbd, Operacao operacao)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var antes = (await host.LerUtilizadorAsync(utilizador.Id))!;
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var ct = TestContext.Current.CancellationToken;
            var store = ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
            var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;

            await Assert.ThrowsAsync<NotSupportedException>(() => operacao switch
            {
                Operacao.Delete => store.DeleteAsync(carregado, ct),
                Operacao.OutroEmail => ((IUserEmailStore<Utilizador>)store).SetEmailAsync(carregado, "outro@exemplo.test", ct),
                _ => store.SetUserNameAsync(carregado, "outro@exemplo.test", ct),
            });
        }

        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(antes.Email, depois.Email);
        Assert.Equal(antes.EmailNormalizado, depois.EmailNormalizado);
        Assert.Equal(antes.Versao, depois.Versao);
        Assert.Equal(antes.CarimboSeguranca, depois.CarimboSeguranca);
    }

    [Theory]
    [MemberData(nameof(CasosGravacao))]
    public async Task Store_OutraAlteracaoPendente_LancaENaoGrava(string sgbd, Gravacao gravacao)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var existente = await host.CriarUtilizadorAsync();
        var novo = new Utilizador("Ana", $"{Guid.NewGuid():N}@exemplo.test");
        var numeroFiscal = HostApi.NovoNumeroFiscal().ToUpperInvariant();
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            var store = ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
            var carregado = (await store.FindByIdAsync(existente.Id.ToString(), ct))!;
            carregado.Nome = "Nome alterado";
            contexto.Add(new Empresa("Empresa pendente", "PT", numeroFiscal, "Africa/Maputo"));

            var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => gravacao == Gravacao.Create
                ? store.CreateAsync(novo, ct)
                : store.UpdateAsync(carregado, ct));

            Assert.Equal("O UtilizadorStore só grava o utilizador: o contexto tem outras alterações pendentes.", excepcao.Message);
        }

        Assert.Empty(await host.LerEmpresasAsync("PT", numeroFiscal));
        Assert.Null(await host.LerUtilizadorAsync(novo.Id));
        Assert.Equal(existente.Nome, (await host.LerUtilizadorAsync(existente.Id))!.Nome);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CreateAsync_FalhaNaBase_LargaOUtilizador(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var existente = await host.CriarUtilizadorAsync();
        var repetido = new Utilizador("Outra Ana", existente.Email);
        await using var ambito = host.Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var store = ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => store.CreateAsync(repetido, ct));

        Assert.Equal(EntityState.Detached, contexto.Entry(repetido).State);
    }
}

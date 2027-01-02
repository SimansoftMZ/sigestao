using System.Text;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Auditoria;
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
    public async Task UpdateAsync_InstanciaNaoSeguida_RegistaAntesEDepois(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var lido = (await host.LerUtilizadorAsync(utilizador.Id))!;
        var nomeAntes = lido.Nome;
        lido.Nome = "Nome novo";
        await using var ambito = host.Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();

        var resultado = await gestor.UpdateSecurityStampAsync(lido);

        Assert.True(resultado.Succeeded, string.Join(';', resultado.Errors.Select(e => e.Code)));
        var registo = Assert.Single(await LerRegistosAsync(host, utilizador.Id), r => r.Accao == "Alteracao");
        Assert.Equal(utilizador.Id, registo.AfectadoId);
        var dados = JsonNode.Parse(registo.Dados)!.AsObject();
        // Os campos iguais aos guardados não entram.
        string[] campos = ["CarimboSeguranca", "Nome"];
        Assert.Equal(campos, dados.Select(c => c.Key).Order(StringComparer.Ordinal));
        Assert.Equal(nomeAntes, dados["Nome"]!["antes"]!.GetValue<string>());
        Assert.Equal("Nome novo", dados["Nome"]!["depois"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"oculto":true}"""), dados["CarimboSeguranca"]), registo.Dados);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task UpdateAsync_InstanciaNaoSeguidaComVersaoAntiga_FalhaSemRegisto(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var antiga = (await host.LerUtilizadorAsync(utilizador.Id))!;
        var actual = (await host.LerUtilizadorAsync(utilizador.Id))!;
        await using (var primeiro = host.Servicos.CreateAsyncScope())
        {
            var gestor1 = primeiro.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            Assert.True((await gestor1.UpdateSecurityStampAsync(actual)).Succeeded);
        }

        antiga.Nome = "Nome recusado";
        await using var segundo = host.Servicos.CreateAsyncScope();
        var gestor2 = segundo.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();

        var resultado = await gestor2.UpdateSecurityStampAsync(antiga);

        Assert.False(resultado.Succeeded);
        var registo = Assert.Single(await LerRegistosAsync(host, utilizador.Id), r => r.Accao == "Alteracao");
        Assert.DoesNotContain("Nome recusado", registo.Dados, StringComparison.Ordinal);
    }

    private static async Task<List<RegistoAuditoria>> LerRegistosAsync(HostApi host, Guid entidadeId)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await contexto.Set<RegistoAuditoria>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.EntidadeId == entidadeId)
            .ToListAsync(TestContext.Current.CancellationToken);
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
    [MemberData(nameof(CasosGravacao))]
    public async Task Store_EventoPendente_GravaComOUtilizador(string sgbd, Gravacao gravacao)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var existente = await host.CriarUtilizadorAsync();
        var novo = new Utilizador("Ana", $"{Guid.NewGuid():N}@exemplo.test");
        var evento = new RegistoAuditoria(new ContextoAuditoria(TimeProvider.System), host.Relogio.GetUtcNow().UtcDateTime, "Seguranca.Prova", "{}");
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            var store = ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
            var carregado = (await store.FindByIdAsync(existente.Id.ToString(), ct))!;
            contexto.Add(evento);
            IdentityResult resultado;
            if (gravacao == Gravacao.Create)
            {
                resultado = await store.CreateAsync(novo, ct);
            }
            else
            {
                carregado.Nome = "Nome alterado";
                resultado = await store.UpdateAsync(carregado, ct);
            }

            Assert.True(resultado.Succeeded);
        }

        Assert.Single(await host.LerRegistosAsync(r => r.Id == evento.Id));
        if (gravacao == Gravacao.Create)
        {
            Assert.NotNull(await host.LerUtilizadorAsync(novo.Id));
        }
        else
        {
            Assert.Equal("Nome alterado", (await host.LerUtilizadorAsync(existente.Id))!.Nome);
        }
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

    private static UserPasskeyInfo NovaInformacao(byte[] credencial, uint contador, bool verificado = true, bool copiavel = true, bool comCopia = false) =>
        new(credencial, [7, 7, 7], new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero), contador, ["internal", "usb"], verificado, copiavel, comCopia, [1, 2], [3, 4]);

    private static async Task<ChaveAcesso> GravarChaveAsync(HostApi host, Guid utilizadorId, byte[] credencial)
    {
        await using var ambito = host.Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var chave = new ChaveAcesso(utilizadorId, credencial, [9, 9], 1, "usb", new byte[16], true, false, true, [1], [2], "Chave", host.Relogio.GetUtcNow().UtcDateTime);
        contexto.Add(chave);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return chave;
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AddOrUpdatePasskeyAsync_Nova_GravaComContadorUintMax(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var credencial = Guid.NewGuid().ToByteArray();
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var carregado = (await gestor.FindByIdAsync(utilizador.Id.ToString()))!;
            var informacao = NovaInformacao(credencial, uint.MaxValue);
            informacao.Name = "Telemóvel";

            var resultado = await gestor.AddOrUpdatePasskeyAsync(carregado, informacao);

            Assert.True(resultado.Succeeded, string.Join(';', resultado.Errors.Select(e => e.Code)));
        }

        var chave = Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id));
        Assert.Equal("Telemóvel", chave.Nome);
        Assert.Equal(credencial, chave.CredencialId);
        Assert.Equal([7, 7, 7], chave.ChavePublica);
        Assert.Equal(uint.MaxValue, chave.Contador);
        Assert.Equal("internal,usb", chave.Transportes);
        Assert.True(chave.UtilizadorVerificado);
        Assert.True(chave.ElegivelCopia);
        Assert.False(chave.ComCopia);
        Assert.Equal(new byte[16], chave.Aaguid);
        Assert.Equal([1, 2], chave.ObjectoAtestacao);
        Assert.Equal([3, 4], chave.ClientDataJson);
        Assert.Equal(DateTimeKind.Utc, chave.CriadaEm.Kind);
        Assert.True(Math.Abs((chave.CriadaEm - host.Relogio.GetUtcNow().UtcDateTime).TotalSeconds) < 1);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AddOrUpdatePasskeyAsync_SemNome_Lanca(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await using var ambito = host.Servicos.CreateAsyncScope();
        var store = (IUserPasskeyStore<Utilizador>)ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
        var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), TestContext.Current.CancellationToken))!;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.AddOrUpdatePasskeyAsync(carregado, NovaInformacao(Guid.NewGuid().ToByteArray(), 1), TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AddOrUpdatePasskeyAsync_Existente_ActualizaContadorECopia(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var existente = await host.GravarChaveAcessoAsync(utilizador.Id);
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var carregado = (await gestor.FindByIdAsync(utilizador.Id.ToString()))!;

            var resultado = await gestor.AddOrUpdatePasskeyAsync(carregado, NovaInformacao(existente.CredencialId, 9, verificado: false, comCopia: true));

            Assert.True(resultado.Succeeded, string.Join(';', resultado.Errors.Select(e => e.Code)));
        }

        var chave = Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id));
        Assert.Equal(existente.Id, chave.Id);
        Assert.Equal(9, chave.Contador);
        Assert.True(chave.ComCopia);
        Assert.False(chave.UtilizadorVerificado);
        Assert.Equal("Chave", chave.Nome);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task FindByPasskeyIdAsync_ValorComZeroADireita_Nulo(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        byte[] credencial = [5, 6, 7, 8, Guid.NewGuid().ToByteArray()[0]];
        await GravarChaveAsync(host, utilizador.Id, credencial);
        await using var ambito = host.Servicos.CreateAsyncScope();
        var store = (IUserPasskeyStore<Utilizador>)ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();

        var exacto = await store.FindByPasskeyIdAsync(credencial, ct);
        var comZero = await store.FindByPasskeyIdAsync([.. credencial, 0], ct);

        Assert.Equal(utilizador.Id, exacto?.Id);
        Assert.Null(comZero);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task GetPasskeysAsync_SoAsDoUtilizador(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var minha = await host.GravarChaveAcessoAsync(utilizador.Id);
        await host.GravarChaveAcessoAsync(outro.Id);
        await using var ambito = host.Servicos.CreateAsyncScope();
        var store = (IUserPasskeyStore<Utilizador>)ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
        var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;

        var chaves = await store.GetPasskeysAsync(carregado, ct);

        var chave = Assert.Single(chaves);
        Assert.Equal(minha.CredencialId, chave.CredentialId);
        Assert.Equal(1u, chave.SignCount);
        Assert.Equal("Chave", chave.Name);
        var procurada = await store.FindPasskeyAsync(carregado, minha.CredencialId, ct);
        Assert.Equal(minha.CredencialId, procurada?.CredentialId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RemovePasskeyAsync_SoADoUtilizador(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var minha = await host.GravarChaveAcessoAsync(utilizador.Id);
        var alheia = await host.GravarChaveAcessoAsync(outro.Id);
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            var store = (IUserPasskeyStore<Utilizador>)ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
            var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;

            await store.RemovePasskeyAsync(carregado, alheia.CredencialId, ct);
            await contexto.SaveChangesAsync(ct);

            Assert.Single(await host.LerChavesAcessoAsync(outro.Id));

            await store.RemovePasskeyAsync(carregado, minha.CredencialId, ct);
            await contexto.SaveChangesAsync(ct);
        }

        Assert.Empty(await host.LerChavesAcessoAsync(utilizador.Id));
        Assert.Single(await host.LerChavesAcessoAsync(outro.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task UpdateAsync_ChaveDeOutroUtilizadorPendente_Lanca(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var alheia = await host.GravarChaveAcessoAsync(outro.Id);
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            var store = ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
            var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;
            var chave = await contexto.Set<ChaveAcesso>().SingleAsync(c => c.Id == alheia.Id, ct);
            chave.Nome = "Nome alterado";

            var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpdateAsync(carregado, ct));

            Assert.Equal("O UtilizadorStore só grava o utilizador: o contexto tem outras alterações pendentes.", excepcao.Message);
        }

        Assert.Equal("Chave", Assert.Single(await host.LerChavesAcessoAsync(outro.Id)).Nome);
    }

    public static IEnumerable<TheoryDataRow<string, string, string>> CasosParInvalido =>
        Sgbds.Todos.SelectMany(t => new (string Fornecedor, string Chave)[] { ("Github", "chave"), ("Google", "a\0b") }
            .Select(c => new TheoryDataRow<string, string, string>(t.Data, c.Fornecedor, c.Chave) { Traits = t.Traits }));

    private static IUserLoginStore<Utilizador> LoginStore(AsyncServiceScope ambito) =>
        (IUserLoginStore<Utilizador>)ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AddLoginAsync_Novo_GravaChaveUtf8EEmail(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        const string Chave = "chave-ção-\U0001F600";
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var carregado = (await gestor.FindByIdAsync(utilizador.Id.ToString()))!;

            var resultado = await gestor.AddLoginAsync(carregado, new InformacaoLoginExterno("Google", Chave, "ana@exemplo.test"));

            Assert.True(resultado.Succeeded, string.Join(';', resultado.Errors.Select(e => e.Code)));
        }

        var login = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.Equal("Google", login.Fornecedor);
        Assert.Equal(Encoding.UTF8.GetBytes(Chave), login.ChaveFornecedor);
        Assert.Equal("ana@exemplo.test", login.Email);
        Assert.Null(login.RemovidoEm);
        Assert.Equal(DateTimeKind.Utc, login.CriadoEm.Kind);
        Assert.True(Math.Abs((login.CriadoEm - host.Relogio.GetUtcNow().UtcDateTime).TotalSeconds) < 1);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AddLoginAsync_ParRemovido_Reactiva(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var removido = await host.GravarLoginExternoAsync(outro.Id, "Google", removido: true);
        var chave = Encoding.UTF8.GetString(removido.ChaveFornecedor);
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            var carregado = (await gestor.FindByIdAsync(utilizador.Id.ToString()))!;

            var resultado = await gestor.AddLoginAsync(carregado, new InformacaoLoginExterno("Google", chave, "nova@exemplo.test"));

            Assert.True(resultado.Succeeded, string.Join(';', resultado.Errors.Select(e => e.Code)));
        }

        var login = Assert.Single(await host.LerLoginsExternosAsync("Google", chave));
        Assert.Equal(removido.Id, login.Id);
        Assert.Equal(utilizador.Id, login.UtilizadorId);
        Assert.Null(login.RemovidoEm);
        Assert.Equal("ana@exemplo.test", login.Email);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AddLoginAsync_ParActivo_Lanca(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        var existente = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        await using var ambito = host.Servicos.CreateAsyncScope();
        var store = LoginStore(ambito);
        var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.AddLoginAsync(carregado, new UserLoginInfo("Google", Encoding.UTF8.GetString(existente.ChaveFornecedor), "Google"), ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task FindByLoginAsync_Removido_Nulo(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var removido = await host.GravarLoginExternoAsync(utilizador.Id, "Google", removido: true);
        var activo = await host.GravarLoginExternoAsync(utilizador.Id, "Microsoft");
        await using var ambito = host.Servicos.CreateAsyncScope();
        var store = LoginStore(ambito);

        var doRemovido = await store.FindByLoginAsync("Google", Encoding.UTF8.GetString(removido.ChaveFornecedor), TestContext.Current.CancellationToken);
        var doActivo = await store.FindByLoginAsync("Microsoft", Encoding.UTF8.GetString(activo.ChaveFornecedor), TestContext.Current.CancellationToken);

        Assert.Null(doRemovido);
        Assert.Equal(utilizador.Id, doActivo?.Id);
    }

    [Theory]
    [MemberData(nameof(CasosParInvalido))]
    public async Task FindByLoginAsync_ParInvalido_Nulo(string sgbd, string fornecedor, string chave)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        await using var ambito = host.Servicos.CreateAsyncScope();
        var store = LoginStore(ambito);

        Assert.Null(await store.FindByLoginAsync(fornecedor, chave, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task GetLoginsAsync_SoActivosDoUtilizador(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var meu = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        await host.GravarLoginExternoAsync(utilizador.Id, "Microsoft", removido: true);
        await host.GravarLoginExternoAsync(outro.Id, "Apple");
        await using var ambito = host.Servicos.CreateAsyncScope();
        var store = LoginStore(ambito);
        var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;

        var logins = await store.GetLoginsAsync(carregado, ct);

        var login = Assert.Single(logins);
        Assert.Equal("Google", login.LoginProvider);
        Assert.Equal(Encoding.UTF8.GetString(meu.ChaveFornecedor), login.ProviderKey);
        Assert.Equal("Google", login.ProviderDisplayName);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task RemoveLoginAsync_SoODoUtilizador(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var meu = await host.GravarLoginExternoAsync(utilizador.Id, "Google");
        var alheio = await host.GravarLoginExternoAsync(outro.Id, "Google");
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            var store = LoginStore(ambito);
            var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;

            await store.RemoveLoginAsync(carregado, "Google", Encoding.UTF8.GetString(alheio.ChaveFornecedor), ct);
            await contexto.SaveChangesAsync(ct);

            Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(outro.Id)).RemovidoEm);

            await store.RemoveLoginAsync(carregado, "Google", Encoding.UTF8.GetString(meu.ChaveFornecedor), ct);
            await contexto.SaveChangesAsync(ct);
        }

        Assert.NotNull(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).RemovidoEm);
        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(outro.Id)).RemovidoEm);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task UpdateAsync_LoginDeOutroUtilizadorPendente_Lanca(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        var utilizador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var alheio = await host.GravarLoginExternoAsync(outro.Id, "Google");
        await using (var ambito = host.Servicos.CreateAsyncScope())
        {
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            var store = ambito.ServiceProvider.GetRequiredService<IUserStore<Utilizador>>();
            var carregado = (await store.FindByIdAsync(utilizador.Id.ToString(), ct))!;
            var login = await contexto.Set<LoginExterno>().SingleAsync(l => l.Id == alheio.Id, ct);
            login.UltimaUtilizacaoEm = host.Relogio.GetUtcNow().UtcDateTime;

            var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpdateAsync(carregado, ct));

            Assert.Equal("O UtilizadorStore só grava o utilizador: o contexto tem outras alterações pendentes.", excepcao.Message);
        }

        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(outro.Id)).UltimaUtilizacaoEm);
    }
}

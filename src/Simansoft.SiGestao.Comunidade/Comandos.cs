using System.Net;
using System.Net.Sockets;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api;
using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.SampleData;
using Simansoft.SiGestao.SampleData.Cenarios;

namespace Simansoft.SiGestao.Comunidade;

/// <summary>Comandos do executável da Comunidade.</summary>
public static class Comandos
{
    private const string MigracoesPendentes = "Há migrações pendentes; corra primeiro o comando migrar.";

    /// <summary>Regista o contexto, a empresa activa, o relógio e o numerador.</summary>
    /// <param name="servicos">Colecção de serviços do host.</param>
    /// <param name="sgbd">Valor de <c>Sgbd</c>.</param>
    /// <param name="cadeiaLigacao">Cadeia de ligação à base.</param>
    public static void RegistarServicos(IServiceCollection servicos, string sgbd, string cadeiaLigacao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        servicos.AddScoped<EmpresaActual>();
        servicos.AddDbContext<ComunidadeDbContext>(o => Sgbd.Configurar(o, sgbd, cadeiaLigacao));
        servicos.AddSingleton(TimeProvider.System);
        servicos.AddScoped<Numerador>();
        servicos.AddSiGestao<ComunidadeDbContext>();
        servicos.AddPermissoes();
    }

    /// <summary>Regista os serviços, as chaves da Data Protection (em <c>ProteccaoDados:Pasta</c>, se indicada) e monta o pipeline e os endpoints da API.</summary>
    /// <param name="construtor">Construtor do host.</param>
    /// <param name="sgbd">Valor de <c>Sgbd</c>.</param>
    /// <param name="cadeiaLigacao">Cadeia de ligação à base.</param>
    /// <returns>A aplicação, ainda por arrancar.</returns>
    public static WebApplication ConstruirHost(WebApplicationBuilder construtor, string sgbd, string cadeiaLigacao)
    {
        ArgumentNullException.ThrowIfNull(construtor);
        RegistarServicos(construtor.Services, sgbd, cadeiaLigacao);
        // Nome estável, igual entre as instâncias de uma instalação e distinto entre instalações (ProteccaoDados:Aplicacao):
        // por omissão seria a pasta do conteúdo, e duas instâncias com a mesma pasta de chaves recusariam os tokens uma da outra.
        var protecao = construtor.Services.AddDataProtection()
            .SetApplicationName(construtor.Configuration["ProteccaoDados:Aplicacao"] is { Length: > 0 } nome ? nome : "Simansoft.SiGestao.Comunidade");
        if (construtor.Configuration["ProteccaoDados:Pasta"] is { Length: > 0 } pasta)
        {
            protecao.PersistKeysToFileSystem(new DirectoryInfo(pasta));
        }

        // Só se aceita o X-Forwarded-For dos proxies configurados (sem a confiança por omissão no loopback).
        var proxies = construtor.Configuration.GetSection("ProxiesConfiaveis").GetChildren()
            .Select(p => IPAddress.TryParse(p.Value, out var ip) && (ip.AddressFamily != AddressFamily.InterNetwork || p.Value.Count(c => c == '.') == 3) ? ip : throw new InvalidOperationException($"O endereço em '{p.Path}' não é válido."))
            .ToList();
        var app = construtor.Build();
        // Com listas vazias o middleware confiaria em qualquer origem; sem proxies configurados não se lê o X-Forwarded-For.
        if (proxies.Count > 0)
        {
            var reencaminhados = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = null };
            reencaminhados.KnownProxies.Clear();
            reencaminhados.KnownIPNetworks.Clear();
            proxies.ForEach(reencaminhados.KnownProxies.Add);
            app.UseForwardedHeaders(reencaminhados);
        }

        app.UseSiGestao();
        app.MapSiGestao();
        app.MapOpenApi().AllowAnonymous();
        return app;
    }

    /// <summary>Executa o comando indicado em <paramref name="args"/>.</summary>
    /// <param name="args">Argumentos: <c>migrar</c>, <c>semear --cenario Nome</c>, ou nenhum para arrancar o host web.</param>
    /// <param name="entrada">Entrada padrão, de onde o <c>criar-administrador</c> e o <c>semear</c> de um cenário com utilizadores lêem a palavra-passe.</param>
    /// <param name="saida">Saída normal.</param>
    /// <param name="erro">Saída de erro.</param>
    /// <returns>Zero se correu bem; caso contrário, o código de erro.</returns>
    public static async Task<int> ExecutarAsync(string[] args, TextReader entrada, TextWriter saida, TextWriter erro)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(saida);
        ArgumentNullException.ThrowIfNull(erro);

        var migrar = args.Length > 0 && args[0] == "migrar";
        var semear = args.Length > 0 && args[0] == "semear";
        var criarAdministrador = args.Length > 0 && args[0] == "criar-administrador";
        if (args.Length > 0 && !migrar && !semear && !criarAdministrador && !args[0].StartsWith("--", StringComparison.Ordinal))
        {
            await erro.WriteLineAsync($"Comando desconhecido '{args[0]}'. Comandos válidos: migrar, semear, criar-administrador.");
            return 1;
        }

        WebApplicationBuilder builder;
        try
        {
            builder = WebApplication.CreateBuilder(args);
        }
        catch (FormatException)
        {
            // A mensagem do leitor de argumentos repete o argumento, que pode trazer um segredo.
            await erro.WriteLineAsync("Argumento inválido; use --chave=valor.");
            return 1;
        }

        var sgbd = builder.Configuration["Sgbd"];
        var cadeia = builder.Configuration["ConnectionStrings:SiGestao"];
        if (sgbd is not (Sgbd.PostgreSql or Sgbd.SqlServer))
        {
            await erro.WriteLineAsync(Sgbd.Invalido);
            return 1;
        }

        if (string.IsNullOrWhiteSpace(cadeia))
        {
            await erro.WriteLineAsync("Falta a cadeia de ligação 'ConnectionStrings:SiGestao'.");
            return 1;
        }

        Cenario[] cenarios = [new Demonstracao()];
        Cenario? escolhido = null;
        if (semear)
        {
            var nome = builder.Configuration["cenario"];
            escolhido = cenarios.FirstOrDefault(c => string.Equals(c.Nome, nome, StringComparison.Ordinal));
            if (escolhido is null)
            {
                await erro.WriteLineAsync($"Indique um cenário com --cenario. Cenários disponíveis: {string.Join(", ", cenarios.Select(c => c.Nome))}.");
                return 1;
            }
        }

        Utilizador? administrador = null;
        string? palavraPasse = null;
        if (criarAdministrador)
        {
            var email = builder.Configuration["email"];
            var nomeAdmin = builder.Configuration["nome"];
            // Uma opção sem valor faz o fornecedor tomar o argumento seguinte (por exemplo outra opção, com «--», «-» ou «/») como valor.
            if (PareceOpcao(email))
            {
                await erro.WriteLineAsync("Indique o email com --email.");
                return 1;
            }

            if (PareceOpcao(nomeAdmin))
            {
                await erro.WriteLineAsync("Indique o nome com --nome.");
                return 1;
            }

            try
            {
                administrador = new Utilizador(nomeAdmin, email, administradorInstalacao: true);
            }
            catch (ArgumentException ex)
            {
                await erro.WriteLineAsync(ex.Message.Split(" (Parameter", 2)[0]);
                return 1;
            }

            palavraPasse = await LerPalavraPasseAsync(entrada, erro);
            if (palavraPasse is null)
            {
                return 1;
            }
        }

        if (escolhido is not null && escolhido.CriarUtilizadores().Count > 0)
        {
            palavraPasse = await LerPalavraPasseAsync(entrada, erro);
            if (palavraPasse is null)
            {
                return 1;
            }
        }

        await using var app = ConstruirHost(builder, sgbd, cadeia);

        if (!migrar && !semear && !criarAdministrador)
        {
            await app.RunAsync();
            return 0;
        }

        using var ambito = app.Services.CreateScope();
        ambito.ServiceProvider.GetRequiredService<ContextoAuditoria>().Origem = OrigemAuditoria.Comando;
        var contexto = ambito.ServiceProvider.GetRequiredService<ComunidadeDbContext>();
        if (semear)
        {
            if ((await contexto.Database.GetPendingMigrationsAsync()).Any())
            {
                await erro.WriteLineAsync(MigracoesPendentes);
                return 1;
            }

            Func<string>? calcularHash = null;
            if (palavraPasse is not null)
            {
                var gestorSemear = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
                var modelo = escolhido!.CriarUtilizadores()[0];
                var utilizadorModelo = new Utilizador(modelo.Nome, modelo.Email);
                if (await ValidarPalavraPasseAsync(gestorSemear, utilizadorModelo, palavraPasse, erro) is { } recusa)
                {
                    return recusa;
                }

                calcularHash = () => gestorSemear.PasswordHasher.HashPassword(utilizadorModelo, palavraPasse);
            }

            try
            {
                var opcoes = ambito.ServiceProvider.GetRequiredService<DbContextOptions<ComunidadeDbContext>>();
                var auditoria = ambito.ServiceProvider.GetRequiredService<ContextoAuditoria>();
                await Semeador.SemearAsync(actual => new ComunidadeDbContext(opcoes, actual, auditoria), escolhido!, ambito.ServiceProvider.GetRequiredService<CatalogoPermissoes>(), calcularHash);
            }
            // Só a recusa do Semeador; os erros transitórios que o EF embrulha propagam-se com a pilha.
            catch (InvalidOperationException ex) when (ex.InnerException is null)
            {
                await erro.WriteLineAsync(ex.Message);
                return 1;
            }

            await saida.WriteLineAsync($"Cenário {escolhido!.Nome} aplicado.");
            return 0;
        }

        if (criarAdministrador)
        {
            var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
            if (await ValidarPalavraPasseAsync(gestor, administrador!, palavraPasse!, erro) is { } recusa)
            {
                return recusa;
            }

            if ((await contexto.Database.GetPendingMigrationsAsync()).Any())
            {
                await erro.WriteLineAsync(MigracoesPendentes);
                return 1;
            }

            if (await contexto.Set<Utilizador>().AnyAsync(u => u.AdministradorInstalacao && u.Activo))
            {
                await erro.WriteLineAsync("Já existe um administrador da instalação activo; os seguintes criam-se pela API.");
                return 1;
            }

            var criacao = await gestor.CreateAsync(administrador!, palavraPasse!);
            if (!criacao.Succeeded)
            {
                await erro.WriteLineAsync(string.Join(" ", criacao.Errors.Select(e => e.Description)));
                return 1;
            }

            await saida.WriteLineAsync($"Administrador da instalação criado: {administrador!.Email}.");
            return 0;
        }

        await contexto.Database.MigrateAsync();
        await saida.WriteLineAsync("Migrações aplicadas.");
        return 0;
    }

    /// <summary>Corre os validadores de palavra-passe; devolve 1 (e explica em <paramref name="erro"/>) se algum recusar, ou nulo se passar.</summary>
    private static async Task<int?> ValidarPalavraPasseAsync(UserManager<Utilizador> gestor, Utilizador utilizador, string palavraPasse, TextWriter erro)
    {
        foreach (var validador in gestor.PasswordValidators)
        {
            var validacao = await validador.ValidateAsync(gestor, utilizador, palavraPasse);
            if (!validacao.Succeeded)
            {
                await erro.WriteLineAsync(string.Join(" ", validacao.Errors.Select(e => e.Description)));
                return 1;
            }
        }

        return null;
    }

    private static bool PareceOpcao([System.Diagnostics.CodeAnalysis.NotNullWhen(false)] string? valor) =>
        string.IsNullOrWhiteSpace(valor) || valor[0] is '-' or '/';

    /// <summary>Lê a palavra-passe: num terminal, sem eco e duas vezes; redireccionada, uma linha. Devolve nulo (e explica em <paramref name="erro"/>) se falhar.</summary>
    private static async Task<string?> LerPalavraPasseAsync(TextReader entrada, TextWriter erro)
    {
        string? palavraPasse;
        if (ReferenceEquals(entrada, Console.In) && !Console.IsInputRedirected)
        {
            palavraPasse = await LerSemEcoAsync("Palavra-passe: ", erro);
            if (!string.IsNullOrEmpty(palavraPasse) && palavraPasse != await LerSemEcoAsync("Repita a palavra-passe: ", erro))
            {
                await erro.WriteLineAsync("As palavras-passe não coincidem.");
                return null;
            }
        }
        else
        {
            // Um ficheiro UTF-8 com BOM redireccionado com «<» traz o U+FEFF no início.
            palavraPasse = (await entrada.ReadLineAsync())?.TrimStart('\uFEFF');
        }

        if (string.IsNullOrEmpty(palavraPasse))
        {
            await erro.WriteLineAsync("Indique a palavra-passe pela entrada padrão; não se aceita como argumento.");
            return null;
        }

        return palavraPasse;
    }

    private static async Task<string> LerSemEcoAsync(string pergunta, TextWriter erro)
    {
        await erro.WriteAsync(pergunta);
        var texto = new System.Text.StringBuilder();
        ConsoleKeyInfo tecla;
        while ((tecla = Console.ReadKey(intercept: true)).Key != ConsoleKey.Enter)
        {
            if (tecla.Key == ConsoleKey.Backspace)
            {
                if (texto.Length > 0)
                {
                    // Um carácter fora do plano básico (um emoji, por exemplo) ocupa duas unidades UTF-16.
                    var apagar = texto.Length > 1 && char.IsSurrogatePair(texto[texto.Length - 2], texto[texto.Length - 1]) ? 2 : 1;
                    texto.Length -= apagar;
                }
            }
            else if (tecla.KeyChar == '\t' || !char.IsControl(tecla.KeyChar))
            {
                texto.Append(tecla.KeyChar);
            }
        }

        await erro.WriteLineAsync();
        return texto.ToString();
    }
}

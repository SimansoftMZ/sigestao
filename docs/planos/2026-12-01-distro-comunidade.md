# Distro Comunidade e migração Inicial — Plano

Fase 5 de 7 do sub-projecto 1 ([índice](2026-12-01-dados-distro.md)); especificação: [plataforma](../especificacoes/2026-11-30-plataforma-design.md), secções 5, 6, 9 (host), 10 e 12; ADR 0003, 0007, 0011, 0014, 0016 (substituído pelo 0027), 0017 e 0025. Branch `feat/distro-comunidade`, a partir da `main` em `72dedb5`, que já tem as fases 1 a 4 e 7.

## Objectivo
Criar a distro Comunidade: host ASP.NET Core sem endpoints de negócio, `ComunidadeDbContext`, migração `Inicial` para PostgreSQL e SQL Server e o comando `migrar`, com testes que a aplicam nos dois SGBD. Fecha a prova pendente dos ADR 0004 e 0007 no SQL Server 2025, regista a evidência no ADR 0027 (substituto do 0016) e confirma o critério 4 da fase 7 (a Comunidade fica sem migração nova).

**Fora:** `semear` e `SampleData` (fase 6); endpoints; deploy; medição do arranque sem modelo compilado (ADR 0003). O `Core`, o `Testing` e o `ci.yml` não mudam.

## Critérios de aceitação
1. Os testes abaixo passam: `ExecutarAsync_MigrarBaseVazia_AplicaInicial` nos dois SGBD, localmente com Docker e no CI; os outros sem Docker. Os das fases 1 a 4 e 7 continuam verdes.
2. Build sem avisos nem supressões IL; `dotnet format --verify-no-changes` passa; `rg -n "DbSet<|AddDbContextPool|AddPooledDbContextFactory" src` não encontra nada.
3. Os quatro projectos da distro dão `false` em `dotnet msbuild <projecto> -getProperty:IsAotCompatible -getProperty:IsPackable`, e `dotnet pack -o <pasta temporária>` só gera os pacotes do `Core` e do `Testing`. `dotnet list src/Simansoft.SiGestao.Comunidade package --include-transitive` não mostra `Testcontainers`, e `dotnet list src/Simansoft.SiGestao.Comunidade reference` não mostra o `Testing`.
4. Só entram o pacote `Microsoft.EntityFrameworkCore.Design` e a ferramenta `dotnet-ef`, ambos MIT e na versão do EF Core (11.0.0); as dependências transitivas que o pacote traz, na lista do critério 3, têm licença MIT, Apache-2.0, BSD ou PostgreSQL (ADR 0017).
5. Cada pasta `Migrations` tem só `*_Inicial.cs`, `*_Inicial.Designer.cs` e `ComunidadeDbContextModelSnapshot.cs`, gerados pelos comandos da secção 9 da especificação depois de `dotnet tool restore`, sem edições.
6. Critério 4 da fase 7 (ADR 0025): a `Inicial` gera-se sobre um `EntidadeDeEmpresa<T>()` que já cria a chave alternativa e o gerador do `EmpresaId`, e com a `ReferenciaDeEmpresa`, mas nada disso entra, porque a Comunidade não tem entidades de empresa. Prova: `rg -A1 "CreateTable\(" src --glob "*_Inicial.cs"` mostra uma só tabela por projecto, a `Empresa`, e `HasPendingModelChanges_ModeloDaComunidade_Falso` passa.
7. O ADR 0027 tem a evidência do CI deste pull request: imagens, versões dos motores e do EF Core, e tempo do job.

## Testes a escrever
Projecto novo `tests/Simansoft.SiGestao.Comunidade.Tests`, com o `.csproj` como o do `Core.Tests`, que refere o host e o `Testing`. Reutiliza o kit da fase 2: a fixture `ContentoresSgbd` e o `NovaBase()` dão a base, o `Configurar<TContext>` abre o contexto que verifica o `migrar`, e o `VerificadorModelo` verifica o modelo. O `Sgbds.cs` repete o do `Testing.Tests` (`Todos`, com o trait `Sgbd`, e `[assembly: AssemblyFixture(typeof(ContentoresSgbd))]`), porque o `Testing` não refere o xUnit (D14). Os comandos correm no processo do teste com `Comandos.ExecutarAsync(args, saida, erro)` e dois `StringWriter`, com `--Sgbd=<sgbd>` e `--ConnectionStrings:SiGestao=<cadeia>` nos argumentos, nunca em variáveis de ambiente, que o processo partilha. Os `ModeloTests` usam o contexto da `ComunidadeDesignTimeFactory`, que não liga à base. Antes do código, a falha são os projectos e os símbolos em falta.

| Ficheiro | Teste | Entrada | Resultado esperado |
|---|---|---|---|
| `ComandosTests.cs` | `ExecutarAsync_MigrarBaseVazia_AplicaInicial` (Theory por SGBD) | `migrar`, com a cadeia de `NovaBase()` (base ainda por criar) | 0; num `ComunidadeDbContext` aberto com `contentor.Configurar(new DbContextOptionsBuilder<ComunidadeDbContext>(), cadeia)`, `GetAppliedMigrationsAsync` dá uma só migração, que acaba em `_Inicial`, e `Set<Empresa>().CountAsync()` dá 0 |
| | `ExecutarAsync_SgbdInvalido_SaiComErro` | `migrar --Sgbd=Oracle` e uma cadeia qualquer | diferente de 0; o erro cita `PostgreSql` e `SqlServer` |
| | `ExecutarAsync_ComandoDesconhecido_SaiComErro` | `migarr` | diferente de 0, sem arrancar o host web; o erro lista `migrar` |
| `ModeloTests.cs` | `HasPendingModelChanges_ModeloDaComunidade_Falso` (Theory por SGBD) | `new ComunidadeDesignTimeFactory().CreateDbContext([sgbd])` | `false` |
| | `Verificar_ModeloDaComunidade_SemViolacoes` (Theory por SGBD) | o mesmo contexto; `GetService<IDesignTimeModel>().Model` | lista vazia |

Projectos e tipos novos, todos com `IsAotCompatible=false` e `IsPackable=false`, sem `[CLSCompliant]` nem anotações AOT (ver Riscos):
- `src/Simansoft.SiGestao.Comunidade.Data` (refere o `Core`): `public sealed class ComunidadeDbContext(DbContextOptions<ComunidadeDbContext> opcoes, EmpresaActual empresaActual) : SiGestaoDbContext`, com `OnModelCreating` que só chama `base`, onde está a `Empresa` (ainda sem módulos).
- `src/Simansoft.SiGestao.Comunidade` (`Microsoft.NET.Sdk.Web`, com `UserSecretsId`; refere o `Comunidade.Data` e os dois projectos de migrações, que lhe trazem os provedores):
  - `static class Sgbd`: `const string PostgreSql` e `SqlServer` (os valores do `ContentoresSgbd`, que o host não pode referir) e `void Configurar(DbContextOptionsBuilder opcoes, string? sgbd, string? cadeiaLigacao)`, que chama `UseNpgsql` ou `UseSqlServer` com o `MigrationsAssembly` do projecto de migrações desse provedor; outro valor, ou nenhum, dá `ArgumentException` que cita os dois. Serve as duas vias que a fase 4 deixa às distros, o `AddDbContext` e o `DbContextOptionsBuilder` da fábrica; em ambas, o `OnConfiguring` selado junta-lhe o `IsolamentoInterceptor`, e nenhum tipo da distro o sobrepõe.
  - `static class Comandos`: `Task<int> ExecutarAsync(string[] args, TextWriter saida, TextWriter erro)` cria o `WebApplication.CreateBuilder(args)`, lê dele `Sgbd` e `ConnectionStrings:SiGestao` (variáveis de ambiente, *user secrets* em Development e argumentos `--chave=valor`, que prevalecem) e regista `EmpresaActual` com `AddScoped` e `AddDbContext<ComunidadeDbContext>` sem pooling (ADR 0014). Despacha `args[0]`: `migrar` faz `MigrateAsync` num âmbito novo, sem empresa activa; nenhum argumento, ou um que comece por `--`, arranca o host web; outro valor escreve em `erro` os comandos válidos e devolve 1 (desvio 8). Um `Sgbd` inválido também escreve em `erro` e devolve 1. `Program.cs` só chama `Comandos` com `Console.Out` e `Console.Error`.
  - `ComunidadeDesignTimeFactory : IDesignTimeDbContextFactory<ComunidadeDbContext>`: `Sgbd.Configurar` num `DbContextOptionsBuilder<ComunidadeDbContext>`, com o `args[0]` e uma cadeia fictícia sem segredo, e `new ComunidadeDbContext(opcoes.Options, new EmpresaActual())`.
- `src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql` e `.SqlServer`: referem o `Comunidade.Data` e um só provedor; pasta `Migrations` gerada.

## Ficheiros a tocar
- `Directory.Packages.props`: `Microsoft.EntityFrameworkCore.Design` 11.0.0, a versão do `Relational`, que o EF exige igual; no host, com `PrivateAssets=all`.
- `Directory.Build.props`: o `AssemblyAttribute` do `CLSCompliant(true)` ganha a condição `'$(IsPackable)' != 'false'` (desvio 3); por ser de item, vê o `IsPackable` do projecto. Continua a ser preciso: as fases anteriores resolveram o CLS com `[CLSCompliant(false)]` nos membros do `Core` e do `Testing`, mas a migração gerada (`public partial class Inicial : Migration`, com `Up(MigrationBuilder)`) daria CS3009 e CS3001, e o código gerado não se edita.
- `.config/dotnet-tools.json` (novo): `dotnet-ef` 11.0.0.
- Os quatro projectos acima (novos); `SiGestao.slnx`: esses e o de testes.
- Só se o build der avisos no código gerado: `generated_code = true` nas pastas `Migrations` do `.editorconfig` (analisadores) ou `GenerateDocumentationFile=false` nos projectos de migrações (CS1591). Nunca se edita o código gerado nem se usa `NoWarn`.
- `tests/Simansoft.SiGestao.Comunidade.Tests/` (novo): `.csproj`, `Sgbds.cs`, `ComandosTests.cs`, `ModeloTests.cs`.
- `docs/adr/0027-ci-multiplataforma.md` (substitui o 0016): a evidência pendente (etapa do documentador).

## Riscos
- **Desvio à especificação:** com o `ComunidadeDbContext` no host, as migrações teriam de referir o host e o host as migrações, para o `migrar`: um ciclo. O `Comunidade.Data` desfaz-o (desvio 1), como o projecto `Modelo` da prova do ADR 0007, e fica coberto pelo `Comunidade.Tests`, como os projectos de migrações.
- **Segurança:** a cadeia de ligação nunca fica versionada nem nas mensagens de erro; a fábrica usa uma cadeia fictícia; os testes passam-na por argumento, só dentro do processo; não se activa `EnableSensitiveDataLogging`.
- **Portabilidade:** um projecto de migrações por provedor (ADR 0007), sem SQL à mão; `HasPendingModelChanges` falso e `VerificadorModelo` sem violações nos dois.
- **Concorrência:** o `MigrateAsync` usa o bloqueio de migração do EF, por isso dois `migrar` em simultâneo não se misturam; desde o EF Core 9 recusa também um modelo com alterações sem migração.
- **AOT:** a distro corre em JIT (ADR 0003 e 0014). Com `IsAotCompatible=false` os analisadores de trimming e AOT não correm, por isso o construtor anotado do `SiGestaoDbContext` não dá IL2026 nem IL3050 no `ComunidadeDbContext`, no `AddDbContext` nem na fábrica; nada se anota nem suprime.
- **CLS (regressão):** o atributo deixa de valer nos projectos não empacotáveis, que não são pacotes (ADR 0011). Se a condição o tirasse ao `Core` ou ao `Testing`, os `[CLSCompliant(false)]` deles dariam CS3021 e o build falhava; pela mesma razão, os projectos da distro não os levam.
- **Tempo do CI:** cada projecto de testes arranca os seus contentores (fixture de assembly) e os projectos correm em paralelo: passam a até três SQL Server ao mesmo tempo (~6 GB dos 16 GB do runner). O tempo vai para o ADR 0027; se o job passar dos 10 minutos, reavalia-se (ADR 0016, mantido pelo 0027).
- **Sem teste automático:** o ramo que arranca o host web, porque o teste ficaria bloqueado; verifica-se por revisão.

## Etapas condicionais
- **Revisão de dados:** sim; cria o `ComunidadeDbContext` e as migrações dos dois provedores.
- **Documentação:** sim. `docs/guias/criar-uma-distro.md`: os quatro projectos (`IsAotCompatible=false`, `IsPackable=false`, sem `CLSCompliant`), `dotnet tool restore`, os comandos `dotnet ef` reais, `Sgbd` e `ConnectionStrings:SiGestao` por variável de ambiente ou *user secrets*, o `migrar`, e as opções por `AddDbContext` e, na fábrica de desenho, por `DbContextOptionsBuilder`, porque o `OnConfiguring` está selado. `docs/arquitectura/visao-geral.md`: o `Comunidade.Data` no diagrama, e a frase «Ainda não existem módulos nem distro…» passa a dizer só que não há módulos. ADR 0027 (substituto do 0016): a evidência só existe depois do primeiro CI verde do pull request; o documentador corre então, com os dados do log (imagens do Testcontainers, versões dos motores pela asserção do `ContentoresTests`, versão do EF Core e tempo do job).

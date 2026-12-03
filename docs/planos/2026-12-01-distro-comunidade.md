# Distro Comunidade e migração Inicial — Plano

Fase 5 de 6 do sub-projecto 1 ([índice](2026-12-01-dados-distro.md)); especificação: [plataforma](../especificacoes/2026-11-30-plataforma-design.md), secções 5, 9 (host) e 10; ADR 0003, 0007 e 0016 (substituído pelo 0027). Branch `feat/distro-comunidade`.

## Objectivo
Criar a distro Comunidade: host ASP.NET Core sem endpoints de negócio, `ComunidadeDbContext`, migração `Inicial` para PostgreSQL e SQL Server e o comando `migrar`, com testes que a aplicam nos dois SGBD. Fecha a prova pendente dos ADR 0004 e 0007 no SQL Server 2025 e regista a evidência no ADR 0027 (substituto do 0016).

**Fora:** `semear` e `SampleData` (fase 6); endpoints; deploy; medição do arranque sem modelo compilado (ADR 0003, Fase 2).

## Critérios de aceitação
1. Os testes abaixo passam nos dois SGBD, localmente com Docker e no CI.
2. Build sem avisos nem supressões IL; `dotnet format --verify-no-changes` passa.
3. Os quatro projectos da distro têm `IsAotCompatible=false` e `IsPackable=false`; `dotnet list src/Simansoft.SiGestao.Comunidade package --include-transitive` não mostra `Testcontainers`, e o host não refere o `Testing`.
4. Cada projecto de migrações tem só a migração `Inicial` e o snapshot, gerados pelos comandos da secção 9 da especificação depois de `dotnet tool restore`, sem edições.
5. O ADR 0027 tem a evidência do CI deste pull request: versões dos motores e do EF Core, e tempo do job.

## Testes a escrever
Projecto novo `tests/Simansoft.SiGestao.Comunidade.Tests`, que refere o host e o `Testing` (`Sgbds.cs` e fixture `ContentoresSgbd` como na fase 2). Os comandos correm no processo do teste com `Comandos.ExecutarAsync(args, saida, erro)` e `--Sgbd=<sgbd>` e `--ConnectionStrings:SiGestao=<NovaBase()>` nos argumentos. Antes do código, a falha são os projectos e os símbolos em falta.

| Ficheiro | Teste | Entrada | Resultado esperado |
|---|---|---|---|
| `ComandosTests.cs` | `ExecutarAsync_MigrarBaseVazia_AplicaInicial` (Theory por SGBD) | `migrar` numa base nova | 0; uma migração aplicada, que acaba em `_Inicial`; `Set<Empresa>()` consultável |
| | `ExecutarAsync_SgbdInvalido_SaiComErro` | `migrar` com `--Sgbd=Oracle` | diferente de 0; o erro cita `PostgreSql` e `SqlServer` |
| | `ExecutarAsync_ComandoDesconhecido_SaiComErro` | `migarr` | diferente de 0; o erro lista `migrar` |
| `ModeloTests.cs` | `HasPendingModelChanges_ModeloDaComunidade_Falso` (Theory por SGBD) | contexto configurado com `Sgbd.Configurar` | `false` |
| | `Verificar_ModeloDaComunidade_SemViolacoes` (Theory por SGBD) | `GetService<IDesignTimeModel>().Model` | lista vazia |

Projectos e tipos novos, todos com `IsAotCompatible=false` e `IsPackable=false`:
- `src/Simansoft.SiGestao.Comunidade.Data`: `sealed class ComunidadeDbContext : SiGestaoDbContext`, construtor `(DbContextOptions<ComunidadeDbContext>, EmpresaActual)` e `OnModelCreating` que só chama `base` (ainda sem módulos).
- `src/Simansoft.SiGestao.Comunidade` (`Microsoft.NET.Sdk.Web`, com `UserSecretsId`; refere o `Comunidade.Data` e os dois projectos de migrações):
  - `static class Sgbd`: `PostgreSql`, `SqlServer` e `Configurar(DbContextOptionsBuilder, string sgbd, string cadeiaLigacao)`, que escolhe o provedor e o `MigrationsAssembly`; outro valor dá `ArgumentException`.
  - `static class Comandos`: `Task<int> ExecutarAsync(string[] args, TextWriter saida, TextWriter erro)` lê `Sgbd` e `ConnectionStrings:SiGestao` da configuração (variáveis de ambiente, *user secrets* ou argumentos), regista `EmpresaActual` com âmbito por pedido e `AddDbContext` sem pooling, e despacha `args[0]`: `migrar` (`MigrateAsync`); nenhum comando, ou uma opção `--…`, arranca o host web; outro valor é erro. `Program.cs` só chama `Comandos`.
  - `ComunidadeDesignTimeFactory : IDesignTimeDbContextFactory<ComunidadeDbContext>`: provedor pelo `args[0]`, por `Sgbd.Configurar`, com uma cadeia fictícia sem segredo.
- `src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql` e `.SqlServer`: referem o `Comunidade.Data` e um só provedor; pasta `Migrations` gerada.

## Ficheiros a tocar
- `Directory.Packages.props`: `Microsoft.EntityFrameworkCore.Design` (MIT, dependências MIT), com `PrivateAssets=all` no host.
- `Directory.Build.props`: o `CLSCompliant(true)` passa a aplicar-se só a projectos empacotáveis (`'$(IsPackable)' != 'false'`); o código gerado das migrações deriva de tipos do EF, e o ADR 0011 fala de pacotes.
- `.config/dotnet-tools.json` (novo): `dotnet-ef` na versão do EF Core.
- Os quatro projectos acima (novos) e `SiGestao.slnx`; `.editorconfig`: `generated_code = true` nas pastas `Migrations`, só se os analisadores dispararem no código gerado.
- `tests/Simansoft.SiGestao.Comunidade.Tests/` (novo): `.csproj`, `Sgbds.cs`, `ComandosTests.cs`, `ModeloTests.cs`.
- `docs/adr/0027-ci-multiplataforma.md` (substitui o 0016): secção «Evidência» (etapa do documentador).

## Riscos
- **Desvio à especificação:** com o `ComunidadeDbContext` no host, as migrações teriam de referir o host e o host as migrações, para o `migrar`: um ciclo. O `Comunidade.Data` desfaz-o, como o projecto `Modelo` da prova do ADR 0007, e fica coberto pelo `Comunidade.Tests`, como os projectos de migrações.
- **Segurança:** a cadeia de ligação nunca fica versionada; a fábrica de desenho usa uma cadeia fictícia; os testes passam-na por argumento só dentro do processo.
- **Portabilidade:** um projecto de migrações por provedor (ADR 0007); `HasPendingModelChanges` falso nos dois.
- **Concorrência:** o `MigrateAsync` usa o bloqueio de migração do EF; dois `migrar` em simultâneo não se misturam.
- **AOT:** a distro corre em JIT (ADR 0003); sem analisadores de AOT nestes projectos, os avisos do construtor anotado não aparecem.
- **Código gerado:** analisadores como o CA1861 resolvem-se com `generated_code = true`; nunca se edita código gerado.
- **Regressão:** o `CLSCompliant` deixa de valer nos projectos não empacotáveis, que não são pacotes.

## Etapas condicionais
- **Revisão de dados:** sim; cria o `ComunidadeDbContext` e as migrações dos dois provedores.
- **Documentação:** sim. `docs/guias/criar-uma-distro.md`: os quatro projectos, `dotnet tool restore`, os comandos `dotnet ef` reais, `Sgbd` e `ConnectionStrings:SiGestao` por variável de ambiente ou *user secrets*, e `migrar`. `docs/arquitectura/visao-geral.md`: o `Comunidade.Data` no diagrama. ADR 0016: a evidência só existe depois do primeiro CI verde do pull request; o documentador corre então, com os dados do log (imagens do Testcontainers, versões dos motores pela asserção do `ContentoresTests`, versão do EF Core e tempo do job).

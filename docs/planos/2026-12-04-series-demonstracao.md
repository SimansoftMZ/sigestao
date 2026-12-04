# Fase 5 da numeração — `series-demonstracao`

Fase 5 de `docs/planos/2026-12-03-numeracao.md`. Contrato: secção «Fase 5» desse plano, com as sete decisões e as interpretações; `docs/especificacoes/2026-11-30-numeracao-design.md` (secção 5, «Registo»; secção 7; critério 6); `docs/especificacoes/2026-11-30-plataforma-design.md` (definição do `Semeador`, que acaba o desvio 2 de `2026-12-01-dados-ficticios.md`). ADR 0014, 0015, 0018, 0025 e 0028. Onde a especificação e o plano geral divergem, vale o plano geral.

## Objectivo

O cenário `Demonstracao` passa a ter as 26 séries da secção 7 (`FT A` e `NC A` nas três fixas, `FT A` nas vinte geradas; a `FT A` da primeira fixa continua do 1234, última data 2026-06-30), e o `Semeador` grava as empresas com um contexto sem empresa activa e as séries de cada empresa com um contexto próprio, na mesma ligação e na mesma transacção serializável. O host da Comunidade regista `TimeProvider.System` (singleton) e o `Numerador` (âmbito por pedido).
**Fora:** `ROADMAP.md` (pull request de fecho); `Core`, `Testing`, modelo EF Core e migrações (nenhum ficheiro muda); `Sgbd.cs` (não é preciso: ver `Semeador.cs` em «Ficheiros a tocar»); numerar documentos no cenário.

## Critérios de aceitação

1. `dotnet build` passa com avisos como erros e `git diff origin/main -- src | rg "IL[23][0-9]{3}"` não dá resultados; `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.
2. Os testes novos do `DemonstracaoTests` e o do `ComandosTests` passam nas quatro linhas do CI (sem Docker, sem trait); os do `SemearTests` passam em todas as linhas de `Sgbds.Todos`.
3. Os testes existentes continuam verdes; no `SemearTests` só mudam o auxiliar `Abrir` e o teste da concorrência (abaixo).
4. `git diff --name-only origin/main...HEAD -- src` lista só `SampleData/Cenarios/Cenario.cs`, `Cenarios/Demonstracao.cs`, `Cenarios/SerieFicticia.cs` (novo), `SampleData/Semeador.cs` e `Comunidade/Comandos.cs`; `Directory.Packages.props` não muda.

## Testes a escrever

Antes do código, a falha é só de compilação, pelos símbolos em falta; o `testador` confirma-o. Theory por SGBD com `[MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]`, que já põe o trait `Sgbd` (as linhas windows-latest e macos-26-intel filtram por ele); os `[Fact]` não usam contentor nem trait. `new[] { ... }` antes de extensões sobre colecções (`CS9176`). O auxiliar `SemearTests.Abrir` passa a receber a `EmpresaActual` (as leituras passam `new EmpresaActual()`). Membros novos de produção: `SerieFicticia`, `Cenario.CriarSeries`, a assinatura nova de `Semeador.SemearAsync` e `Comandos.RegistarServicos` (ver «Ficheiros a tocar»).

| Ficheiro | Nome | Entrada → resultado |
|---|---|---|
| `SampleData.Tests/Cenarios/DemonstracaoTests.cs` | `CriarSeries_EmpresasFixas_FtAENcA` | as três primeiras de `CriarEmpresas()` → cada uma com `(TipoDocumento, Codigo)` = `("FT","A"), ("NC","A")` |
| idem | `CriarSeries_EmpresasGeradas_SoFtASemContinuacao` | as outras vinte → cada uma exactamente `[new SerieFicticia("FT", "A")]` |
| idem | `CriarSeries_PrimeiraFixa_FtAContinuaDo1234` | as 23 → 26 séries; a única com `UltimoNumero` é a da primeira fixa, igual a `new SerieFicticia("FT", "A", 1234, new DateOnly(2026, 6, 30))` |
| idem | `CriarSeries_DuasExecucoes_Iguais` | dois `new Demonstracao()` → sequências `(NumeroFiscal, série)` iguais, pela mesma ordem |
| `Comunidade.Tests/SemearTests.cs` | `ExecutarAsync_SemearDemonstracao_GravaSeriesEContinuacao` (Theory) | `migrar`, `semear --cenario Demonstracao` → 0; séries lidas com `IgnoreQueryFilters().AsNoTracking()` e juntas às empresas por `EmpresaId`: 26, com o conjunto `(NumeroFiscal, TipoDocumento, Codigo)` do cenário; um só `ContadorSerie`, da `FT A` de `400000001`, `Ano` 2026, `UltimoNumero` 1234, `UltimaData` 2026-06-30 |
| idem | `NumerarAsync_FtAPrimeiraFixaDepoisDeSemear_DaFtA20261235` (Theory) | `migrar`, `semear`; `ComunidadeDbContext` com a `EmpresaActual` da `400000001`, `BeginTransactionAsync`, `Id` da `FT A` lido pelo filtro «Empresa», `new Numerador(new RelogioFixo(2026-07-02T12:00Z)).NumerarAsync(contexto, id, new DateOnly(2026, 7, 1), ct)` → `ToString() == "FT A2026/1235"` |
| idem | `SemearAsync_FalhaNasSeriesDeUmaEmpresa_NaoGravaNada` (Theory) | `migrar`; `Semeador.SemearAsync(a => Abrir(contentor, cadeia, a), new CenarioSerieRepetida(), ct)`, cenário privado com uma empresa `PT`/`500000001` e duas `SerieFicticia("FT", "A")` → `ThrowsAnyAsync<DbUpdateException>`; 0 empresas e 0 séries (a falha no contexto da empresa desfaz as empresas do contexto raiz: mesma transacção) |
| idem | `SemearAsync_DoisEmSimultaneo_SoUmGrava` (alterado) | fábricas `a => Abrir(contentor, cadeia, a, ponto)`, um `PontoDeEncontro` por lado, partilhado pelos contextos desse lado (a primeira leitura continua a do contexto raiz) → como hoje, e 26 séries se ganhou o `Demonstracao`, 0 se ganhou o `CenarioPt` |
| `Comunidade.Tests/ComandosTests.cs` | `RegistarServicos_Host_ResolveNumeradorETimeProvider` (`[Fact]`) | `new ServiceCollection()`, `Comandos.RegistarServicos(s, Sgbd.PostgreSql, "Host=ficticio;Database=x")`, `BuildServiceProvider(validateScopes: true)`, dois âmbitos → `TimeProvider` é `TimeProvider.System`; `Numerador` igual dentro do âmbito e diferente entre âmbitos |

## Ficheiros a tocar

- `SampleData/Cenarios/SerieFicticia.cs` (novo): `public sealed record SerieFicticia(string TipoDocumento, string Codigo, int? UltimoNumero = null, DateOnly? UltimaData = null)`. É público no `SampleData`, por isso o `SampleData.Tests` lê a continuação sem `InternalsVisibleTo` nem membros novos no `Core` (`Serie.Contadores` é interno), e a igualdade de valor dá o «igual em cada execução» (dúvida 1).
- `SampleData/Cenarios/Cenario.cs`: `public virtual IReadOnlyList<SerieFicticia> CriarSeries(Empresa empresa) => [];` quem só tem empresas (o `CenarioPt`, o exemplo do guia) compila igual. `Cenarios/Demonstracao.cs`: `CriarSeries` pelo `NumeroFiscal` (`400000001` a `400000003` são as fixas).
- `SampleData/Semeador.cs`: `SemearAsync(Func<EmpresaActual, SiGestaoDbContext> criarContexto, Cenario cenario, CancellationToken cancelamento = default)`, `[CLSCompliant(false)]`, substitui a actual. Contexto raiz `criarContexto(new EmpresaActual())`, `BeginTransactionAsync(Serializable)`, recusa como hoje, empresas de uma só chamada a `CriarEmpresas()` e `SaveChangesAsync`; para cada empresa com séries, `EmpresaActual` nova com `Definir(empresa.Id)`, `criarContexto`, `Database.SetDbConnection(raiz.Database.GetDbConnection())` (sem posse), `Database.UseTransactionAsync(transaccao.GetDbTransaction())`, `Set<Serie>().AddRange(new Serie(s.TipoDocumento, s.Codigo, s.UltimoNumero, s.UltimaData))`, `SaveChangesAsync`, descarte; no fim, `CommitAsync`. A fábrica devolve sempre um contexto novo configurado por cadeia; o `SetDbConnection` troca a ligação antes de abrir, por isso nem o `Sgbd.cs` nem o `ContentorSgbd.Configurar` aceitam `DbConnection`.
- `Comunidade/Comandos.cs`: os registos passam para `public static void RegistarServicos(IServiceCollection servicos, string sgbd, string cadeiaLigacao)` (`AddScoped<EmpresaActual>()`, `AddDbContext` com `Sgbd.Configurar`, `AddSingleton(TimeProvider.System)`, `AddScoped<Numerador>()`), chamado pelo `ExecutarAsync`; no `semear`, a fábrica é `actual => new ComunidadeDbContext(opcoes, actual)`, com as `DbContextOptions<ComunidadeDbContext>` do âmbito que já existe. Sem reflexão nem SQL; `catch` e mensagens iguais.
- Os três ficheiros de testes da tabela; `docs/guias/criar-uma-distro.md` e `docs/guias/testes.md` (documentador).

## Riscos

- **`SetDbConnection` sobre opções com cadeia:** o EF só recusa trocar uma ligação aberta, e a do contexto novo ainda não abriu; o `UseTransaction` exige a `DbConnection` da transacção, que é a mesma. Se o Npgsql ou o SqlClient recusarem, o codificador pára e devolve ao responsável a alternativa (sobrecargas com `DbConnection` no `Sgbd.cs` e no `ContentorSgbd`, que mexe no `Testing`).
- **Concorrência:** o impasse do SQL Server continua no `INSERT` das empresas do contexto raiz; no PostgreSQL o SSI pode recusar nas séries ou na confirmação, sempre com excepções que o teste já aceita. Uma ligação por `semear`.
- **Regressão, API e CI:** a assinatura pública do `SemearAsync` muda (sem versão publicada, aceite no plano geral); o `CriarSeries` virtual mantém compilável quem só tem empresas. Mais três Theory por linha: mais bases no LocalDB (ADR 0027) e no Azure SQL Database.
- **Portabilidade:** só `Add`/`SaveChanges` sobre o modelo existente e `Serializable` como hoje; sem SQL (ADR 0028) e sem escritas em lote, que o interceptor recusaria.
- **AOT:** `SampleData` é `IsAotCompatible`; `Set<Serie>()` com tipo concreto. Se `SetDbConnection`, `UseTransactionAsync` ou `GetDbTransaction` derem IL2026/IL3050, o `SemearAsync` leva `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]`, como o construtor do `SiGestaoDbContext`; nunca se suprime.
- **Segurança:** o `semear` continua a recusar bases com empresas; as séries de cada empresa gravam-se só com ela activa (o `SaveChanges` recusa outra); mensagens sem cadeia de ligação.

## Etapas condicionais

- **Revisão de dados: não.** Grava dados pelo modelo existente; sem modelo nem migração.
- **Documentação: sim.** `criar-uma-distro.md`: `RegistarServicos` com `TimeProvider.System` (singleton) e `Numerador` (âmbito por pedido); com `EnableRetryOnFailure`, a transacção (e o `Semeador.SemearAsync`) dentro de `CreateExecutionStrategy().ExecuteAsync`; cenários próprios com `CriarSeries` e `SerieFicticia`, e quem junta o `Demonstracao` delega também o `CriarSeries`. `testes.md`: o cenário com séries e a continuação, e o `Semeador` com um contexto por empresa na mesma transacção. Glossário: não; a definição do `Semeador` continua certa.

## Dúvidas, decididas

O responsável aprovou o plano e as duas recomendações em 2026-12-04.

1. **Séries do cenário como `SerieFicticia` ou como `Serie`.** O plano geral pede um teste unitário da continuação, mas a `Serie` só a expõe por `Contadores`, interno. Recomendação: `SerieFicticia`. Alternativa: `CriarSeries` devolve `Serie` e o `Core.csproj` ganha `InternalsVisibleTo` para o `SampleData.Tests`.
2. **«Âmbito por empresa» (ADR 0015).** O `Semeador` não cria âmbitos de DI: cria uma `EmpresaActual` e um contexto por empresa, que são o estado do âmbito. Recomendação: aceitar sem ADR novo; a regra (mudar de empresa exige `EmpresaActual` e contexto novos) mantém-se.

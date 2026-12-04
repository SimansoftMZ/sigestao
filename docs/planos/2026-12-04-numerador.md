# Fase 3 da numeração — `numerador`

Fase 3 de `docs/planos/2026-12-03-numeracao.md`. Contrato: `docs/especificacoes/2026-11-30-numeracao-design.md` (N1, N2, N5, N6, N7, N8; secções 5, 6, 8, 10 e 11) e ADR 0015, 0018, 0025, 0027 e 0028. Decisões do plano geral: 2 (todas as linhas de `Sgbds.Todos` contam; se a linha `azure` falhar o teste das 50 tarefas, a fase pára), 5 (o numerador larga o contador se a gravação falhar), 6 (contador alterado aceite pelo `SaveChanges`) e 7 (impasses fora do âmbito). Interpretações 1 (tipo e código lidos da `Serie`, sem tracking, depois do bloqueio) e 2 (`RelogioFixo` do kit). Onde a especificação e o plano geral divergem, vale o plano geral.

## Objectivo

O `Core` passa a ter o `Numerador`, que atribui o número seguinte de uma série dentro da transacção do chamador: recusa o que não pode numerar, bloqueia a série com o `ExecuteUpdate` do EF, verifica a data contra a última e contra o dia local da empresa, e avança ou cria o contador do ano. Os testes de integração provam, nos SGBD, que não há buracos nem repetições com escritas em simultâneo e que séries diferentes não se bloqueiam.
**Fora:** o interceptor de escritas em lote (fase 4: `IsolamentoInterceptor.cs` não muda; o `ExecuteUpdate` só da `Versao` já passa, como no `EscritasEmLoteTests`); séries no `Demonstracao`, registo do `Numerador` e do `TimeProvider` no host, `SampleData` (fase 5); como o chamador reconhece um impasse (decisão 7). Sem migração nem alteração ao modelo.

## Critérios de aceitação

1. `dotnet build` passa com avisos como erros; `git diff origin/main -- src | rg "SuppressMessage|NoWarn|pragma warning disable"` sai vazio (critério 1 da especificação).
2. `NumeradorTests` passa em todas as linhas de `Sgbds.Todos`: `ubuntu-latest` (PostgreSQL 19, SQL Server 2025), `azure` (PostgreSQL 18, Azure SQL Database), `windows-latest` (LocalDB) e, localmente em ARM64, PostgreSQL 19 e o contentor do Azure SQL Database (critério 3).
3. `NumeradorConcorrenciaTests` passa nas mesmas linhas (critério 2). Se falhar na linha do Azure SQL Database (RCSI e *optimized locking*), ou se o teste das séries independentes falhar no SQL Server, a fase pára e a decisão volta ao responsável; não se contorna com SQL de um SGBD nem com sugestões de bloqueio (ADR 0018 e 0028).
4. `git diff --name-only origin/main -- src` lista só `src/Simansoft.SiGestao.Core/Numeracao/Numerador.cs`; `rg "FromSql|SqlQuery|ExecuteSql" src/Simansoft.SiGestao.Core` sai vazio; `ModeloTests.HasPendingModelChanges_ModeloDaComunidade_Falso` (reutilizado) continua verde.
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; `git diff origin/main -- Directory.Packages.props` sai vazio (critérios 7 e 9).

## Testes a escrever

Todos de integração (Theory, `Sgbds.Todos`, `BaseTeste`; A é `Africa/Maputo`, B é `Europe/Lisbon`), com o `RelogioFixo` a 2026-07-15 10:00 UTC salvo indicação. A série grava-se noutro contexto, como no `SeriePersistenciaTests`; «continuação» é `new Serie("FT","A",1234, 2026-06-30)`. Cada numeração abre a sua transacção. Nas recusas, verifica-se que o contador e a `Versao` da série ficam como estavam.

| Ficheiro (em `tests/Simansoft.SiGestao.Core.Tests/`) | Nome | Entrada → resultado esperado |
|---|---|---|
| `Numeracao/NumeradorTests.cs` | `NumerarAsync_SerieSemContador_CriaContadorCom1` | `FT A` sem continuação, data 2026-07-01, commit → `FT A2026/1`; contador `(2026, 1, 2026-07-01, Versao 1)`; série com `Versao == 2` |
| idem | `NumerarAsync_DuasNumeracoes_ContadorComUltimoNumeroDataEVersao` | 07-01 e 07-02, duas transacções → 1 e 2; um só contador `(Ano 2026, 2, 2026-07-02, Versao 2)`; série `Versao == 3` |
| idem | `NumerarAsync_Continuacao1234_Devolve1235` | continuação, 2026-07-01 → `ToString() == "FT A2026/1235"`; contador `Versao == 2` |
| idem | `NumerarAsync_RollbackENovaTransaccaoNoMesmoContexto_DevolveMesmoNumero` | continuação; no mesmo contexto: numerar → 1235, rollback; nova transacção, numerar → 1235, commit; contador 1235, `Versao == 2`. Prova o passo 3: sem largar o contador seguido, o EF devolvia a instância com 1235 e dava `DbUpdateConcurrencyException` |
| idem | `NumerarAsync_GravacaoFalha_LargaContadorEDeixaPassarExcepcao` | contexto com `FalhaNaGravacao` (um `SaveChangesInterceptor` do teste que lança `DbUpdateException` no primeiro `SavingChangesAsync`); continuação → a mesma excepção; `ChangeTracker.HasChanges()` falso e nenhum `ContadorSerie` seguido; rollback, nova transacção no mesmo contexto → 1235 (decisão 5) |
| idem | `NumerarAsync_PrimeiroDocumentoDoAnoNovo_RecomecaEm1EAnoAnteriorContinua` | relógio 2027-01-15; continuação; 2027-01-10 → `FT A2027/1`; depois 2026-12-31 → `FT A2026/1235`; dois contadores, `Ano` 2027 e 2026 |
| idem | `NumerarAsync_DataIgualAUltima_Aceita` | continuação, 2026-06-30 → 1235, `UltimaData` 2026-06-30 |
| idem | `NumerarAsync_DataAnteriorAUltima_LancaArgumentException` | continuação, 2026-06-29 → `ArgumentException`, `ParamName == "data"`; contador 1234, 2026-06-30, `Versao 1` |
| idem | `NumerarAsync_PrimeiroDeJaneiroNaViragemEmMaputo_Aceita` | relógio 2026-12-31 22:30 UTC, empresa A, 2027-01-01 → `FT A2027/1` |
| idem | `NumerarAsync_DataPosteriorAoDiaLocal_LancaArgumentException` | mesmo relógio, empresa A, 2027-01-02 → `ArgumentException`, `ParamName == "data"`; nenhum contador |
| idem | `NumerarAsync_PrimeiroDeJaneiroEmLisboa_LancaArgumentException` | mesmo relógio, série e contexto da empresa B, 2027-01-01 → recusa (em Lisboa ainda é 31/12): o fuso é o da empresa activa |
| idem | `NumerarAsync_SemTransaccao_LancaInvalidOperationException` | sem `BeginTransactionAsync` → mensagem exacta |
| idem | `NumerarAsync_AlteracoesPendentes_LancaInvalidOperationException` | `Sgbds.Com(EntityState.Added, Modified, Deleted)` sobre um `RegistoTeste` (novo; lido e com `Descricao` mudada; lido e removido) → mensagem exacta; o registo fica como estava |
| idem | `NumerarAsync_SemEmpresaActiva_LancaInvalidOperationException` | `bd.Abrir(null)` com transacção → mensagem exacta |
| idem | `NumerarAsync_SerieDeOutraEmpresa_LancaArgumentException` | série de B, contexto de A → `ParamName == "serieId"`, mensagem igual à da série inexistente; série de B com `Versao == 1` |
| idem | `NumerarAsync_SerieInexistente_LancaArgumentException` | `Guid.CreateVersion7()` → `ParamName == "serieId"` |
| `Numeracao/NumeradorConcorrenciaTests.cs` (colecção sem paralelismo; `Timeout = 120_000`) | `NumerarAsync_50TarefasNaMesmaSerie_Numeros1a50SemRepeticoesNemBuracos` | `FT A` sem continuação; 50 tarefas largadas juntas por um `TaskCompletionSource`, cada uma com contexto, transacção e commit próprios, data 2026-07-01 → números ordenados iguais a 1..50; contador 50, `Versao 50`; série `Versao 51` |
| idem | `NumerarAsync_SerieAComTransaccaoAberta_SerieBNumeraNoPrazo` | `FT A` com continuação e `FT B` em A; contexto 1 numera A e deixa a transacção aberta; contexto 2 numera B com `WaitAsync(5 s)` → `FT B2026/1`; depois commit dos dois; contador de A com 1235 |

**Mensagens** (constantes, sem dados de empresa): sem transacção, «Numerar exige uma transacção activa.»; pendentes, «Numerar exige um contexto sem alterações pendentes: numere antes de adicionar o documento.»; sem empresa, «Não há empresa activa para numerar.» (três `InvalidOperationException`, `Assert.Equal` na mensagem); série, «A série não existe na empresa activa.» (`ArgumentException`, `serieId`); data anterior, «A data do documento não pode ser anterior à do último documento da série.»; data futura, «A data do documento não pode ser posterior ao dia actual da empresa.» (`ArgumentException`, `data`). Nas `ArgumentException`, `Assert.StartsWith(..., StringComparison.Ordinal)`, como no `SerieTests`.

**Membros novos:** `public sealed class Numerador` com `Numerador(TimeProvider relogio)` (`ArgumentNullException.ThrowIfNull`) e `[CLSCompliant(false)] public async Task<NumeroDocumento> NumerarAsync(SiGestaoDbContext contexto, Guid serieId, DateOnly data, CancellationToken ct)`. No teste: `BaseTeste.Abrir(Guid? empresa, params IInterceptor[] interceptores)`, como o `Abrir` do `SemearTests`; `FalhaNaGravacao` privada no `NumeradorTests`; `[CollectionDefinition(nameof(NumeradorConcorrenciaTests), DisableParallelization = true)]`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Numeracao/Numerador.cs` (novo), por esta ordem, com `ConfigureAwait(false)` em cada `await`:
  - recusas: `CurrentTransaction` nulo; `ChangeTracker.DetectChanges()` e `HasChanges()` (cobre `Added`, `Modified` e `Deleted` de qualquer entidade, também com a detecção automática desligada); `EmpresaActualId` nulo;
  - passo 1: `Set<Serie>().Where(s => s.Id == serieId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Versao, x => x.Versao + 1), ct)`; 0 linhas → recusa; depois lê a `Serie` com `AsNoTracking` (interpretação 1);
  - passo 2: lê a `Empresa` activa com `AsNoTracking` e compara com `empresa.Hoje(relogio)` (reutiliza o cálculo da fase 1);
  - passo 3: põe `Detached` as entradas `ContadorSerie` com este `SerieId`; lê com `AsTracking()` (o contexto pode ter `NoTracking` por omissão) o de `(serieId, data.Year)`; se nulo, `Add(new ContadorSerie(serieId, data.Year, 1, data))`; se `data < UltimaData`, recusa; senão `UltimoNumero += 1` e `UltimaData = data`. O `Ano` vem sempre de `data.Year`, por isso os invariantes que o `Preparar` não valida (número que não desce, data que não recua, `Ano` igual ao da `UltimaData`) ficam garantidos aqui;
  - passo 4: `SaveChangesAsync`; se lançar, põe o contador `Detached` e relança (`throw;`);
  - passo 5: `new NumeroDocumento(serie.TipoDocumento, serie.Codigo, data.Year, contador.UltimoNumero)`.
- `tests/.../Numeracao/NumeradorTests.cs` e `NumeradorConcorrenciaTests.cs` (novos) e `tests/.../Dados/BaseTeste.cs` (parâmetro de interceptores), pelo testador.
- `docs/guias/convencoes.md`, `docs/guias/testes.md`, `docs/arquitectura/visao-geral.md` (documentador; ver etapas).

## Riscos

- **Azure SQL Database (decisão 2):** com RCSI e *optimized locking*, espera-se que o segundo `UPDATE` da mesma linha espere pelo commit e que a leitura seguinte veja o contador confirmado; não está provado. Falha → critério 3.
- **Séries independentes no SQL Server:** sem RCSI, a leitura do contador de B só não esbarra no contador de A, bloqueado, se o motor procurar por `IX_ContadorSerie_Serie_Ano`; numa tabela pequena pode preferir varrer. Falha → critério 3, sem sugestões de índice no SQL.
- **Ligações:** 50 ligações em simultâneo numa base. O PostgreSQL aceita 100 e o Npgsql guarda as ligações livres de cada base até 300 s, uma por teste anterior. Por isso a colecção corre sozinha, no fim (xUnit v3), e no PostgreSQL o teste chama `NpgsqlConnection.ClearAllPools()` antes das tarefas (só código de teste; o Npgsql já chega ao `Core.Tests` pelo `Testing`). No LocalDB, o `ConnectTimeout` pode esgotar-se (ADR 0027); o recurso previsto é o do `testes.md`, sem mudar o teste. O `CommandTimeout` de 30 s chega: 50 transacções curtas em fila.
- **Estratégia de execução:** confirmado no código que nem o `ContentorSqlServer`, nem o `ContentorPostgreSql`, nem o `Sgbd` da Comunidade usam `EnableRetryOnFailure`; as estratégias por omissão não repetem e aceitam `BeginTransactionAsync` do utilizador. Uma distro que a ligue tem de usar `CreateExecutionStrategy().ExecuteAsync` à volta da transacção; vai para o `criar-uma-distro.md` na fase 5.
- **Regressão e EF:** o bloqueio soma 1 à `Versao` da `Serie` também quando a seguir há recusa de data; um commit do chamador grava-a, sem efeito no histórico. Uma `Serie` seguida pelo contexto fica com a `Versao` antiga em memória; o `SaveChanges` recusa-a alterada de qualquer forma. `TransactionScope` não preenche `CurrentTransaction` e é recusado. Uma empresa com `Fuso` vazio (interpretação 4 do plano geral) dá a excepção do .NET no passo 2.
- **AOT e CLS:** `Set<T>()` com tipos concretos; sem reflexão. Se o EF anotar algum método usado com `RequiresDynamicCode`/`RequiresUnreferencedCode`, propagam-se os mesmos atributos do construtor do `SiGestaoDbContext`, nunca se suprimem.
- **Segurança:** mensagens constantes; série de outra empresa e série inexistente dão a mesma recusa, e o filtro «Empresa» impede o `UPDATE` noutra empresa (ADR 0015 e 0025).

## Etapas condicionais

- **Revisão de dados: sim.** Não toca no modelo, mas o bloqueio e a portabilidade entre os quatro motores são o centro da fase (plano geral).
- **Documentação: sim.** `convencoes.md`: numerar antes de adicionar o documento, um documento por transacção, índice único `(SerieId, Ano, Numero)` nas entidades numeradas, data a partir de `Empresa.Hoje`, transacção curta. `testes.md`: o teste de concorrência (colecção sem paralelismo, limpeza do pool no PostgreSQL, prazo). `visao-geral.md`: tirar «ainda não existe» e descrever o `Numerador`. Sem ADR novo.

## Dúvidas e interpretações desta fase

1. **Tipos de excepção.** Proposta: `InvalidOperationException` para o estado do contexto (transacção, pendentes, empresa) e `ArgumentException` com `ParamName` para a série e as datas, como a fase 2. Alternativa: tudo `InvalidOperationException`, com mensagens exactas.
2. **`DetectChanges` antes de `HasChanges`.** O `HasChanges` não detecta alterações com `AutoDetectChangesEnabled` desligado, e o `Preparar` grava-as. Proposta: chamar os dois.
3. **Limpeza do pool no PostgreSQL** (risco das ligações): usa a API do Npgsql no teste. Alternativa: só a colecção isolada, e acrescentar a limpeza se aparecer o erro 53300.
4. **Série seguida com contadores carregados.** Se o contexto seguir a `Serie`, o contador largado no passo 3 pode ficar na colecção `Contadores`. Os testes não cobrem o caso; proposta: risco aceite nesta fase, e o primeiro módulo (Fase 2) prova-o. Alternativa: um teste a mais aqui.
5. **Testes a mais.** `NumerarAsync_PrimeiroDeJaneiroEmLisboa_LancaArgumentException` e o `Modified`/`Deleted` das pendentes não estão no pedido; provam que o fuso é o da empresa activa e os três estados.

# Fase 4 da numeração — `historico-lote`

Fase 4 de `docs/planos/2026-12-03-numeracao.md`. Contrato: `docs/especificacoes/2026-11-30-numeracao-design.md` (N10; secções 6, 8, 10 e 11), ADR 0015, 0018 e 0028, e as decisões 4 e 6 do plano geral (o contador alterado pelo `SaveChanges` continua aceite; isto só trata as escritas em lote). Onde a especificação e o plano geral divergem, vale o plano geral.

## Objectivo

O `IsolamentoInterceptor` passa a recusar, antes de ir à base e com mensagem constante em português, o `ExecuteDelete` sobre `Serie` e `ContadorSerie`, qualquer `ExecuteUpdate` sobre `ContadorSerie` e, na `Serie`, qualquer `ExecuteUpdate` que não altere apenas a `Versao`. O `ExecuteUpdate` só da `Versao` da `Serie` (o bloqueio do `Numerador`) continua aceite e limitado à empresa activa.
**Fora:** o `Numerador` e os seus testes (fase 3, PR #43: `Numerador.cs` não se cria nem se toca); séries no `Demonstracao`, host e `SampleData` (fase 5); modelo EF Core e migrações. Único ficheiro de `src/` alterado: `IsolamentoInterceptor.cs`.

## Decisões

1. **Que entidade se escreve.** Pelo argumento genérico `TSource` do próprio `ExecuteDelete`/`ExecuteUpdate` (`no.Method.GetGenericArguments()[0]`), que é o tipo das linhas que o EF apaga ou actualiza. É «da numeração» se `tipo.IsAssignableFrom(typeof(Serie))` ou `tipo.IsAssignableFrom(typeof(ContadorSerie))`: apanha o tipo exacto, a navegação (`Set<Serie>().SelectMany(s => s.Contadores)` dá `TSource = ContadorSerie`) e os tipos base (`Cast<EntidadeDeEmpresa>()`, `OfType<…>`, `object`). Só `tipo == typeof(Serie)` pode seguir para o caso aceite; um tipo base é sempre recusado. Nenhum dos dois métodos tem anotação `RequiresUnreferencedCode`/`RequiresDynamicCode`: sem avisos `IL2xxx`/`IL3xxx`, sem supressões. O `ExecuteDelete` continua sem validar a fonte (o tipo basta, porque o EF só apaga entidades do tipo `TSource`); o `ExecuteUpdate` continua com o `FonteSemProjeccao`, que já recusa `Select`, `SelectMany`, `Cast` e `FromSql` na fonte.
2. **«Altera apenas a `Versao`».** Reutiliza-se a leitura dos seletores: o `SeletorTocaEmpresaId` passa a dizer também se o corpo da lambda é exactamente `parametro.Versao` (`MemberExpression` com `Member.Name == nameof(Entidade.Versao)` e `Expression == parametro`); o `TocaEmpresaId` junta os pares e exige pelo menos um; no ramo de forma desconhecida, «só `Versao`» é falso. O valor do `SetProperty` não conta (as regras de `IgnoreQueryFilters` no valor continuam a aplicar-se). `EF.Property<int>(x, "Versao")`, `Convert` ou uma cadeia mais longa não são «só `Versao`».
3. **Mensagens e ordem.** Constantes, sem dados de empresa: série, «Uma série de numeração não se altera nem se apaga; em lote só se actualiza a Versao.»; contador, «Um contador de série não se altera nem se apaga em lote.». Com tipo base de ambos, vale a da série. A verificação nova é a primeira do `QueryCompilationStarting`, antes de `AtribuiEmpresaId`, `FormaDesconhecida` e `IgnoraFiltroEmpresa`, que ficam como estão: assim, cada recusa da numeração tem sempre a sua mensagem, e o caso aceite continua a passar pelas outras três (por exemplo, `Versao` com `IgnoreQueryFilters` ou com fonte projectada continua recusado com a mensagem de hoje).
4. **Variantes.** Só assíncronas: o EF monta a mesma chamada `ExecuteDelete`/`ExecuteUpdate` para as duas, e o interceptor reconhece-a pelo nome.

## Critérios de aceitação

1. `dotnet build` passa com avisos como erros e sem supressões `IL2xxx`/`IL3xxx` novas (`git diff origin/main -- src | rg "IL[23][0-9]{3}"` sem resultados).
2. Os quatro testes de `HistoricoLoteTests` passam em todas as linhas de `Sgbds.Todos`; antes do código, compilam e falham porque a excepção não é lançada (ou a mensagem é outra).
3. `EscritasEmLoteTests` e `SeriePersistenciaTests` continuam verdes, sem alterações de asserções; se o #43 entrar na `main` antes, rebase e os testes do numerador também verdes.
4. `git diff --name-only origin/main...HEAD -- src` lista só `src/Simansoft.SiGestao.Core/Dados/IsolamentoInterceptor.cs`; nada em `Migrations/`.
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; nenhum pacote novo.

## Testes a escrever

`tests/Simansoft.SiGestao.Core.Tests/Numeracao/HistoricoLoteTests.cs`, classe `HistoricoLoteTests(ContentoresSgbd contentores)`, Theory por `Sgbds.Todos`/`Sgbds.Com(...)`. Preparação comum: `BaseTeste.CriarAsync`; em A e em B uma série `FT A` com continuação (1234, 2026-06-30), que grava um contador. «Linhas intactas»: lidas sem filtro e sem tracking, duas séries com `Codigo == "A"` e `Versao == 1`, dois contadores com `UltimoNumero == 1234` e `Versao == 1`. Cada recusa: contexto da empresa A, `Assert.ThrowsAsync<InvalidOperationException>` e `Assert.Equal(mensagem, ex.Message)`.

| Nome | Entrada → resultado |
|---|---|
| `ExecuteDelete_SerieOuContador_LancaEMantemLinhas` | enum `Apagar`: `Serie` (`Set<Serie>()`), `Contador` (`Set<ContadorSerie>()`), `ContadorPelaSerie` (`Set<Serie>().SelectMany(s => s.Contadores)`), `SerieComoBase` (`Set<Serie>().Cast<EntidadeDeEmpresa>()`), cada um com `.ExecuteDeleteAsync(ct)` → mensagem da série (1.º e 4.º) ou do contador (2.º e 3.º); linhas intactas |
| `ExecuteUpdate_Contador_LancaEMantemLinhas` | enum `ActualizarContador`: `SoVersao` (`SetProperty(c => c.Versao, c => c.Versao + 1)`), `UltimoNumero` (`UltimoNumero` 9999 e `Versao + 1`) → mensagem do contador; linhas intactas |
| `ExecuteUpdate_SerieAlemDaVersao_LancaEMantemLinhas` | enum `ActualizarSerie`: `Codigo` (`"B"`), `CodigoEVersao` (`"B"` e `Versao + 1`), `VersaoPorNome` (`EF.Property<int>(x, "Versao")`, `+ 1`), `VersaoComoBase` (`Set<Serie>().Cast<EntidadeDeEmpresa>()`, `Versao + 1`) → mensagem da série; linhas intactas |
| `ExecuteUpdate_SerieSoVersao_ActualizaSoNaEmpresaActiva` | em A, `Where(s => s.Id == deB.Id)` → 0 linhas; `Where(s => s.Id == deA.Id)` → 1 linha; lidas sem filtro: série de A com `Versao == 2`, série de B com `Versao == 1`, códigos `"A"` |

Sem tipos nem membros novos de produção. Nos testes: os três enums acima, públicos e aninhados na classe (como `SeriePersistenciaTests.Historico`). Os auxiliares `GravarSerieAsync`, `LerSeriesAsync` e `LerContadoresAsync` de `SeriePersistenciaTests` passam de `private` a `internal` e reutilizam-se. Antes de métodos de extensão sobre colecções, `new[] { ... }`, não expressão de colecção (`CS9176`). O `testador` confirma que o ficheiro compila antes de correr.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Dados/IsolamentoInterceptor.cs`: decisões 1 a 3 (uma propriedade no `Visitante` com a mensagem da recusa, o tipo nos dois `case`, «só `Versao`» no `SeletorTocaEmpresaId`, a verificação primeiro) e o `<summary>` da classe.
- `tests/Simansoft.SiGestao.Core.Tests/Numeracao/HistoricoLoteTests.cs` (novo) e `SeriePersistenciaTests.cs` (três auxiliares a `internal`).
- `docs/guias/convencoes.md` (documentador).

## Riscos

- **Regressão:** a regra nova só dispara quando `TSource` é `Serie`, `ContadorSerie` ou um tipo base deles, que o EF não consegue mapear; as escritas em lote das outras entidades não mudam, e o `EscritasEmLoteTests` prova-o. O bloqueio do numerador tem exactamente a forma aceite; se o #43 entrar antes, os seus testes provam-no também.
- **Forma da árvore do EF:** se uma versão nova mudar os setters ou o `TSource`, os testes das recusas falham; a forma desconhecida continua recusada (ADR 0015).
- **Portabilidade entre SGBD:** nada chega à base nas recusas; o caso aceite é o `UPDATE` que o filtro «Empresa» já limita. Sem SQL nem modelo novo (ADR 0028).
- **AOT:** `GetGenericArguments` e `IsAssignableFrom` sem anotações de trimming; sem reflexão sobre membros nem código gerado em tempo de execução. **Concorrência:** nenhuma; o interceptor é sem estado (um `Visitante` por query).
- **Segurança:** mensagens constantes, sem `Id` nem empresa. O valor da `Versao` não se restringe (`SetProperty(x => x.Versao, 1)` passa): a `Versao` é só token de concorrência, e o incremento é convenção do ADR 0014 que o `guardiao-dados`/`revisor-pr` verificam.

## Etapas condicionais

- **Revisão de dados: não.** O diff não toca no modelo nem em migrações.
- **Documentação: sim.** `docs/guias/convencoes.md`, junto das regras das séries e das escritas em lote: o interceptor recusa `ExecuteDelete` sobre séries e contadores e `ExecuteUpdate` sobre contadores; na série só aceita o que altere apenas a `Versao`. Nenhum ADR muda: o ADR 0018 já descreve estas regras e o ADR 0015 continua certo (o 0018 completa-o).

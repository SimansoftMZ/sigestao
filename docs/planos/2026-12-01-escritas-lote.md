# Escritas em lote e leituras entre empresas — Plano

Fase 4 de 7 do sub-projecto 1 ([índice](2026-12-01-dados-distro.md)); especificação: [plataforma](../especificacoes/2026-11-30-plataforma-design.md), secções 8, 13 e 14; ADR 0015. Branch `feat/escritas-lote`.

## Objectivo
Registar no `SiGestaoDbContext` o interceptor de queries do ADR 0015, que recusa antes de ir à base as escritas em lote que atribuam `EmpresaId` ou ignorem o filtro «Empresa», e qualquer query com tracking que ignore esse filtro. A leitura entre empresas passa a exigir `IgnoreQueryFilters(["Empresa"])` com `AsNoTracking` na própria query.

**Fora:** as regras da numeração e da auditoria no mesmo interceptor (sub-projectos 2 e 4). Até à auditoria, que só deixa o `ExecuteUpdate` da `Versao` nas entidades auditadas, incrementar a `Versao` num `ExecuteUpdate` é convenção documentada, não recusa. As escritas na `Empresa`, que não é entidade de empresa e por isso não tem filtro, são do sub-projecto 3.

## Critérios de aceitação
1. Os testes abaixo passam nos dois SGBD, localmente com Docker e no CI; os das fases 1 e 3 continuam verdes.
2. Build sem avisos nem supressões IL; `dotnet format --verify-no-changes` passa.
3. `rg -n "Expression\.(Lambda|Compile)" src` não encontra nada.

## Testes a escrever
Integração em `tests/Simansoft.SiGestao.Core.Tests/Dados/`, Theory por SGBD, com o apoio da fase 3 (1 registo em A e 2 em B). As recusas são `InvalidOperationException` com mensagem em português, e a base fica intacta.

| Ficheiro | Teste | Entrada | Resultado esperado |
|---|---|---|---|
| `EscritasEmLoteTests.cs` | `ExecuteDelete_ComEmpresaActiva_SoApagaDessaEmpresa` | contexto A; `ExecuteDeleteAsync()` sobre `RegistoTeste` | A fica com 0 registos; B com 2 |
| | `ExecuteUpdate_OutraPropriedade_SoActualizaEmpresaActiva` | contexto A; `SetProperty` de `Descricao` e de `Versao + 1` | só o registo de A muda |
| | `ExecuteUpdate_AtribuiEmpresaId_Lanca` (Theory) | contexto A; `SetProperty(r => r.EmpresaId, B)` e `SetProperty(r => EF.Property<Guid>(r, "EmpresaId"), B)` | recusa; base intacta |
| | `ExecuteUpdate_SeletorNaoReconhecido_Lanca` | contexto A; `SetProperty(r => EF.Property<string>(r, "Descricao"), "mudada")` | recusa; base intacta |
| | `ExecuteUpdate_SobreProjeccao_Lanca` | contexto A; `Select` para um tipo anónimo e para uma classe que dão outro nome ao `EmpresaId`, e `SetProperty` sobre esse nome com B | recusa; base intacta |
| | `EscritaEmLote_IgnorandoFiltroEmpresa_Lanca` (Theory) | `ExecuteDelete` e `ExecuteUpdate`, cada um com `IgnoreQueryFilters()` e com `IgnoreQueryFilters(["Empresa"])` | recusa |
| | `ExecuteUpdate_ValorComSubqueryIgnorandoFiltro_Lanca` | contexto A; `SetProperty(r => r.Descricao, r => Set<RegistoTeste>().IgnoreQueryFilters(new[] { "Empresa" }).Max(o => o.Descricao))` (dentro de uma árvore de expressão não cabe a expressão de colecção `["Empresa"]`) | recusa; base intacta |
| `LeituraEntreEmpresasTests.cs` | `Consultar_IgnorandoFiltroComAsNoTracking_LeTodasSemTracking` | contexto A; `IgnoreQueryFilters(["Empresa"]).AsNoTracking()` | 3 registos; `ChangeTracker` vazio |
| | `Consultar_IgnorandoFiltroComIdentityResolution_LeTodasSemTracking` | contexto A; `IgnoreQueryFilters(["Empresa"]).AsNoTrackingWithIdentityResolution()` | 3 registos; `ChangeTracker` vazio |
| | `Consultar_IgnorandoFiltroComTracking_Lanca` (Theory) | `IgnoreQueryFilters()` e `IgnoreQueryFilters(["Empresa"])`, sem `AsNoTracking`; `IgnoreQueryFilters(["Empresa"]).AsNoTracking().AsTracking()`; `IgnoreQueryFilters(["Empresa"]).AsTracking(QueryTrackingBehavior.TrackAll)`; e `IgnoreQueryFilters(["Empresa"])` sem operador num contexto com `ChangeTracker.QueryTrackingBehavior = NoTracking` | recusa |
| | `Consultar_AsNoTrackingSoNaSubquery_Lanca` | `IgnoreQueryFilters(["Empresa"]).Where(r => Set<Empresa>().AsNoTracking().Any(e => e.Id == r.EmpresaId))` | recusa |
| | `Consultar_AsTrackingNaSubquery_Lanca` | `IgnoreQueryFilters(["Empresa"]).AsNoTracking().Where(r => Set<Empresa>().AsTracking().Any(e => e.Id == r.EmpresaId))` | recusa |
| | `Contar_IgnorandoFiltro` (Theory: com e sem `AsNoTracking`) | contexto A; `IgnoreQueryFilters(["Empresa"])` e `CountAsync` | sem: recusa; com: 3 |
| | `Consultar_IgnorandoFiltroSoNaSubquery_Lanca` (Theory: subquery escrita no lambda; `IQueryable` guardado numa variável e usado no lambda) | `Set<Empresa>().Where(e => Set<RegistoTeste>().IgnoreQueryFilters(["Empresa"]).Any(r => r.EmpresaId == e.Id))`, com tracking | recusa |
| | `Consultar_RaizSemFiltroComTracking_Lanca` | `Set<Empresa>().IgnoreQueryFilters().SelectMany(e => Set<RegistoTeste>().Where(r => r.EmpresaId == e.Id))` | recusa |
| | `Consultar_IgnorandoOutroFiltroComTracking_DevolveSoEmpresaActiva` | contexto A; `IgnoreQueryFilters(["Outro"])` com tracking | 1 registo |

Tipos e membros novos em `Simansoft.SiGestao.Core.Dados` (pasta `Dados/`):
- `internal sealed class IsolamentoInterceptor : IQueryExpressionInterceptor`, sem estado, com uma instância estática. Em `QueryCompilationStarting` percorre a árvore com um `ExpressionVisitor` e recusa: (a) `ExecuteUpdate` com um `SetProperty` sobre `EmpresaId`; (b) `ExecuteUpdate` ou `ExecuteDelete` que ignore o filtro «Empresa»; (c) qualquer outra query que ignore o filtro «Empresa» e não seja sem tracking, seja qual for a raiz, o resultado (incluindo `Count`) ou o comportamento por omissão do contexto. Aceita-se só se o operador de tracking mais exterior da cadeia da fonte (o primeiro argumento, seguido a partir da raiz, sem entrar nos lambdas) for `AsNoTracking` ou `AsNoTrackingWithIdentityResolution` e não houver `AsTracking` em ponto nenhum da árvore, subqueries incluídas; assim a regra não depende de o EF aplicar à query toda um operador de uma subquery. Nenhum operador na cadeia, ou `AsTracking` em qualquer forma, recusa. Assim, `AsNoTracking().AsTracking()` é recusado.
- Ignorar o filtro «Empresa» é usar `IgnoreQueryFilters()` sem nomes, ou com `ModeloExtensions.FiltroEmpresa` na lista (ADR 0015).
- Na regra (a), o seletor de cada `SetProperty` só se aceita se for uma lambda cujo corpo é uma cadeia de membros sobre o parâmetro (`r => r.A` ou `r => r.A.B`) sem `EmpresaId` em nenhum elo; qualquer outro seletor, incluindo `EF.Property`, é recusado.
- Ainda na regra (a), a fonte do `ExecuteUpdate` só pode ter operadores que mantêm a entidade (`Where`, ordenação, `Skip`, `Take`, `IgnoreQueryFilters`, tracking e `TagWith`); uma projecção daria outro nome ao `EmpresaId` e é recusada como forma não reconhecida.
- Formas não reconhecidas recusam-se: um `IgnoreQueryFilters` cujos nomes não cheguem como constante de `IEnumerable<string>` conta como ignorar o filtro «Empresa»; um `ExecuteUpdate` cujos setters não tenham a forma conhecida (no EF Core 11, um array de `Tuple(seletor, valor)`) ou cujo seletor não seja reconhecido é recusado. Uma actualização do EF que mude a árvore faz falhar os testes em vez de desligar a recusa. O ramo dos nomes não constantes é só defesa e não tem teste: o EF marca esse argumento com `[NotParameterized]`, por isso os nomes chegam sempre ao interceptor como constante.
- `SiGestaoDbContext.OnConfiguring` passa a `protected sealed override` e regista a instância com `AddInterceptors`.

## Ficheiros a tocar
- `src/Simansoft.SiGestao.Core/Dados/IsolamentoInterceptor.cs` (novo); `Dados/SiGestaoDbContext.cs`: `OnConfiguring`.
- `tests/Simansoft.SiGestao.Core.Tests/Dados/`: `EscritasEmLoteTests.cs` e `LeituraEntreEmpresasTests.cs` (novos).

## Riscos
- **Regressão:** uma query que ignore o filtro com tracking passa a falhar; ainda não há nenhuma. O `OnConfiguring` selado impede que uma distro tire o interceptor; as distros configuram as opções por `AddDbContext`.
- **Versão do EF:** o interceptor depende da forma da árvore de expressão; os testes falham se deixar de ver as recusas, e reavalia-se em cada actualização do EF Core (secção 13).
- **Cache de queries:** o interceptor só corre quando a query é compilada; uma query recusada não entra na cache, e o `AsNoTracking` e os nomes ignorados fazem parte da forma que a cache distingue.
- **Desempenho:** a instância estática evita que o EF crie um fornecedor de serviços interno por contexto.
- **AOT:** o `ExpressionVisitor` só lê a árvore; não cria nem compila lambdas (secção 14: sem avisos).
- **Portabilidade:** a recusa acontece antes de ir à base, igual nos dois SGBD.
- **Concorrência e segurança:** o interceptor não tem estado; as mensagens não dizem nada de outra empresa.

## Etapas condicionais
- **Revisão de dados:** sim; altera o `SiGestaoDbContext`.
- **Documentação:** sim; `docs/guias/convencoes.md`: quem usa `ExecuteUpdate` incrementa a `Versao` no mesmo comando e nunca atribui `EmpresaId` (ADR 0014); a leitura entre empresas usa `IgnoreQueryFilters(["Empresa"])` com `AsNoTracking` na própria query, nunca `AsTracking` em subqueries; para escrever noutra empresa abre-se um âmbito novo; o `OnConfiguring` está selado, e as distros configuram as opções por `AddDbContext`; o interceptor só vê LINQ, por isso o SQL escrito à mão (`FromSql`, `SqlQuery`, `ExecuteSql`), já proibido pelo ADR 0004, também contornaria o isolamento.

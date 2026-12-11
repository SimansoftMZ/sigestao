# Fase 1 da identidade — `escrita-empresa`

Fase 1 de `docs/planos/2026-12-10-identidade.md`. Contrato: secção 5 («Escrita na `Empresa`») e I7 de `docs/especificacoes/2026-11-30-identidade-design.md`, ADR 0019 e 0015. Decisões do índice: 1 (os testes correm em todas as linhas de `Sgbds.Todos`) e 6 (as escritas em lote ficam fora: não se toca no `IsolamentoInterceptor`). Interpretação 5: uma empresa alterada sem empresa activa também é recusada.

## Objectivo

O `SaveChanges` do `SiGestaoDbContext` passa a recusar uma `Empresa` nova com empresa activa, uma alterada cujo `Id` não é o da empresa activa (ou sem empresa activa), uma alterada em propriedades além do `Nome` e do `Fuso`, e uma eliminada. Fecha a pendência do ADR 0015 no `Core`; a API usa-o nas fases 8 e 9.
**Fora:** `ExecuteUpdate` e `ExecuteDelete` sobre a `Empresa` (dúvida 6 do índice; o `ModeloTests.Ler_EmpresaQueOConstrutorRecusaria_Materializa` continua a usar um); o modelo e as migrações (não há migração); `Empresa.cs`; o `SampleData`; a concorrência de duas alterações (já coberta pelo token `Versao`, `VersaoTests`).

## Critérios de aceitação

1. `dotnet build` passa com avisos como erros e sem supressões `IL2xxx`/`IL3xxx`.
2. Os testes de `Core.Tests/Empresas/EmpresaEscritaTests.cs` passam em todas as linhas de `Sgbds.Todos`.
3. `dotnet test --no-build --coverlet` passa sem alterar nenhum teste existente (em especial `BaseTeste.CriarAsync`, `ModeloTests`, `SemearTests` e `SeriePersistenciaTests`).
4. `git diff --name-only origin/main -- src` lista só `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`.
5. `dotnet format --verify-no-changes` passa; nenhum pacote novo.

## Testes a escrever

`tests/Simansoft.SiGestao.Core.Tests/Empresas/EmpresaEscritaTests.cs`, classe `EmpresaEscritaTests(ContentoresSgbd contentores)`, todos `Theory` sobre `BaseTeste` (empresas A, «Empresa A», MZ, 400000001, Africa/Maputo, e B) e `ContextoTeste`, como o `SeriePersistenciaTests`. «Linha intacta»: lida com `bd.Abrir(null)` e `AsNoTracking`, a A tem `Nome`, `Pais`, `NumeroFiscal` e `Fuso` originais e `Versao == 1`.

| Nome | Entrada → resultado esperado |
|---|---|
| `SaveChanges_EmpresaNovaComEmpresaActiva_LancaInvalidOperationExceptionENaoGrava` | `Abrir(bd.A)`, `Add(new Empresa("Empresa C", "MZ", "400000017", "Africa/Maputo"))` → `InvalidOperationException` com a mensagem 1; continuam só duas empresas |
| `SaveChanges_EmpresaNovaSemEmpresaActiva_GravaComVersao1` | `Abrir(null)`, a mesma empresa → três empresas; a C com `Versao == 1` |
| `SaveChanges_NomeEFusoComAPropriaEmpresaActiva_GravaComVersaoSeguinte` | `Abrir(bd.A)`, A lida com tracking, `Nome = "Empresa A2"`, `Fuso = "Europe/Lisbon"` → lida: os dois novos, `Pais` e `NumeroFiscal` iguais, `Versao == 2` |
| `SaveChanges_EmpresaAlteradaSemSerAActiva_LancaInvalidOperationExceptionEMantemLinha` | `Sgbds.Com(Activa.Outra, Activa.Nenhuma)`: `Abrir(bd.B)` ou `Abrir(null)`, A lida com tracking, `Nome = "Outro nome"` → mensagem 2, igual nos dois casos; linha intacta |
| `SaveChanges_PropriedadeFixaAlterada_LancaInvalidOperationExceptionEMantemLinha` | `Sgbds.Com(Fixa.Pais, Fixa.NumeroFiscal, Fixa.UpdateDesligada)`, `Abrir(bd.A)`: A com tracking, `Nome = "Outro nome"` e `Entry(a).Property(e => e.Pais).CurrentValue = "PT"`, ou `NumeroFiscal` = `"400000017"`; ou A lida `AsNoTracking` e `contexto.Update(a)` sem mudar valores (dúvida 1) → mensagem 3; linha intacta, também o `Nome` |
| `SaveChanges_EmpresaEliminada_LancaInvalidOperationExceptionEMantemLinha` | `Abrir(bd.A)`, `Remove(a)` com A lida com tracking → mensagem 4; linha intacta |

**Mensagens** (constantes, sem nome, `Id` nem número fiscal de nenhuma empresa; o teste compara o texto exacto): 1. «Uma empresa nova grava-se sem empresa activa.» 2. «Uma empresa só se altera com ela própria activa.» 3. «De uma empresa só se alteram o nome e o fuso.» 4. «Uma empresa não se apaga.»

**Membros novos:** nenhum público. Nos testes, `public enum Activa { Outra, Nenhuma }`, `public enum Fixa { Pais, NumeroFiscal, UpdateDesligada }` e um auxiliar privado que lê a `Empresa` por `Id` sem tracking.

## Alteração mínima ao `Preparar`

No ciclo que já existe, junto das recusas da `Serie` e do `ContadorSerie` (padrão `entrada is { Entity: ..., State: ... }`, `InvalidOperationException`), e antes da `Versao`, para `entrada.Entity is Empresa empresa`, por esta ordem:
- `Added` com `EmpresaActualId` não nulo → mensagem 1;
- `Deleted` → mensagem 4;
- `Modified` com `EmpresaActualId != empresa.Id` (nulo incluído) → mensagem 2;
- `Modified` com alguma `entrada.Properties` em `IsModified` cujo `Metadata.Name` não seja `Nome`, `Fuso` ou `Versao` → mensagem 3. A `Versao` fica de fora porque o próprio `Preparar` a reescreve com `OriginalValue + 1`.

Pode ser um método privado `ValidarEscritaEmpresa(EntityEntry, Empresa)`, como o `ValidarEmpresa`. A `Versao` da empresa alterada já sobe pelo ramo `Modified` que existe; não muda.

**Conferido no código:** `Empresa : Entidade` (não `EntidadeDeEmpresa`), por isso entra no ciclo de `Entries<Entidade>()` e não no `ValidarEmpresa`; `Nome` e `Fuso` têm setter público com validação, `Pais` e `NumeroFiscal` `private set` (só por `Entry(...).Property(...)`); `Versao` é `[ConcurrencyCheck]`. Gravam `Empresa` hoje só empresas novas e sempre com contexto sem empresa activa: `BaseTeste.CriarAsync` e `ModeloTests.SaveChanges_PaisENumeroFiscalRepetidos_*` (`Abrir(null)`), o `Semeador` (raiz com `new EmpresaActual()`) e os cenários do `SemearTests`, que passam pelo `Semeador`. Nenhum código altera ou apaga uma `Empresa` pelo `SaveChanges`; o `Numerador` lê-a `AsNoTracking`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`: as quatro recusas no `Preparar`; o `<summary>` da classe passa a citar as regras de escrita na `Empresa`.
- `tests/Simansoft.SiGestao.Core.Tests/Empresas/EmpresaEscritaTests.cs` (novo, testador).
- `docs/guias/convencoes.md` (documentador; ver etapas).

## Riscos

- **Regressão:** só se for gravada uma empresa nova com empresa activa ou alterada/eliminada pelo contexto; conferido acima que não há. Uma distro que hoje altere `Pais` ou apague uma empresa passa a receber excepção: é o objectivo.
- **`Update` de uma empresa desligada** marca todas as propriedades como alteradas e é recusado, mesmo sem mudar valores (dúvida 1). A fase 9 tem de ler com tracking e atribuir `Nome` e `Fuso`.
- **Portabilidade entre SGBD:** nada vai à base antes da recusa; sem SQL, sem modelo novo. **AOT:** sem reflexão; nomes por `nameof`. **Concorrência:** inalterada (token `Versao`).
- **Segurança:** mensagens constantes, sem dados de outra empresa; a mensagem 2 é igual com outra empresa activa ou sem nenhuma. As escritas em lote continuam a passar ao lado (dúvida 6 do índice), por convenção verificada pelo `guardiao-dados` e pelo `revisor-pr`.

## Etapas condicionais

- **Revisão de dados: sim.** O diff toca no `SiGestaoDbContext` (`SaveChanges`), sem mudar o modelo nem migrações.
- **Documentação: sim.** `docs/guias/convencoes.md`, secção «Modelo de dados», junto da regra das séries: as quatro regras de escrita na `Empresa`, a alteração com tracking (não `Update` de uma desligada) e que `ExecuteUpdate`/`ExecuteDelete` sobre a `Empresa` não se usam até à Auditoria. Sem ADR novo: o ADR 0019 já decide a regra.
- **`CHANGELOG.md`: não.** Nenhum membro público muda de assinatura; a regra nova fica no guia (dúvida 2).

## Dúvidas, decididas

O responsável aprovou o plano com as duas recomendações em 2026-12-10.

1. **Alteração detectada por `IsModified` ou por valores diferentes.** Comparando valores, o `Update` de uma empresa desligada passaria quando não muda nada; mas passaria também uma desligada forjada com outro `Pais`, porque o EF toma os valores actuais como originais. **Recomendação:** `IsModified`, que recusa todo o `Update` de uma desligada; o teste `Fixa.UpdateDesligada` fixa-o.
2. **`CHANGELOG.md`.** O `SaveChanges` passa a lançar onde antes gravava, sem mudar assinaturas, e ainda não há versão publicada. **Recomendação:** sem entrada; o `CHANGELOG.md` regista quebras da API pública, e a regra fica em `convencoes.md`.

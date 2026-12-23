# Fase 3 da Auditoria — `auditoria-lote`

Fase 3 do [índice](2026-12-22-auditoria.md); regra A8 da [especificação](../especificacoes/2026-12-01-auditoria-design.md), com os ADR 0015, 0018, 0024 e 0025. Branch `feat/auditoria-lote`.

## Objectivo

Numa entidade auditada, o `IsolamentoInterceptor` só aceita o `ExecuteUpdate` que atribui apenas a `Versao`; recusa, antes de ir à base, qualquer outro `ExecuteUpdate` e qualquer `ExecuteDelete`. As entidades com `ForaDaAuditoria` seguem só os ADR 0015 e 0018. **Fora:** conferir que o valor é `Versao + 1` (dúvida 13 do índice), SQL escrito à mão, autor e IP (fase 4) e eventos (fase 5). Sem migração.

## Critérios de aceitação

1. `dotnet build` sem avisos nem supressões `IL`; `dotnet format --verify-no-changes` passa; `git diff origin/main -- Directory.Packages.props '*Migrations*'` sai vazio.
2. Os testes novos passam nos dois SGBD. O `HistoricoLoteTests` e o `RegistoAuditoriaPersistenciaTests` passam sem alterações: nenhuma mensagem actual muda.
3. Os quatro bloqueios de produção (`GestorAcessos`, duas vezes, `GestorFormasEntrada` e `Numerador`) ficam como estão, com os testes verdes.
4. Os testes reescritos passam **antes** da alteração do interceptor e continuam a passar depois. Só mudam a forma de preparar os dados e as asserções aqui indicadas.

## Desenho

- **Ordem das recusas:** série, contador, registo de auditoria, `EmpresaId`, forma desconhecida, filtro ignorado e, no fim, a A8. A regra da `Serie` não é absorvida, porque os testes verificam a sua mensagem.
- **Mensagem (proposta 1):** «Numa entidade auditada, em lote só se actualiza a Versao; leia as linhas e grave pelo SaveChanges.»
- **Quem é auditado:** no `eventData.Context.Model`, os tipos cujo `ClrType` se pode atribuir ao `TSource`. Recusa se algum não tiver a marca, em si ou num tipo base, e também se não houver nenhum tipo ou contexto. Cobre interfaces, bases abstractas, derivados, tipos partilhados e projecções.
- **Membro novo:** `internal static bool EstaForaDaAuditoria(this IReadOnlyEntityType)` em `ModeloExtensions`, com a condição que hoje está na `CapturaAuditoria`. Sem API pública nova.
- **Navegação no seletor (proposta 2):** `f => f.Registo.Descricao`, numa entidade fora, pode escrever na tabela de uma auditada. Um seletor que passe por um tipo de entidade do modelo é «forma não reconhecida».

## Testes a escrever

**Ordem para o testador:** (1) entidades de prova e testes reescritos, verdes com o código actual; (2) testes novos, que falham por não haver recusa ou por ela ter outra mensagem; (3) codificador; (4) suites.

- **Apoio.** `ContextoTeste` ganha `RegistoFora : EntidadeDeEmpresa`, `ForaDaAuditoria`, com `Descricao` (100) e `RegistoId` opcional por `ReferenciaDeEmpresa` para `RegistoTeste`, `ClientSetNull` (proposta 3). `ContextoProva.Criar` aceita um interceptor de ligação que lança uma excepção própria ao abrir: prova, sem SGBD, se a escrita chegou ou não à base. Entram nele uma entidade fora com navegação para `EntidadeSimples`, uma base marcada com um derivado, uma interface comum a uma auditada e a uma fora, outra só de fora, e um tipo partilhado.
- **`Core.Tests/Auditoria/EscritaLoteAuditoriaTests.cs`** (novo, sem SGBD, `Theory` pelos dois provedores; mensagem exacta):
  - `EscritaEmLote_EntidadeAuditada_RecusaAntesDaBase`: outro campo, `Versao` com outro campo, `ExecuteDelete`;
  - `EscritaEmLote_TipoComAlgumaAuditada_Recusa`: interface mista, tipo partilhado, projecção em `ExecuteDelete`;
  - `EscritaEmLote_ForaDaAuditoria_ChegaABase`: directa, derivado de base marcada, interface só de fora; e a auditada só com a `Versao`;
  - `EscritaEmLote_AuditadaComOutraViolacao_MantemMensagem`: `EmpresaId`, `EF.Property`, filtro ignorado;
  - `ExecuteUpdate_SeletorPorNavegacao_Recusa`. O testador regista o que o código actual faz: se o EF já recusar, a proposta 2 cai.
- **`Core.Tests/Dados/EscritasEmLoteTests.cs`** (`Sgbds`): os actuais passam para `RegistoFora`, com preparação e leitura próprias; senão as recusas ficavam verdes pela A8, porque só conferem o tipo da excepção. Novos, com `RegistoTeste`: `EscritaEmLote_Auditada_LinhasIntactas` e `ExecuteUpdate_SoVersaoAuditada_SoActualizaEmpresaActiva`.

## Ficheiros a tocar

**Codificador:** `Core/Dados/IsolamentoInterceptor.cs` (A8, navegação, resumo XML); `Core/Dados/ModeloExtensions.cs` (membro novo); `Core/Auditoria/CapturaAuditoria.cs` (usa-o). O cancelamento dos convites pendentes já usa o `SaveChanges` no `GestorAcessos` e no `GestorConvites`: nada a mudar.

**Testador, testes que violam a A8.** `Property(…).CurrentValue` escreve no campo de apoio, sem validar nem renovar o carimbo, como o `ExecuteUpdate` fazia.

| Ficheiro | Passa a |
|---|---|
| `Api.Tests/HostApi.cs` (5) e `AcessosTests` (`RenomearAsync`) | Um só auxiliar: âmbito novo, lê com `AsTracking`, altera por `CurrentValue`, `SaveChanges`. A `Versao` do utilizador passa a subir |
| `PedidoTests` (2), `RenovarTests` | `Activo` por `CurrentValue`, com o mesmo auxiliar; `Remove` do utilizador |
| `ConvitesAceitarExternoTests`, `LoginsExternosTests` (reactivação rival), `EntradaExternaTests` | `Reactivar` ou `Remover` do `LoginExterno` e `SaveChanges`, na mesma acção do interceptor de teste |
| `EmpresaActualTests` (rival) | `Nome` e `SaveChanges`, com a empresa activa no âmbito rival |
| `ConvitesAceitarTests` (`ApagarPerfilNaBaseAsync`, 2) | Convite e perfil (com permissões) seguidos; `Remove(perfil)` põe o `PerfilId` a nulo |
| `Core.Tests`: `GestorConvitesTests` | O mesmo; a `Versao` do convite fica 2, e `AceitarAsync` recebe-a nesse caso (com 1 daria conflito em vez de «perfil apagado») |
| `Core.Tests`: `ModeloTests` (`Nome` vazio), `ReferenciaTests` (referência de outra empresa) | `CurrentValue` com a própria empresa activa; `RegistoFora.RegistoId` em lote, que continua a chegar à base |

Ficam iguais, por só atribuírem a `Versao`: `CorridasTests`, `PerfisTests` (2), `AcessosTests` (conflito) e `LoginsExternosTests` (conflito).

## Riscos

- **Regressão:** uma distro que altere ou apague em lote entidades auditadas passa a receber `InvalidOperationException`; tem de gravar pelo `SaveChanges` ou marcar a entidade. Nos testes, um auxiliar do `HostApi` chamado depois de armar `AntesDeGravar` para o `Utilizador` dispararia cedo; não encontrei nenhum caso, as suites confirmam.
- **Portabilidade:** nenhuma; decide-se pela árvore da query e pelo modelo. **AOT:** só metadados do EF e `Type.IsAssignableFrom`, já usados.
- **Concorrência:** os bloqueios pela `Versao` não mudam. A verificação corre na compilação da query, como as actuais; a marca faz parte do modelo, por isso a cache não a contorna.
- **Segurança e limites:** SQL à mão continua a escapar. Um `ExecuteDelete` numa entidade fora, com cascata da base para dependentes auditados, apaga-os sem registo (proposta 4).

## Etapas condicionais

- **Revisão de dados: sim**, sem migração: muda o que se pode escrever em entidades auditadas.
- **Documentação: sim:** `convencoes.md` (A8 no lugar dos dois «até à Auditoria»), `testes.md` (auxiliares «por `ExecuteUpdate`»), `criar-uma-distro.md` («Auditoria»: escritas em lote), `.claude/agents/guardiao-dados.md` (a recusa já não é só para séries, contadores e registos; cascatas da proposta 4) e `CHANGELOG.md`.

## Propostas a decidir

1. **Texto da mensagem.** **Recomendação:** o do desenho, no estilo da mensagem da `Serie`.
2. **Navegação no seletor.** **Recomendação:** recusar no interceptor. Fecha a mesma porta para o `EmpresaId` e para as séries, e nenhum código a usa. O teste dirá se o EF já a recusa.
3. **Uma entidade de prova fora da auditoria, em vez das duas variantes do índice.** **Recomendação:** uma; serve os testes do ADR 0015 e do 0025 com menos uma tabela.
4. **Cascata da base a partir de uma entidade fora.** **Recomendação:** documentar e deixar ao `guardiao-dados`, como as outras cascatas da base (ADR 0024). Recusar pelo modelo fica para quando um módulo o precisar.

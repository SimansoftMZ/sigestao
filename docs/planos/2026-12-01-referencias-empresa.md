# Referências entre entidades de empresa — Plano

Fase 7 de 7 do sub-projecto 1 ([índice](2026-12-01-dados-distro.md)); especificação: [plataforma](../especificacoes/2026-11-30-plataforma-design.md), D17 e secções 7 a 10, 12 e 14; ADR 0025, com 0003, 0004, 0014 e 0015. Branch `feat/referencias-empresa`, a partir da `main` depois de integrado o PR #25 (fase 3), cujo código esta fase altera.

## Objectivo
Pôr em todas as entidades de empresa a chave alternativa `(EmpresaId, Id)`, no lugar do índice em `EmpresaId`, e criar o `ReferenciaDeEmpresa`, que liga duas entidades de empresa por uma chave estrangeira composta que a base recusa entre empresas. Acrescentar ao `VerificadorModelo` as duas regras do ADR 0025 e prová-lo com testes nos dois SGBD.

**Fora:** tradução do erro da base, que o `Core` não faz (ADR 0025); navegação inversa (`WithMany(x => x.Linhas)`), que entra como parâmetro opcional quando um módulo a pedir; entidade sem empresa que refira uma de empresa (ADR 0025). A migração `Inicial` da Comunidade não muda, porque a Comunidade não tem entidades de empresa. No `PerfilPermissao`, um índice único `(EmpresaId, PerfilId, Permissao)` dispensaria o índice da referência (ver `ReferenciaDeEmpresa`, abaixo); decide-se no sub-projecto 3.

## Critérios de aceitação
1. Os testes abaixo passam: os de integração nos dois SGBD, localmente com Docker e no CI; os unitários sem Docker. Os da fase 3 continuam verdes, incluindo `Verificar_ModeloDoContextoTeste_SemViolacoes`, agora com a `LinhaTeste` (critérios 3, 5 e 9 da secção 12).
2. Build sem avisos nem supressões IL; `dotnet format --verify-no-changes` passa.
3. `rg -n "Expression\.Lambda|\.Compile\(" src` não encontra nada.
4. Se a fase 5 já estiver na `main`, o `Comunidade.Tests` passa sem migração nova (`HasPendingModelChanges()` falso).

## Testes a escrever
Integração em `tests/Simansoft.SiGestao.Core.Tests/Dados/`, Theory por SGBD, com a `BaseTeste` da fase 3; unitários sem base em `ModeloExtensionsTests.cs` e no `Testing.Tests`. Apoio novo: `LinhaTeste : EntidadeDeEmpresa`, com `Guid RegistoId`, `RegistoTeste? Registo` e `Guid? RegistoOpcionalId`. O `ContextoTeste` regista-a antes da `RegistoTeste`, para provar que a ordem dos módulos não muda os nomes, com `.ReferenciaDeEmpresa(l => l.RegistoId, DeleteBehavior.Cascade, l => l.Registo)`, `.ReferenciaDeEmpresa<LinhaTeste, RegistoTeste>(l => l.RegistoOpcionalId, DeleteBehavior.ClientSetNull)` e, depois delas, o índice `(EmpresaId, RegistoOpcionalId, RegistoId)` com o nome `IX_LinhaTeste_Cobertura`, que cobre a segunda referência. Os valores de outra empresa forjam-se como na fase 3. A recusa da base é `DbUpdateException` no `SaveChanges` e `DbException` (base das excepções dos dois provedores) no `ExecuteUpdate`.

| Ficheiro | Teste | Entrada | Resultado esperado |
|---|---|---|---|
| `ReferenciaTests.cs` | `SaveChanges_ReferenciaDeOutraEmpresa_LancaDbUpdateException` | contexto A; linha nova com o `RegistoId` de um registo de B | `DbUpdateException`; nenhuma linha gravada |
| | `ExecuteUpdate_ReferenciaDeOutraEmpresa_LancaDbException` | linha de A gravada; `ExecuteUpdate` no contexto A põe-lhe o `RegistoId` de um registo de B | `DbException`; a linha mantém o `RegistoId` |
| | `SaveChanges_MesmaEmpresaEOpcionalNula_Grava` | contexto A; linha nova com o `RegistoId` de um registo de A e `RegistoOpcionalId` nulo | lida noutro contexto, com os mesmos valores |
| | `SaveChanges_NavegacaoParaOutraEmpresa_LancaInvalidOperationException` | registo de B lido noutro contexto e anexado (`Attach`) ao de A; linha nova com `Registo` igual a ele | recusa antes de ir à base (o EF copia o `EmpresaId` de B), sem o `Id` de B na mensagem; nenhuma linha gravada |
| | `SaveChanges_NovasLigadasPelaNavegacao_GravamNaEmpresaActiva` | contexto A; registo novo e linha nova com `Registo` igual a ele, os dois sem `EmpresaId` | gravados, os dois com `EmpresaId == A` |
| | `SaveChanges_ReferidaApagadaComDependentesCarregados_PoeReferenciaANulo` | registos R1 e R2 de A; linha com `RegistoId = R1` e `RegistoOpcionalId = R2`; R2 e a linha lidos no mesmo contexto; `Remove(R2)` | R2 apagado; a linha fica com `RegistoOpcionalId` nulo, `EmpresaId == A` e `RegistoId == R1` |
| | `SaveChanges_ReferidaApagadaSemDependentesCarregados_ApagaEmCascata` | registo R de A com uma linha (`RegistoId = R`); só R lido; `Remove(R)` | R e a linha apagados |
| `ModeloTests.cs` | `Model_EntidadeDeEmpresa_RegistaFiltroChavesETokens` (era `…ChaveIndiceETokens`) | modelo do `ContextoTeste` | o mesmo da fase 3, mas com a chave alternativa `AK_RegistoTeste_Empresa` em `(EmpresaId, Id)` e sem índice só em `EmpresaId` |
| | `Model_ReferenciaDeEmpresa_ConfiguraChavesCompostas` | modelo do `ContextoTeste` | `FK_LinhaTeste_Registo` em `(EmpresaId, RegistoId)` para `AK_RegistoTeste_Empresa`, obrigatória, `Cascade`, com o índice `IX_LinhaTeste_Registo`; `FK_LinhaTeste_RegistoOpcional` em `(EmpresaId, RegistoOpcionalId)`, opcional, `ClientSetNull`, sem índice próprio (cobre-a o `IX_LinhaTeste_Cobertura`) |
| `EscritaTests.cs` | `SaveChanges_EmpresaIdMudado_Lanca` e `SaveChanges_EmpresaIdOriginalDeOutraEmpresa_Lanca` (alterados) | os mesmos, com a mudança do `EmpresaId` da entidade seguida dentro do `Assert`: com a chave alternativa, o EF pode recusá-la logo na atribuição | `InvalidOperationException` e linha intacta, como antes |
| `ModeloExtensionsTests.cs` (unitário) | `ReferenciaDeEmpresa_EliminacaoNaoPermitida_LancaArgumentException` (Theory: `SetNull`, `ClientCascade`, `NoAction`, `ClientNoAction`) | `new ModelBuilder()`; entidades de empresa privadas `Pai` e `Filho` (`PaiId`, `Pai?`) | `ArgumentException` |
| | `ReferenciaDeEmpresa_ExpressaoQueNaoEPropriedadeDaEntidade_LancaArgumentException` | `f => f.Pai!.Id` | `ArgumentException` |
| `VerificadorModeloTests.cs` (unitário) | `Verificar_ModeloConforme_ListaVazia` (alterado) | o modelo actual mais `Linha : EntidadeDeEmpresa`, com filtro e `ReferenciaDeEmpresa` para a `Factura` | lista vazia |
| | `Verificar_ChaveEstrangeiraEntreEmpresasSemEmpresaId_UmaViolacao` (Theory: simples, posição trocada) | `Linha` e `Factura` com filtro; `FacturaId` → `Id`, ou `(FacturaId, EmpresaId)` → `(EmpresaId, Id)`; nomes dados à mão, para não haver outra violação | 1 violação, que cita a chave estrangeira |
| | `Verificar_SetNullComEmpresaId_UmaViolacao` | `(EmpresaId, FacturaOrigemId)` → `(EmpresaId, Id)` com `SetNull` | 1 violação, que cita a chave estrangeira |

Tipos e membros novos ou alterados:
- `Core.Dados.ModeloExtensions.ReferenciaDeEmpresa<[DynamicallyAccessedMembers(…)] T, [DynamicallyAccessedMembers(…)] TReferida>(this EntityTypeBuilder<T> entidade, Expression<Func<T, Guid?>> referencia, DeleteBehavior eliminacao, Expression<Func<T, TReferida?>>? navegacao = null) where T : EntidadeDeEmpresa where TReferida : EntidadeDeEmpresa`, com `[CLSCompliant(false)]`; devolve o `EntityTypeBuilder<T>`, para encadear sem expor o `OnDelete`. Sem navegação indicam-se os dois tipos; com ela, inferem-se. Antes de configurar, recusa com `ArgumentException` uma `eliminacao` fora de `Restrict`, `Cascade` e `ClientSetNull`, e uma expressão que não seja uma propriedade directa de `T` (tirado o `Convert` de `Guid` para `Guid?`); o nome lê-se do `MemberExpression`, sem compilar nem montar expressões. Depois: `HasOne(navegacao).WithMany().HasForeignKey(EmpresaId, nome).HasPrincipalKey(EmpresaId, Id).OnDelete(eliminacao).HasConstraintName("FK_{Tabela}_{Referencia}")`, e dá o nome `IX_{Tabela}_{Referencia}` ao índice que a convenção do EF cria para a chave, se existir, pela metadata (`IMutableIndex.SetDatabaseName`) e não com `HasIndex`. Assim, um índice do módulo que comece por `(EmpresaId, XId)`, declarado antes ou depois, cobre a chave e o EF não cria, ou retira, o da convenção; a referência tem sempre um índice que começa por `(EmpresaId, XId)`, como o ADR 0025 pede. `{Referencia}` é o nome da propriedade sem o sufixo `Id`.
- `EntidadeDeEmpresa<T>()`: `HasAlternateKey(nameof(EmpresaId), nameof(Id)).HasName("AK_{Tabela}_Empresa")` no lugar do `HasIndex`; as flags do `[DynamicallyAccessedMembers]` passam a uma constante privada, partilhada pelos dois métodos.
- `Testing.Dados.VerificadorModelo`: em cada chave estrangeira declarada, também com tabela longa, (1) se a entidade e a referida são `EntidadeDeEmpresa`, o `EmpresaId` tem de estar na chave estrangeira e na chave referida, na mesma posição; (2) o `SetNull` é violação se a chave estrangeira tiver o `EmpresaId`. Mensagens em português, com a entidade e o nome da chave.

## Ficheiros a tocar
- `src/Simansoft.SiGestao.Core/Dados/ModeloExtensions.cs`: chave alternativa no `EntidadeDeEmpresa<T>()`, `ReferenciaDeEmpresa` e a constante das flags.
- `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`: só se `SaveChanges_NovasLigadasPelaNavegacao_GravamNaEmpresaActiva` não passar sem alteração; a correcção fica no `Preparar`.
- `src/Simansoft.SiGestao.Testing/Dados/VerificadorModelo.cs`: as duas regras.
- `tests/Simansoft.SiGestao.Core.Tests/Dados/`: `LinhaTeste.cs` e `ReferenciaTests.cs` (novos); `ContextoTeste.cs`, `ModeloTests.cs`, `EscritaTests.cs` e `ModeloExtensionsTests.cs`.
- `tests/Simansoft.SiGestao.Testing.Tests/Dados/VerificadorModeloTests.cs`: os três testes da tabela.

## Riscos
- **Regressão:** a chave alternativa substitui o índice em todas as entidades de empresa; hoje só o `ContextoTeste` as tem. O EF passa a recusar a mudança do `EmpresaId` de uma entidade seguida, que o ADR 0015 já proibia (daí os dois testes alterados). A atribuição da empresa activa a entidades novas ligadas por navegação pode desligar a navegação ou desalinhar a chave composta; o teste das novas ligadas apanha-o.
- **AOT:** `T` e `TReferida` com o `[DynamicallyAccessedMembers]` que o `EntityTypeBuilder<T>` e o `HasOne<TRelated>` exigem; o nome lê-se da expressão, sem a compilar nem montar; as chaves configuram-se por nome (`nameof`), sem tipos anónimos em expressões. Sem supressões.
- **Portabilidade:** DDL igual nos dois SGBD (secção 14). `FK_` e `IX_{Tabela}_{Referencia}` cabem nos 30 caracteres se a tabela e a referência somarem até 26; o verificador apanha os maiores. O `SetNull` composto falha nos dois SGBD: recusam-no o método e o verificador (este para as chaves configuradas à mão).
- **Concorrência:** sem mudança; o `UPDATE` do `ClientSetNull` leva a `Versao` e o `EmpresaId` do dependente lido.
- **Segurança:** o erro da base é igual para um `Id` que não existe e para um de outra empresa, e o Npgsql omite por omissão os valores da chave; não se activa o detalhe dos erros. A recusa vale também para escritas feitas fora da aplicação.
- **CLS:** `ReferenciaDeEmpresa` leva `[CLSCompliant(false)]`, como o `EntidadeDeEmpresa<T>`.

## Etapas condicionais
- **Revisão de dados:** sim; muda a chave de todas as entidades de empresa, cria chaves estrangeiras compostas e o verificador ganha regras.
- **Documentação:** sim; `docs/guias/convencoes.md` (no `ToTable`, os nomes `AK_{Tabela}_Empresa`, `FK_` e `IX_{Tabela}_{Referencia}`, com tabela e referência até 26 caracteres; `ReferenciaDeEmpresa` com `Restrict`, `Cascade` ou `ClientSetNull`, nunca `SetNull`; carregar os dependentes antes de apagar com `ClientSetNull`; ler a referida com o filtro antes de gravar um `Id` vindo de fora), `docs/guias/testes.md` (as duas regras do verificador) e `docs/arquitectura/visao-geral.md` (o `EntidadeDeEmpresa<T>` cria a chave alternativa, não o índice; as referências). O glossário já tem o termo e o ADR 0025 já decide, por isso não há ADR novo.

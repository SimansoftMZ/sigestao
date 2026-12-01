# Isolamento entre empresas no SiGestaoDbContext — Plano

Fase 3 de 6 do sub-projecto 1 ([índice](2026-12-01-dados-distro.md)); especificação: [plataforma](../especificacoes/2026-11-30-plataforma-design.md), secções 6 a 8 e 10; ADR 0014, 0015 e 0018 (nome da chave estrangeira). Branch `feat/isolamento-empresa`.

## Objectivo
Criar o `SiGestaoDbContext` abstracto, com a `Empresa`, as convenções (UTC, tabelas sem `DbSet`), a `Versao` e o isolamento entre empresas na leitura (filtro «Empresa») e no `SaveChanges`, e o `EntidadeDeEmpresa<T>()` para os módulos. Prová-lo com testes de integração no PostgreSQL 19 e no SQL Server 2025.

**Fora:** interceptor de escritas em lote e de leituras com tracking (fase 4); distro (fase 5); regras de escrita na `Empresa` (sub-projecto 3); auditoria (sub-projecto 4). O `Id` nasce com o objecto (fase 1) e o `SaveChanges` não lhe mexe.

## Critérios de aceitação
1. Os testes abaixo passam nos dois SGBD, localmente com Docker e no CI; os da fase 1 continuam a correr sem Docker.
2. Build sem avisos nem supressões IL; `dotnet format --verify-no-changes` passa.
3. `rg -n "DbSet<|ApplyConfigurationsFromAssembly|Expression\.Lambda|AddDbContextPool" src` não encontra nada.

## Testes a escrever
Integração em `tests/Simansoft.SiGestao.Core.Tests/Dados/`, Theory por SGBD, com `Sgbds.cs` na raiz e a fixture de assembly `ContentoresSgbd` como na fase 2 (referência nova ao `Testing`). Apoio: `RegistoTeste : EntidadeDeEmpresa` (`Descricao` `string(100)`, `Momento` `DateTime`, `MomentoOpcional` `DateTime?`) e `ContextoTeste : SiGestaoDbContext`, com `modelBuilder.EntidadeDeEmpresa<RegistoTeste>(this)`. Cada classe cria a sua base com `EnsureCreatedAsync` e grava as empresas A e B num contexto sem empresa activa. Os valores forjados (`EmpresaId` de outra empresa, `Id` de outra linha) põem-se com `Entry(...).Property(...).CurrentValue`, porque os setters são privados. As recusas de isolamento são `InvalidOperationException`, com mensagem em português sem o `Id` de outra empresa.

| Ficheiro | Teste | Entrada | Resultado esperado |
|---|---|---|---|
| `LeituraTests.cs` | `Consultar_SemEmpresaActiva_NaoDevolveNada` | 1 registo em A e 2 em B; contexto sem empresa | 0 registos |
| | `Consultar_ComEmpresaActiva_SoDevolveDessaEmpresa` | os mesmos; um contexto de A e outro de B | 1 e 2 |
| `EscritaTests.cs` | `SaveChanges_NovoSemEmpresaId_RecebeEmpresaActiva` | contexto A; registo novo | `EmpresaId == A` |
| | `SaveChanges_SemEmpresaActiva_Lanca` | registo novo; contexto sem empresa | recusa; nada gravado |
| | `SaveChanges_EmpresaIdDeOutraEmpresa_Lanca` (Theory: novo, alterado, eliminado) | contexto A; registo com `EmpresaId == B`, adicionado, ou anexado e alterado ou removido | recusa sem o `Id` de B; nada gravado |
| | `SaveChanges_EmpresaIdMudado_Lanca` | registo de A lido; `EmpresaId` mudado para B | recusa |
| | `SaveChanges_AnexadoComIdDeOutraEmpresa_LancaConcorrenciaELinhaIntacta` (Theory: alterar, eliminar) | contexto A; registo com o `Id` e a `Versao` original de uma linha de B e `EmpresaId == A` (só o `EmpresaId` difere); `Update` ou `Remove` e gravação | `DbUpdateConcurrencyException`; linha de B igual |
| | `SaveChanges_EmpresaIdOriginalDeOutraEmpresa_Lanca` (Theory: alterar, eliminar) | contexto A; registo anexado com `EmpresaId` original B e actual A, alterado ou removido | recusa; linha de B intacta |
| | `SaveChangesSincrono_EmpresaIdDeOutraEmpresa_Lanca` | o caso «novo» com `SaveChanges()` | recusa |
| | `SaveChangesAsync_Recusa_DevolveTarefaComFalha` | chamada sem `await` num caso recusado | a chamada não lança; o `await` lança a recusa |
| `VersaoTests.cs` | `SaveChanges_Insercao_VersaoUm` | registo novo gravado | `Versao == 1` |
| | `SaveChanges_DuasAlteracoes_VersaoTres` (Theory: síncrono, assíncrono) | duas alterações gravadas | `Versao == 3` |
| | `SaveChanges_AlteracaoEmSimultaneo_LancaDbUpdateConcurrencyException` | dois contextos de A alteram o mesmo registo | o segundo lança |
| `ModeloTests.cs` | `Ler_DateTimeEmUtc_DevolveKindUtc` | `Momento` e `MomentoOpcional` em UTC; leitura noutro contexto | `Kind == Utc` nos dois |
| | `Ler_DateTimeComTicks_DevolveValorAoMicrossegundo` | `Momento` com 9 ticks abaixo do microssegundo (mais de meio); leitura noutro contexto | igual ao valor truncado ao microssegundo, nos dois SGBD (o SQL Server arredondaria e o PostgreSQL truncaria; o `UtcConverter` trunca antes) |
| | `Ler_EmpresaQueOConstrutorRecusaria_Materializa` | `Empresa` gravada e `Nome` posto a `""` com `ExecuteUpdate`; leitura noutro contexto | lê-se sem excepção (o EF usa o construtor privado) |
| | `SaveChanges_PaisENumeroFiscalRepetidos_LancaDbUpdateException` | duas empresas `("MZ", "400000009")` | `DbUpdateException` |
| | `Verificar_ModeloDoContextoTeste_SemViolacoes` | modelo de desenho do `ContextoTeste` com o `VerificadorModelo` do kit | lista vazia |
| | `Model_EntidadeDeEmpresa_RegistaFiltroChaveIndiceETokens` | modelo do `ContextoTeste` | filtro «Empresa»; FK `FK_RegistoTeste_Empresa` sem cascata; índice `IX_RegistoTeste_Empresa` em `EmpresaId`; `EmpresaId` e `Versao` tokens de concorrência |

Tipos e membros novos em `Simansoft.SiGestao.Core.Dados` (pasta `Dados/`):
- `abstract class SiGestaoDbContext : DbContext`: construtor `protected (DbContextOptions opcoes, EmpresaActual empresaActual)` com `[RequiresUnreferencedCode]` e `[RequiresDynamicCode]`; `Guid? EmpresaActualId`; `OnModelCreating` configura a `Empresa` (`Nome` 200, `Pais` 2, `NumeroFiscal` 20, índice único `(Pais, NumeroFiscal)`); `ConfigureConventions` aplica o `UtcConverter` e a precisão 6 (microssegundos, o máximo do PostgreSQL) a `DateTime` e `DateTime?`, para o mesmo valor se ler igual nos dois SGBD; o `UtcConverter` passa a truncar ao microssegundo na escrita, porque com mais casas o SQL Server arredonda e o PostgreSQL trunca; `SaveChanges(bool)` e `SaveChangesAsync(bool, CancellationToken)` chamam `DetectChanges`, põem a `Versao` (1 na inserção, mais 1 em cada alteração) e aplicam as regras de escrita da secção 8; numa entidade alterada ou eliminada, o `EmpresaId` original (o que vai no predicado) tem de ser a empresa activa e igual ao actual; o `SaveChangesAsync` devolve as recusas na `Task`, sem lançar na chamada.
- `ModeloExtensions.EntidadeDeEmpresa<[DynamicallyAccessedMembers(…)] T>(this ModelBuilder, SiGestaoDbContext contexto) where T : EntidadeDeEmpresa`, que devolve `EntityTypeBuilder<T>`: `HasQueryFilter(FiltroEmpresa, e => e.EmpresaId == contexto.EmpresaActualId)`, chave estrangeira para `Empresa` com `DeleteBehavior.Restrict` e nome `FK_{Tabela}_Empresa`, índice em `EmpresaId` com o nome `IX_{Tabela}_Empresa` (o nome por omissão, `IX_{Tabela}_EmpresaId`, limitaria as tabelas a 17 caracteres; assim cabem 19, como na chave estrangeira).

## Ficheiros a tocar
- `src/Simansoft.SiGestao.Core/Dados/`: `SiGestaoDbContext.cs` (novo); `ModeloExtensions.cs`: `EntidadeDeEmpresa<T>`; `UtcConverter.cs`: truncar ao microssegundo.
- `tests/Simansoft.SiGestao.Core.Tests/`: `.csproj` (refere o `Testing`) e `Sgbds.cs`; em `Dados/`, `RegistoTeste.cs`, `ContextoTeste.cs` e os quatro ficheiros de testes.

## Riscos
- **Regressão:** só acrescenta; o `Core.Tests` passa a precisar de Docker para os testes novos.
- **AOT:** construtor anotado (o requisito passa a quem chama), `T` com o `[DynamicallyAccessedMembers]` de `Entity<T>()` e filtro com lambda genérica, tudo provado sem avisos na secção 14.
- **CLS:** `SiGestaoDbContext` (CS3009) e `EntidadeDeEmpresa<T>` levam `[CLSCompliant(false)]` se o EF Core não for CLS-compliant.
- **Portabilidade:** `Restrict` em vez de cascata; com `FK_{Tabela}_Empresa` e `IX_{Tabela}_Empresa`, as entidades de empresa cabem nos 30 caracteres até tabelas de 19, e o `VerificadorModelo` apanha as maiores; o Guid v7 em índice agrupado no SQL Server é risco aceite (secção 13).
- **Concorrência:** `Versao` gerida pela aplicação; um conflito dá `DbUpdateConcurrencyException`.
- **Segurança:** sem pooling (ADR 0014); um contexto por empresa (ADR 0015); mensagens sem dados de outra empresa.

## Etapas condicionais
- **Revisão de dados:** sim; cria o primeiro `DbContext` e a configuração da `Empresa`.
- **Documentação:** sim; `docs/guias/convencoes.md` (tabelas no singular, `Set<T>()` sem `DbSet`, `EntidadeDeEmpresa<T>()`, `ApplyConfiguration` uma a uma, sem pooling, `Add` para linhas novas, porque o `Id` nasce preenchido e o EF as trata como existentes (`Update` marca-as como alteradas, `Attach` deixa-as inalteradas), datas ao microssegundo, também nos parâmetros das consultas e não no objecto em memória, `ToTable` não se usa (D5) porque os nomes `FK_` e `IX_` vêm do nome da tabela, e uma entidade anexada que se altere ou elimine tem de trazer a `Versao` lida) e `docs/arquitectura/visao-geral.md` (composição do modelo: `Core`, módulos e distro).

# Memória do SQL Server nos testes — `memoria-sqlserver-testes`

Branch `test/memoria-sqlserver-testes`. ADR 0010, 0027 e 0028.

## Objectivo

Cada teste do `Core.Tests` apaga, no fim, as bases que criou, para o contentor do SQL Server não acumular a memória de todas e não bloquear o Docker. A alteração é toda em `tests/` e na documentação. **Fora:** o kit `Simansoft.SiGestao.Testing` (público; sem entrada no `CHANGELOG.md`), o `Api.Tests` (3 bases, cerca de 1,2 GiB), os outros projectos de testes, limites de memória e dependências novas.

Medido em Windows 11 ARM64, Docker com 15,4 GB, imagem do Azure SQL Database, só os 381 testes `Sgbd=SqlServer` do `Core.Tests`:

| Variante | Pico | Duração | Resultado |
|---|---|---|---|
| Hoje (28/12, em duas partes) | 11,87 GiB | 1552 s | Docker bloqueado no fim |
| `MSSQL_MEMORY_LIMIT_MB=4096` | 4,16 GiB | — | 253 falhas: erro 701 às cerca de 97 bases |
| Apagar cada base no fim do teste | 1,80 GiB | 653 s | 368 passam; 13 falham por partilharem uma base |

Cada base aberta prende memória que o motor não liberta: um limite só muda o número de bases a que falha. O `AUTO_CLOSE` não existe no Azure SQL Database.

## Critérios de aceitação

1. `dotnet build` sem avisos; `dotnet format --verify-no-changes` passa; `git diff origin/main --stat -- src Directory.Packages.props CHANGELOG.md` sai vazio.
2. O teste novo falha antes da alteração, porque a base ainda existe, e passa depois, nos dois SGBD.
3. O `Core.Tests` completo passa localmente, com os dois SGBD, sem o Docker bloquear. Os 1036 testes actuais continuam todos; o total passa a 1038 (proposta 1).
4. O pico de memória do contentor (`docker stats`) e a duração do `Core.Tests` completo ficam no PR, ao lado dos valores de 23/12: 12,7 GiB e 31 min.
5. CI verde nas quatro linhas. O passo «Testar» não passa o máximo das três medições da `main` mais 10 %: `ubuntu-latest` 778 s, `azure` 1525 s, `windows-latest` 439 s, macOS 85 s (proposta 2).
6. O `testes.md` explica o que se faz e porquê, com os números. PR aberto, sem integrar.

## Testes a escrever

**`Core.Tests/Dados/ApagarBasesTests.cs`** (novo; `Theory`, `Sgbds.Todos`): `After_BaseCriadaNoTeste_ApagaABase`. Cria a base com `BaseTeste.CriarAsync` e confere que `CanConnectAsync` dá verdadeiro. Tira o `ApagarBasesAttribute` de `BeforeAfterTestAttributes` do próprio teste (`IXunitTest.TestMethod`), com `Assert.Single`, e chama o seu `After`. **Resultado:** `CanConnectAsync` dá falso. Não depende da ordem entre testes, e o `Assert.Single` prova que o atributo está ligado ao assembly; a segunda chamada, a do xUnit, já não encontra nada. A excepção `partilhada` não precisa de teste: sem ela, falham 13 do `CapturaAuditoriaPersistenciaTests`.

**Tipos e membros novos (só em `tests/`):** `ApagarBasesAttribute` (`Registar`, `After`), `BaseTeste.Apagar()` e o parâmetro `partilhada` de `BaseTeste.CriarAsync`.

## Ficheiros a tocar

**A etapa do codificador não se aplica:** não há código em `src/`, e o codificador não altera `tests/`. O testador faz dois commits: (1) o teste, com o atributo declarado e o `After` vazio, para falhar na asserção; (2) a alteração. Depois corre as suites.

- `Core.Tests/Dados/ApagarBasesAttribute.cs` (novo): atributo de assembly, `BeforeAfterTestAttribute`. Guarda as bases por `TestContext.Current.Test.UniqueID` e, no `After`, retira-as e apaga-as.
- `Core.Tests/Dados/BaseTeste.cs`: `Apagar()` chama `Database.EnsureDeleted()` (o `After` é síncrono). `CriarAsync(…, bool partilhada = false)` regista a base logo depois de `NovaBase()`, para apagar também a de uma criação falhada. As outras 184 chamadas não mudam.
- `Core.Tests/Auditoria/CapturaAuditoriaPersistenciaTests.cs`: `partilhada: true`. Fica uma base por SGBD até ao fim.

## Riscos

- **Falha do `DROP` faz falhar o teste.** É de propósito: em silêncio, a memória voltava a crescer. Se um tempo esgotado ou o erro 42019 aparecer no CI, pára-se e pergunta-se; não se engole a excepção.
- **Trabalho em segundo plano.** Os testes de concorrência esperam pelas tarefas ou cancelam-nas. Só um teste já falhado por prazo pode deixar uma presa, e aí o `DROP` pode juntar um segundo erro ao primeiro.
- **PostgreSQL, `mssql/server` e LocalDB: por medir.** A prova só correu no contentor do Azure. O PostgreSQL não tinha o problema de memória e ganha um `DROP` por teste. Se o critério 5 falhar por isso, regista-se só a base do SQL Server.
- **Portabilidade e AOT:** só API do EF, sem SQL à mão; os testes ficam fora do AOT. **Segurança:** só se apagam bases com nome criado por `NovaBase()`, também na instância externa. A base de um teste falhado deixa de ficar para inspecção.

## Etapas condicionais

- **Revisão de dados: não.** O modelo e as migrações não mudam.
- **Documentação: sim.** `docs/guias/testes.md`: em «Integração», um parágrafo com o porquê, os números e a excepção `partilhada`; em «Instância externa», «Bases que ficam» passa a dizer que o kit não apaga, mas o `Core.Tests` apaga as suas, menos a partilhada. ADR 0027: proposta 3.

## Propostas a decidir

1. **Total do `Core.Tests`: 1036 ou 1038?** O teste novo soma dois, um por SGBD. **Recomendação:** aceitar 1038. Para manter 1036, tira-se o teste, e a única prova passa a ser a medição da memória.
2. **Limite de «claramente mais lento».** **Recomendação:** o máximo já medido mais 10 %; acima disso, repete-se a execução uma vez antes de concluir.
3. **ADR 0027.** Diz que as bases da instância externa «não são apagadas» e que se acumula «uma base por teste». A decisão, que é do kit, mantém-se, mas as frases deixam de ser exactas para o `Core.Tests`. **Recomendação:** uma nota datada nesses dois pontos, como a mitigação de 2026-12-03, sem ADR novo.

# Dados fictícios e comando semear — Plano

Fase 6 de 6 do sub-projecto 1 ([índice](2026-12-01-dados-distro.md)); especificação: [plataforma](../especificacoes/2026-11-30-plataforma-design.md), secções 9 (dados fictícios e `semear`), 10 e 13; D16. Branch `feat/dados-ficticios`.

## Objectivo
Criar o `Simansoft.SiGestao.SampleData` (gerador com semente, cenário `Demonstracao` e `Semeador`) e o comando `semear --cenario <Nome>` da Comunidade, para os testes e as demonstrações verem os mesmos dados. Fecha o sub-projecto 1.

**Fora:** séries, utilizadores e `Fuso` no gerador (sub-projectos 2 e 3); contextos por empresa no `Semeador` (ver Riscos).

## Critérios de aceitação
1. Os testes abaixo passam; os da Comunidade nos dois SGBD, localmente com Docker e no CI.
2. Build sem avisos nem supressões IL; `dotnet format --verify-no-changes` passa; nenhum pacote novo.
3. O `SampleData` herda `IsAotCompatible=true`, é empacotável e só refere o `Core`: `dotnet list src/Simansoft.SiGestao.SampleData reference` mostra só o `Core`, e o `.csproj` não tem `PackageReference`.
4. Numa base vazia de cada SGBD, `migrar` e depois `semear --cenario Demonstracao` deixam as 23 empresas; um segundo `semear` é recusado e não altera a base (testes do `SemearTests.cs`).

## Testes a escrever
Projecto novo `tests/Simansoft.SiGestao.SampleData.Tests` (unitários) e `SemearTests.cs` no `Comunidade.Tests` (Theory por SGBD, base preparada com `migrar`). Antes do código, a falha é o projecto `SampleData` e os símbolos em falta.

| Ficheiro | Teste | Entrada | Resultado esperado |
|---|---|---|---|
| `GeradorDadosFicticiosTests.cs` | `GerarEmpresa_Semente42_PrimeiroNuitFixo` | `new GeradorDadosFicticios(42).GerarEmpresa()` | NUIT igual ao literal de `new Random(42).Next(100_000_000, 1_000_000_000)` no .NET 11, calculado uma vez pelo testador e escrito no teste |
| | `GerarEmpresa_MesmaSemente_MesmasEmpresas` | duas instâncias com a semente 7, 20 empresas cada | nomes e NUIT iguais, pela mesma ordem |
| | `GerarEmpresa_SementesDiferentes_NuitDiferentes` | sementes 1 e 2, 20 empresas cada | sequências de NUIT diferentes |
| | `GerarEmpresa_MilEmpresas_NuitValidosEUnicos` | 1000 empresas, semente 42 | todos válidos para `MZ`, distintos, nenhum `000000000` |
| | `GerarEmpresa_VinteEmpresas_PaisMzEFormaJuridica` | 20 empresas, semente 42 | `Pais == "MZ"`; o nome acaba em `Lda`, `SA` ou `& Filhos` |
| `Cenarios/DemonstracaoTests.cs` | `CriarEmpresas_Sempre_TresFixasEVinteGeradas` | `new Demonstracao().CriarEmpresas()` | 23; as três primeiras são as fixas abaixo; as outras vinte, as primeiras de `GeradorDadosFicticios(42)` |
| | `CriarEmpresas_DuasVezes_MesmosNomesENuit` | duas chamadas | iguais, pela mesma ordem |
| | `CriarEmpresas_Sempre_NuitUnicos` | uma chamada | 23 NUIT distintos |
| `SemearTests.cs` | `ExecutarAsync_SemearDemonstracao_Grava23Empresas` | `semear --cenario Demonstracao` | 0; 23 empresas lidas, com os nomes e NUIT do cenário |
| | `ExecutarAsync_SemearBaseComEmpresas_SaiComErroENaoAltera` | segundo `semear` | diferente de 0; continuam 23 |
| | `ExecutarAsync_SemearComMigracoesPendentes_SaiComErro` | base nova, sem `migrar` | diferente de 0; o erro manda correr `migrar` |
| | `TransaccaoSerializavel_DuasBasesVaziasEmSimultaneo_SoUmaGrava` (Theory por SGBD) | dois contextos, cada um numa transacção serializável: os dois contam empresas (0), depois gravam empresas com NUIT diferentes em simultâneo e confirmam | só um grava e confirma; o outro falha; a base fica só com as empresas de um |
| | `ExecutarAsync_SemearCenarioInexistente_ListaCenarios` (Theory) | `semear --cenario Xpto` e `semear` sem `--cenario` | diferente de 0; o erro lista `Demonstracao` |

Empresas fixas do cenário, todas com país `MZ`: «Ferragens da Matola, Lda» (`400000001`), «Transportes da Beira, SA» (`400000002`) e «Machava & Filhos» (`400000003`).

Tipos e membros novos:
- `SampleData.GeradorDadosFicticios(int semente)`: `Empresa GerarEmpresa()`, com um só `System.Random(semente)` e listas embutidas de apelidos, lugares e formas jurídicas (sem Bogus). Em cada empresa tira primeiro o NUIT, com `Next(100_000_000, 1_000_000_000)`, repetido se já saiu, e depois as partes do nome.
- `SampleData.Cenarios.Cenario` (abstracta): `string Nome`; `IReadOnlyList<Empresa> CriarEmpresas()`. `Cenarios.Demonstracao : Cenario`, com `Nome = "Demonstracao"`.
- `SampleData.Semeador`: `static Task SemearAsync(SiGestaoDbContext contexto, Cenario cenario, CancellationToken)`. Numa transacção `IsolationLevel.Serializable` (portável, sem SQL próprio), verifica que a base não tem nenhuma `Empresa` (senão, `InvalidOperationException`), grava todas num só `SaveChangesAsync` e confirma. Se outro `semear` gravar ao mesmo tempo, a base recusa um dos dois (falha de serialização no PostgreSQL, *deadlock* no SQL Server), e esse desfaz tudo e sai com erro.
- `Comandos` (Comunidade): `semear --cenario <Nome>`, lido de `args`; recusa, com mensagem em português e código de saída diferente de 0, um cenário inexistente (e lista os disponíveis), migrações pendentes e uma base com empresas.

## Ficheiros a tocar
- `src/Simansoft.SiGestao.SampleData/` (novo): `.csproj` (refere o `Core`), `GeradorDadosFicticios.cs`, `Cenarios/Cenario.cs`, `Cenarios/Demonstracao.cs`, `Semeador.cs`.
- `src/Simansoft.SiGestao.Comunidade/`: o `.csproj` refere o `SampleData`; `Comandos.cs` ganha o `semear` e a lista de cenários `[new Demonstracao()]`.
- `tests/Simansoft.SiGestao.SampleData.Tests/` (novo, com `Cenarios/` a espelhar o `SampleData`) e `tests/Simansoft.SiGestao.Comunidade.Tests/SemearTests.cs`; `SiGestao.slnx`.

## Riscos
- **Desvio à especificação:** o `Semeador` recebe um contexto, não uma fábrica de contextos. Sem dados por empresa nesta fase, um só `SaveChanges` grava o cenário inteiro ou nada; a fábrica com `Database.UseTransaction` entra no sub-projecto 2, com as séries.
- **Concorrência:** dois `semear` em simultâneo podiam ver os dois a base vazia, e com cenários de NUIT diferentes o índice único não os travava. A transacção serializável inclui a verificação e a gravação; o teste prova-o com dois contextos, sem depender do tempo de execução.
- **Segurança:** o `semear` recusa uma base com empresas, e o guia diz que é só para testes e demonstrações. Um NUIT fictício pode coincidir com um real (risco aceite, secção 13).
- **Portabilidade:** o semeador só usa o modelo, e os testes correm nos dois SGBD. Se o `System.Random(semente)` mudar numa versão do .NET, o teste do NUIT fixo falha e actualiza-se o valor na mesma alteração.
- **AOT e CLS:** sem reflexão; `Set<Empresa>()` com tipo concreto; `SemearAsync` leva `[CLSCompliant(false)]` se houver CS3001.
- **Regressão:** o host ganha um comando; o `migrar` e o host web não mudam.

## Etapas condicionais
- **Revisão de dados:** não; não toca no modelo nem nas migrações, só grava dados pelo modelo existente.
- **Documentação:** sim; `docs/guias/testes.md`: cenários, o `Demonstracao` e como montar uma demonstração (comandos da secção 9 da especificação); `docs/guias/criar-uma-distro.md`: compor cenários próprios a partir dos da base.

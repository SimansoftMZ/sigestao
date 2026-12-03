# Fase 1 da numeração — `fuso-empresa`

Fase 1 de `docs/planos/2026-12-03-numeracao.md`. Contrato: `docs/especificacoes/2026-11-30-numeracao-design.md` (N3, secções 4, 7, 8, 10 e 11) e ADR 0018, 0004, 0019, 0025, 0026 e 0028. Decisão 1 do plano geral: migração `FusoEmpresa` agora e `Numeracao` na fase 2. Interpretações 2, 3 e 4: `RelogioFixo` público no kit; empresas fixas também com `Africa/Maputo`; as empresas que já existam ficam com `Fuso` vazio.

## Objectivo

A `Empresa` passa a ter um `Fuso` IANA obrigatório e validado, e `Empresa.Hoje(TimeProvider)` dá o dia local da empresa. Os dados fictícios, a migração da Comunidade e o kit de testes (`RelogioFixo`) acompanham a mudança.
**Fora:** `Serie`, `ContadorSerie`, `NumeroDocumento`, `Numerador`, as regras do interceptor e as séries do cenário (fases 2 a 5); exigir que o identificador seja IANA e não Windows (ver os riscos).

## Critérios de aceitação

1. `dotnet build` passa com avisos como erros e sem supressões `IL2xxx`/`IL3xxx` (critério 1 da especificação).
2. Os testes unitários de `EmpresaTests`, `RelogioFixoTests`, `GeradorDadosFicticiosTests` e `DemonstracaoTests` da tabela abaixo passam sem Docker (critério 4).
3. Os testes de integração da tabela, os reutilizados `Comunidade.Tests/ModeloTests.HasPendingModelChanges_ModeloDaComunidade_Falso` e `Verificar_ModeloDaComunidade_SemViolacoes`, e `Core.Tests/Dados/ModeloTests.Verificar_ModeloDoContextoTeste_SemViolacoes` (que falha se faltar o `HasMaxLength`) passam em todas as linhas de `Sgbds.Todos` (critério 5, parte da fase 1).
4. Cada projecto de migrações tem um único `*_FusoEmpresa.cs` novo, gerado com `dotnet ef migrations add FusoEmpresa` (comandos de `docs/guias/criar-uma-distro.md`, com o nome trocado), com a coluna `Fuso` de 50 caracteres, não nula, valor por omissão `""`; o resto da pasta `Migrations` só muda no snapshot.
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam (critério 7); nenhuma definição do GitHub mudou e nenhum pacote foi publicado ou acrescentado (critério 9).

## Testes a escrever

| Ficheiro (em `tests/`) | Nome | Entrada → resultado esperado |
|---|---|---|
| `Core.Tests/Empresas/EmpresaTests.cs` | `Construtor_FusoValido_GuardaFuso` | `"Africa/Maputo"` → `Fuso == "Africa/Maputo"` |
| idem | `Construtor_FusoInvalido_LancaArgumentException` | `[MemberData(FusosInvalidos)]`: `"Africa/Xpto"`, `""`, `"  "`, `new string('A', 51)` → `ArgumentException`, `ParamName == "fuso"` |
| idem | `Fuso_ValorValido_AlteraFuso` | `"Europe/Lisbon"` → `Fuso == "Europe/Lisbon"` |
| idem | `Fuso_ValorInvalido_LancaArgumentExceptionEMantemFuso` | os mesmos `FusosInvalidos` → `ArgumentException`, `ParamName == "fuso"`, `Fuso` continua `"Africa/Maputo"` |
| idem | `Hoje_2230UtcDe31Dez2026EmMaputo_Devolve1Jan2027` | `new RelogioFixo(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero))` → `new DateOnly(2027, 1, 1)` |
| `Testing.Tests/RelogioFixoTests.cs` (projecto já existe) | `GetUtcNow_HoraComDesvio_DevolveMesmoInstanteEmUtc` | `2027-01-01 00:30 +02:00` → igual ao dado e `Offset == TimeSpan.Zero` |
| `SampleData.Tests/GeradorDadosFicticiosTests.cs` | `GerarEmpresa_VinteEmpresas_FusoMaputo` | semente 42, 20 empresas → todas `"Africa/Maputo"` |
| `SampleData.Tests/Cenarios/DemonstracaoTests.cs` | `CriarEmpresas_Sempre_TodasComFusoMaputo` | 23 empresas, as três fixas incluídas → todas `"Africa/Maputo"` |
| `Core.Tests/Dados/ModeloTests.cs` (Theory, `Sgbds.Todos`) | `Ler_EmpresasGravadas_DevolveFuso` | `BaseTeste` grava A com `"Africa/Maputo"` e B com `"Europe/Lisbon"` → lidas sem empresa activa, cada uma com o seu fuso |
| idem | `Model_Empresa_FusoObrigatorioCom50Caracteres` | `FindProperty("Fuso")`: `GetMaxLength() == 50`, `IsNullable == false` |
| `Comunidade.Tests/ComandosTests.cs` | `ExecutarAsync_MigrarBaseVazia_AplicaInicial` passa a `ExecutarAsync_MigrarBaseVazia_AplicaTodas` | aplicadas == `GetMigrations()`, e uma termina em `_FusoEmpresa` (o teste actual exige uma só migração e partiria) |
| `Comunidade.Tests/SemearTests.cs` | `ExecutarAsync_SemearDemonstracao_Grava23Empresas` (alterado) | o tuplo comparado ganha `Fuso`: as 23 lidas com `"Africa/Maputo"` |

**Mensagem do «desconhecido» e do «mais de 50»:** uma só verificação (`IsNullOrWhiteSpace`, depois `Length > 50`, depois `TryFindSystemTimeZoneById`) e uma só mensagem, «O fuso deve ser um identificador IANA conhecido, com até 50 caracteres.». Os testes não os distinguem: não há identificador do sistema com mais de 50 caracteres, por isso a diferença não se observa; basta a recusa com `ParamName == "fuso"`. O limite de tamanho fica no código para garantir a coluna e evitar procurar textos enormes.

**Membros novos:** `Empresa(string nome, string pais, string numeroFiscal, string fuso)` (substitui o actual); `string Fuso { get; set; }` validado, com campo `_fuso`, sem validação no construtor privado do EF, como o `Nome`; `DateOnly Hoje(TimeProvider relogio)` com `ArgumentNullException.ThrowIfNull` e a fórmula da secção 4 (`FindSystemTimeZoneById(Fuso)`); `public sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider` em `Simansoft.SiGestao.Testing`, com `GetUtcNow() => agora.ToUniversalTime()`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Empresas/Empresa.cs`: construtor com `fuso`, propriedade `Fuso` validada, `Hoje`.
- `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`: `e.Property(x => x.Fuso).HasMaxLength(50);`.
- `src/Simansoft.SiGestao.Testing/RelogioFixo.cs` (novo): o relógio fixo.
- `src/Simansoft.SiGestao.SampleData/GeradorDadosFicticios.cs` e `Cenarios/Demonstracao.cs`: `"Africa/Maputo"` (4 chamadas).
- `src/Simansoft.SiGestao.Comunidade.Migrations.{PostgreSql,SqlServer}/Migrations/`: `*_FusoEmpresa.cs`, `.Designer.cs` e snapshot, gerados.
- Testes (testador): os da tabela e as 11 chamadas a `new Empresa(` acertadas: `EmpresaTests.cs` (6), `BaseTeste.cs` (2), `Core.Tests/Dados/ModeloTests.cs` (2, na mesma linha), `SemearTests.cs` (1, `CenarioPt` com `"Europe/Lisbon"`).
- `docs/guias/criar-uma-distro.md` e `docs/guias/testes.md` (documentador; ver etapas).

Contagem: 16 chamadas a `new Empresa(` em 15 linhas (4 em `src`, 11 em `tests`, 1 no exemplo do guia).

## Riscos

- **Regressão:** o construtor público muda de assinatura (sem versão publicada); `ExecutarAsync_MigrarBaseVazia_AplicaInicial` parte se não for alterado. Uma empresa lida de uma base antiga tem `Fuso` vazio e `Hoje` lança `TimeZoneNotFoundException`/`ArgumentException`; aceite pela interpretação 4.
- **Fusos no CI:** os testes unitários provam `Africa/Maputo` e `Europe/Lisbon` em Linux, Windows e macOS; um runner sem tzdata ou com `InvariantGlobalization` falha logo aí (hoje nenhum projecto o activa).
- **Identificador Windows:** `TryFindSystemTimeZoneById` também aceita `"South Africa Standard Time"`, que o .NET converte noutros sistemas. Fica como a especificação; exigir IANA (`TryConvertIanaIdToWindowsId`) seria um desvio a decidir pelo responsável.
- **Portabilidade entre SGBD:** só uma coluna de texto com `HasMaxLength`; sem SQL próprio (ADR 0028). Identificadores sem novidade (ADR 0004).
- **AOT:** `TimeZoneInfo` e `TimeProvider` não usam reflexão. **Concorrência e segurança:** sem efeito; nenhum pacote novo (ADR 0026).

## Etapas condicionais

- **Revisão de dados: sim.** Muda o modelo da `Empresa` e há migração nova nos dois provedores.
- **Documentação: sim.** `criar-uma-distro.md`: hosts sem `InvariantGlobalization`, imagens com tzdata (variantes `-extra`, não *chiseled*), o `fuso` no exemplo `Lojas` e a migração `FusoEmpresa` como exemplo de migração seguinte. `testes.md`, secção do kit: o `RelogioFixo`.

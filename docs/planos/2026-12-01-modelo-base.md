# Modelo base no Core — Plano

Fase 1 de 6 do sub-projecto 1 ([índice](2026-12-01-dados-distro.md)); especificação: [plataforma](../especificacoes/2026-11-30-plataforma-design.md), secções 7, 8 e 11. Branch `feat/modelo-base`.

## Objectivo
Criar no `Core` os tipos de dados que não precisam de base de dados (`Entidade`, `EntidadeDeEmpresa`, `Empresa`, `NumeroFiscal`, `EmpresaActual` e o conversor UTC), com testes unitários. Corrigir o comentário de `InformacaoProduto.Licenca` para citar o ADR 0017.

**Fora:** `SiGestaoDbContext`, filtro, regras do `SaveChanges` e interceptor (fases 3 e 4); `Fuso` e `Empresa.Hoje` (sub-projecto 2); regras de escrita na `Empresa` (sub-projecto 3).

## Critérios de aceitação
1. Os testes da secção seguinte passam com `dotnet test --no-build --coverlet`, e os existentes continuam verdes.
2. `dotnet build` passa sem avisos, e `rg -n "UnconditionalSuppressMessage|IL[23][0-9]{3}" src tests Directory.Build.props` não encontra nada.
3. `dotnet format --verify-no-changes` passa.
4. `src/Simansoft.SiGestao.Core/InformacaoProduto.cs` cita «ADR 0017» e já não cita «ADR 0001».
5. A única dependência nova é `Microsoft.EntityFrameworkCore.Relational` (MIT), no `Core`, sem provedor.

## Testes a escrever
Unitários, em `tests/Simansoft.SiGestao.Core.Tests/`, nas pastas `Dados/` (`UtcConverterTests.cs`) e `Empresas/` (os outros três), como o `Core`. Antes do código, falham por erro de compilação nos símbolos novos.

| Ficheiro | Teste | Entrada | Resultado esperado |
|---|---|---|---|
| `NumeroFiscalTests.cs` | `EValido_MzNoveAlgarismos_Verdadeiro` (Theory) | `("MZ", "400000001")`, `("MZ", "012345678")` | `true` |
| | `EValido_MzInvalido_Falso` (Theory) | `"000000000"`, `"40000000A"`, 8 e 10 algarismos, `""`, `"٤٠٠٠٠٠٠٠١"` (algarismos árabes) | `false` |
| | `EValido_OutroPaisAte20Caracteres_Verdadeiro` (Theory) | `("PT", "1")`, `("PT", 20 algarismos)`, `("PT", "ab12CD")` | `true` |
| | `EValido_OutroPaisInvalido_Falso` (Theory) | `("PT", "")`, `("PT", "   ")`, `("PT", 21 caracteres)`, `("PT", " 123")`, `("PT", "12 34")`, `("PT", "12-34")`, `("PT", "É1")` | `false` |
| | `EValido_NumeroNulo_Falso` (Theory) | `("MZ", null!)`, `("PT", null!)` | `false` |
| `EmpresaTests.cs` | `Construtor_DadosValidos_GuardaValoresComIdVersao7` | `("Ferragens da Matola, Lda", "MZ", "400000001")` | propriedades iguais; `Id.Version == 7` |
| | `Construtor_DadoInvalido_LancaArgumentException` (Theory) | nome `""`, `"  "` ou com 201 caracteres; país `"mz"`, `"MOZ"` ou `"M1"`; NUIT `"000000000"` | `ArgumentException` |
| | `Construtor_NumeroFiscalNulo_LancaArgumentException` | `("Empresa", "MZ", null!)` | `ArgumentException` (não `NullReferenceException`) |
| | `Construtor_OutroPaisMinusculas_GuardaEmMaiusculas` | `("Empresa", "PT", "ab12")` | `NumeroFiscal == "AB12"` |
| | `Nome_ValorInvalido_LancaArgumentExceptionEMantemNome` | `empresa.Nome = ""` | `ArgumentException`; `Nome` inalterado |
| `EmpresaActualTests.cs` | `Id_SemDefinir_ENulo` | `new EmpresaActual()` | `Id == null` |
| | `Definir_PrimeiraVez_GuardaId` | `Definir(a)` | `Id == a` |
| | `Definir_SegundaVez_LancaInvalidOperationException` (Theory) | `Definir(a)` e depois `Definir(b)`, ou outra vez `Definir(a)` | excepção; `Id == a` |
| | `Definir_GuidVazio_LancaArgumentException` | `Definir(Guid.Empty)` | `ArgumentException`; `Id == null` |
| `UtcConverterTests.cs` | `ConvertToProvider_Utc_DevolveOMesmoValor` | `DateTime` com `Kind` UTC | o mesmo valor |
| | `ConvertToProvider_NaoUtc_LancaArgumentException` (Theory) | `Kind` `Local` e `Unspecified` | `ArgumentException` |
| | `ConvertFromProvider_Unspecified_DevolveKindUtc` | `DateTime` com `Kind` `Unspecified` | os mesmos `Ticks`, `Kind` UTC |

Tipos novos, com comentário XML, em `Simansoft.SiGestao.Core.Dados` (`Entidade`, `EntidadeDeEmpresa`, `UtcConverter`) e `Simansoft.SiGestao.Core.Empresas` (`Empresa`, `NumeroFiscal`, `EmpresaActual`), uma pasta por namespace:
- `abstract class Entidade`: `Guid Id { get; private set; } = Guid.CreateVersion7()`; `[ConcurrencyCheck] int Versao { get; private set; }`.
- `abstract class EntidadeDeEmpresa : Entidade`: `[ConcurrencyCheck] Guid EmpresaId { get; private set; }`.
- `sealed class Empresa : Entidade`: construtor `(string nome, string pais, string numeroFiscal)` que valida; `Nome` com `set` que valida; `Pais` e `NumeroFiscal` só se definem na criação; construtor privado sem parâmetros, para o EF materializar sem validar.
- `static class NumeroFiscal`: `bool EValido(string pais, string numero)`, um só `switch` por país (D8); um número nulo é inválido. `MZ`: 9 algarismos ASCII, diferente de `000000000`. Outro país: 1 a 20 letras e algarismos ASCII, sem espaços nem outros caracteres. A `Empresa` guarda o número em maiúsculas (`ToUpperInvariant`), para o índice único `(Pais, NumeroFiscal)` não depender da collation (ADR 0004).
- `sealed class EmpresaActual`: `Guid? Id`; `void Definir(Guid empresaId)`, no máximo uma vez.
- `sealed class UtcConverter : ValueConverter<DateTime, DateTime>`: recusa na escrita o `Kind` que não seja UTC; devolve sempre `Kind` UTC na leitura.

## Ficheiros a tocar
- `Directory.Packages.props`: `Microsoft.EntityFrameworkCore.Relational`, última 11.x estável (pelo menos 11.0.0), por ordem alfabética.
- `docs/especificacoes/2026-11-30-plataforma-design.md`: regra do número fiscal de outros países (secção 7 e critério 6), decidida pelo responsável na revisão.
- `src/Simansoft.SiGestao.Core/Simansoft.SiGestao.Core.csproj`: `PackageReference` a esse pacote.
- `src/Simansoft.SiGestao.Core/`: `Dados/Entidade.cs`, `Dados/EntidadeDeEmpresa.cs`, `Dados/UtcConverter.cs`, `Empresas/Empresa.cs`, `Empresas/NumeroFiscal.cs` e `Empresas/EmpresaActual.cs` (novos); `InformacaoProduto.cs`: comentário de `Licenca`.
- `tests/Simansoft.SiGestao.Core.Tests/`: os quatro ficheiros de testes (novos), em `Dados/` e `Empresas/`.
- `.editorconfig`: `dotnet_style_namespace_match_folder = true:warning`, para o build recusar um namespace diferente da pasta; `docs/guias/convencoes.md`: a regra das pastas por conceito (decidida pelo responsável na revisão do PR).

## Riscos
- **Regressão:** nenhuma; só acrescenta tipos. **Concorrência:** não se aplica, não há base.
- **AOT:** `[ConcurrencyCheck]` e `ValueConverter` não dão avisos (secção 14 da especificação).
- **CLS:** se o EF Core não se declarar CLS-compliant, o `UtcConverter` dá CS3009. Marca-se o tipo com `[CLSCompliant(false)]`, como as regras CLS pedem para elementos não conformes (ADR 0011); nunca `NoWarn`.
- **Nomes:** dentro de `Empresa`, a propriedade `NumeroFiscal` esconde a classe; chama-se `Empresas.NumeroFiscal.EValido`.
- **Portabilidade e segurança:** NUIT só com algarismos ASCII (`char.IsAsciiDigit`, não `char.IsDigit`); mensagens em português, sem dados de outra empresa.

## Etapas condicionais
- **Revisão de dados:** sim; as entidades e o conversor fixam o modelo das fases seguintes (tamanhos, UTC, tokens de concorrência).
- **Documentação:** não; os termos já estão no glossário e as convenções de dados entram nas fases 2 a 4.

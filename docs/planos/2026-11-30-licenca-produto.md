# Constante `Licenca` em `InformacaoProduto` — Plano de implementação

## Objectivo

Acrescentar a `Simansoft.SiGestao.Core.InformacaoProduto` a constante pública `Licenca` com o valor `"AGPL-3.0-only"`, o identificador SPDX da licença decidida no ADR 0001. Assim o código passa a saber, em tempo de compilação, a licença do produto, tal como já sabe o `Nome`.

**Fora do âmbito:** ler o valor de `PackageLicenseExpression` (`Directory.Build.props`) em tempo de compilação ou de execução; expor a licença comercial; alterar `LICENSE`, `LICENCIAMENTO.md` ou outros ficheiros de licenciamento.

## Critérios de aceitação

1. `InformacaoProduto.Licenca` existe, é `public const string` e vale `"AGPL-3.0-only"`. Verifica-o o teste `Licenca_Sempre_EAgpl3SoVersao3`.
2. O teste existente `Nome_Sempre_ESiGestao` continua a passar.
3. `dotnet build` passa sem avisos (avisos são erros, analisadores AOT activos).
4. `dotnet test --no-build --coverlet` passa.
5. `dotnet format --verify-no-changes` passa.

## Testes a escrever

Ficheiro: `tests/Simansoft.SiGestao.Core.Tests/InformacaoProdutoTests.cs` (já existe; acrescenta-se um método).

| Nome | Entrada | Resultado esperado |
|---|---|---|
| `Licenca_Sempre_EAgpl3SoVersao3` | nenhuma; lê `InformacaoProduto.Licenca` | `Assert.Equal("AGPL-3.0-only", InformacaoProduto.Licenca)` |

Antes do código, o teste falha com `error CS0117: 'InformacaoProduto' does not contain a definition for 'Licenca'`.

Membros novos que o código terá de criar: `public const string Licenca` em `InformacaoProduto`, com comentário XML `/// <summary>Identificador SPDX da licença de código aberto do produto (ADR 0001).</summary>`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/InformacaoProduto.cs` — acrescentar a constante `Licenca` com comentário XML, a seguir a `Nome`.
- `tests/Simansoft.SiGestao.Core.Tests/InformacaoProdutoTests.cs` — acrescentar o teste `Licenca_Sempre_EAgpl3SoVersao3`.

## Riscos

- **Regressão:** nenhuma; só acrescenta um membro a uma classe estática.
- **Duplicação:** o mesmo valor existe em `PackageLicenseExpression` (`Directory.Build.props`). Se a licença mudar, é preciso mudar os dois; o ADR que substituir o 0001 deve lembrá-lo. Gerar a constante a partir do MSBuild seria mais código do que o pedido justifica.
- **Constante pública:** `const` é copiado para os assemblies consumidores na compilação; uma mudança futura do valor exige recompilar as distros. Aceitável: a licença só muda com novo ADR e nova versão.
- **Portabilidade entre SGBD, AOT, concorrência, segurança:** não se aplicam (literal de compilação, sem reflexão, sem dados, sem segredos).

## Etapas condicionais

- **Revisão de dados:** não. O diff não toca em modelo EF Core nem em migrações.
- **Documentação:** não. Nenhum documento em `docs/` nem o `AGENTS.md` enumera os membros de `InformacaoProduto`; o ADR 0001 já regista a licença `AGPL-3.0-only` e não muda. O comentário XML da constante basta.

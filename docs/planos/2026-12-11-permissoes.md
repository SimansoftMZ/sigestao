# Fase 2 da identidade — `permissoes`

Fase 2 de `docs/planos/2026-12-10-identidade.md`. Contrato: `docs/especificacoes/2026-11-30-identidade-design.md` (I4; secção 5, «Permissões»; secção 10, testes do `Core.Tests`) e ADR 0019. Interpretação 2 do índice: o `AddPermissoes` fica no `Core`, com o `IServiceCollection` que já chega pelo `Microsoft.EntityFrameworkCore.Relational` (conferido: o `.csproj` do `Core` só referencia esse pacote, e ainda não há nenhum método sobre `IServiceCollection` no `Core`). A pasta `Core/Identidade/` ainda não existe.

## Objectivo

O `Core` passa a ter a `Permissao`, com o código validado, e o `CatalogoPermissoes`, que junta as permissões que cada módulo regista com `servicos.AddPermissoes(...)` e recusa um código repetido no arranque. As quatro permissões da base fazem sempre parte do catálogo.
**Fora:** perfis, acessos e a regra «cabe» (fases 3 e 4); quem chama `AddPermissoes` no host (fase 5, no `AddSiGestao`); o endpoint do catálogo (fase 9). Sem migração; o `SiGestaoDbContext` não muda.

## Critérios de aceitação

1. `dotnet build` passa (avisos como erros, `IsAotCompatible`); `git diff origin/main -- src | rg "SuppressMessage|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGeneric" src/Simansoft.SiGestao.Core/Identidade` saem vazios.
2. `git diff --name-only origin/main -- src tests` lista só os três ficheiros de `Core/Identidade/` e os dois de testes abaixo; `git diff origin/main -- Directory.Packages.props src/Simansoft.SiGestao.Core/Simansoft.SiGestao.Core.csproj` sai vazio.
3. `PermissaoTests` e `CatalogoPermissoesTests` passam em todas as linhas do CI, incluindo `windows-latest` e `macos-26-intel` (unitários, sem SGBD).
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **`Permissao`** (`Identidade/Permissao.cs`): `public sealed record Permissao`, não posicional, com construtor `Permissao(string codigo, string descricao)` e propriedades só de leitura `Codigo` e `Descricao` (sem `init`, para um `with` não contornar a validação). Igualdade de record, ordinal.
  - Código válido: exactamente um ponto; dois segmentos não vazios, cada um só com letras ASCII (`A`–`Z`, `a`–`z`) e começado por maiúscula; até 100 caracteres no total, ponto incluído. Algarismos, acentos, espaços, `_`, `-` e outros símbolos recusam-se. PascalCase verifica-se só pela maiúscula inicial (dúvida 4). Senão: `ArgumentException`, `ParamName == "codigo"`, «O código da permissão deve ter a forma Area.Accao: dois segmentos de letras (A–Z, a–z), cada um começado por maiúscula, separados por um ponto, até 100 caracteres.» Nulo dá a mesma excepção, como na `Serie`.
  - Descrição nula, vazia ou só com espaços: `ArgumentException`, `ParamName == "descricao"`, «A descrição da permissão é obrigatória.» Sem tamanho máximo: não se grava na base.
- **`CatalogoPermissoes`** (`Identidade/CatalogoPermissoes.cs`): `public sealed class`, construtor `CatalogoPermissoes(IEnumerable<Permissao> permissoes)` (`ArgumentNullException.ThrowIfNull`), que guarda exactamente o que recebe:
  - elemento nulo: `ArgumentException`, `ParamName == "permissoes"`, «A lista de permissões tem um elemento nulo.»;
  - código repetido, comparado sem distinguir maiúsculas (`StringComparer.OrdinalIgnoreCase`, dúvida 1): `ArgumentException`, `ParamName == "permissoes"`, «A permissão «{codigo}» está registada mais de uma vez.», com o código da segunda ocorrência;
  - `public IReadOnlyList<Permissao> Todas` pela ordem recebida (servirá o `GET /v1/seguranca/permissoes` da fase 9);
  - `public bool Contem(string? codigo)`: verdadeiro só com o código exacto (ordinal); nulo dá falso.
- **`PermissoesBase`** (`Identidade/PermissoesBase.cs`): `public static class` com as quatro permissões em propriedades estáticas e o método de extensão.
  - `EmpresaAlterar` (`Empresa.Alterar`, «Alterar o nome e o fuso da empresa»); `PerfisGerir` (`Perfis.Gerir`, «Criar, alterar e apagar perfis»); `AcessosGerir` (`Acessos.Gerir`, «Dar, alterar e retirar acessos»); `UtilizadoresRedefinirPalavraPasse` (`Utilizadores.RedefinirPalavraPasse`, «Redefinir a palavra-passe de um utilizador»); `internal static IReadOnlyList<Permissao> Todas`, por esta ordem.
  - `public static IServiceCollection AddPermissoes(this IServiceCollection servicos, params Permissao[] permissoes)`, com `ThrowIfNull` nos dois. Passos: (1) valida já, construindo `new CatalogoPermissoes([.. Todas, .. registadas, .. permissoes])` e deitando-o fora, onde `registadas` são os `ImplementationInstance` dos descritores com `ServiceType == typeof(Permissao)` e não `IsKeyedService` (dúvida 2); (2) `servicos.AddSingleton(p)` por cada permissão; (3) `TryAddSingleton(sp => new CatalogoPermissoes([.. Todas, .. sp.GetServices<Permissao>()]))`, com fábrica explícita, sem construtor resolvido pelo contentor (dúvida 3). Vários módulos acumulam por chamadas sucessivas; `AddPermissoes()` sem argumentos regista só o catálogo com a base. Devolve `servicos`.

## Testes a escrever

Em `tests/Simansoft.SiGestao.Core.Tests/Identidade/`, namespace `Simansoft.SiGestao.Core.Tests.Identidade`, como o `SerieTests`: `Theory` com `InlineData` ou `MemberData` (`TheoryData<string>`, com `null!`); mensagens com `Assert.StartsWith(..., StringComparison.Ordinal)` e `ParamName` conferido. «Código de 100» é `"A" + 48×"a" + "." + "B" + 49×"b"`; «de 101» tem mais um `b`.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `PermissaoTests.cs` | `Construtor_CodigoValido_GuardaCodigoEDescricao` | `Empresa.Alterar`, `Utilizadores.RedefinirPalavraPasse`, `A.B`, `Saft.ExportarXML`, código de 100 → `Codigo` e `Descricao` iguais aos dados |
| idem | `Construtor_CodigoInvalido_LancaArgumentException` | `""`, `Empresa`, `Empresa.`, `.Alterar`, `Empresa..Alterar`, `Empresa.Alterar.Tudo`, `empresa.Alterar`, `Empresa.alterar`, `Empresa1.Alterar`, `Empresa.Alterar2`, `Município.Alterar`, `Empresa_X.Alterar`, `Empresa-X.Alterar`, ` Empresa.Alterar`, `Empresa.Alterar `, código de 101, `null` → mensagem do código, `codigo` |
| idem | `Construtor_DescricaoVazia_LancaArgumentException` | `""`, `"   "`, `null` → mensagem da descrição, `descricao` |
| `CatalogoPermissoesTests.cs` | `Construtor_CodigosDistintos_TodasPelaOrdemRecebida` | `Vendas.Emitir`, `Vendas.Anular` → `Todas` com as duas, por esta ordem |
| idem | `Construtor_CodigoRepetido_LancaArgumentException` | `Vendas.Emitir` duas vezes, com a mesma e com outra descrição, e `Vendas.Emitir` com `Vendas.EMITIR` → mensagem com o segundo código, `permissoes` |
| idem | `Construtor_ElementoNulo_LancaArgumentException` | `[Vendas.Emitir, null!]` → mensagem do nulo, `permissoes` |
| idem | `Contem_CodigoRegistado_Verdadeiro` | catálogo com `Vendas.Emitir`; `"Vendas.Emitir"` → verdadeiro |
| idem | `Contem_CodigoNaoRegistado_Falso` | mesmo catálogo; `Vendas.Anular`, `Vendas.EMITIR`, `""`, `null` → falso |
| idem | `AddPermissoes_SemPermissoes_CatalogoComAsQuatroDaBase` | `new ServiceCollection().AddPermissoes()` e `BuildServiceProvider()` → `Todas` igual às quatro da tabela acima, códigos e descrições, por essa ordem |
| idem | `AddPermissoes_DoisModulos_JuntaBaseEOsDois` | duas chamadas (`Vendas.Emitir`; `Stocks.Mover`) → seis permissões, a base primeiro e depois pela ordem do registo; duas resoluções dão a mesma instância |
| idem | `AddPermissoes_CodigoJaRegistado_LancaArgumentExceptionNoRegisto` | segunda chamada com `Vendas.Emitir` → excepção na chamada, antes do `BuildServiceProvider` |
| idem | `AddPermissoes_CodigoDaBase_LancaArgumentException` | `AddPermissoes(new Permissao("Empresa.Alterar", "Outra"))` → mensagem com `Empresa.Alterar` |

O `ServiceCollection` chega ao `Core.Tests` pelas dependências do EF Core, sem pacote novo.

## Ficheiros a tocar

- criar `src/Simansoft.SiGestao.Core/Identidade/Permissao.cs`, `CatalogoPermissoes.cs` e `PermissoesBase.cs`, como acima, com comentários XML em toda a API pública;
- criar `tests/Simansoft.SiGestao.Core.Tests/Identidade/PermissaoTests.cs` e `CatalogoPermissoesTests.cs` (testador);
- alterar `docs/guias/convencoes.md` (documentador; ver etapas).

## Riscos

- **AOT:** a fábrica explícita evita o construtor resolvido por reflexão; o `GetServices<Permissao>()` de um tipo de referência é suportado pelo contentor em AOT. Se o build der `IL2xxx`/`IL3xxx`, a fase pára, sem supressões.
- **CLS:** se o `IServiceCollection` der `CS3001`, o `AddPermissoes` leva `[CLSCompliant(false)]`, como os métodos do `ModeloExtensions`.
- **Regressão:** só ficheiros novos; ninguém chama ainda o `AddPermissoes`. Uma `Permissao` registada como serviço resolve-se também sozinha (`GetService<Permissao>()` dá a última); ninguém o deve fazer.
- **Portabilidade:** a recusa sem distinguir maiúsculas evita, na fase 3, dois códigos que a colação do SQL Server trataria como iguais no `IX_PerfilPermissao_PerfilPerm`. Sem SQL nem modelo nesta fase.
- **Concorrência e segurança:** o catálogo é imutável depois de construído e partilhado como singleton. As mensagens só têm o código da permissão, nunca dados de empresa.

## Etapas condicionais

- **Revisão de dados: não.** Não toca no modelo, no `SiGestaoDbContext` nem em migrações.
- **Documentação: sim.** Em `convencoes.md`, nova secção «### Permissões» depois da «Numeração de documentos»: o módulo declara as suas permissões numa classe estática do seu projecto, com códigos `Area.Accao` (a regra exacta), e chama `servicos.AddPermissoes(...)` no seu `AddX()`; a base já está no catálogo e não se regista outra vez; um código repetido, também só na capitalização, é recusado na chamada que o repete; o `CatalogoPermissoes` é singleton e oferece `Todas` e `Contem`. Sem ADR novo.
- **`CHANGELOG.md`: não.** Só regista alterações que quebram a API pública; esta fase só acrescenta tipos.

## Dúvidas, decididas

O responsável aprovou o plano com as quatro recomendações em 2026-12-11, e com ele a leitura de que o código tem exactamente dois segmentos.

1. **Repetido sem distinguir maiúsculas.** A especificação diz «código repetido» sem dizer como se compara. **Recomendação:** recusar `Vendas.Emitir` com `Vendas.EMITIR` (`OrdinalIgnoreCase`), pela colação do SQL Server na fase 3; o `Contem` continua exacto, o que é seguro por não haver dois códigos que só difiram na capitalização.
2. **Recusa no registo, além da construção.** O catálogo é um singleton criado na primeira resolução, que pode vir depois do arranque. **Recomendação:** o `AddPermissoes` valida logo, reutilizando o construtor; o erro sai na chamada do módulo que repetiu, sem depender de o host resolver o catálogo.
3. **A base sempre no catálogo.** A especificação diz que «a base declara» as quatro, mas não quem as regista. **Recomendação:** a fábrica do catálogo junta-as sempre, antes das dos módulos; nenhuma distro funciona sem elas e o host não as pode esquecer. O construtor do `CatalogoPermissoes` não as junta, para os testes e para quem o construa à mão.
4. **PascalCase.** **Recomendação:** verificar só a maiúscula inicial de cada segmento; `EMPRESA.ALTERAR` e `Saft.ExportarXML` são aceites, porque uma regra mais estrita não tem definição sem ambiguidade com siglas.

## Acertos da revisão

O `revisor-pr` deu três achados N1, corrigidos num regresso ao código, sem mudar nenhuma das decisões acima:

1. **Descritores de `Permissao` sem instância.** A validação no registo só olha para os descritores com `ImplementationInstance`; uma `Permissao` registada por fábrica ou por tipo por outro código não faz falhar uma chamada válida de `AddPermissoes`, e o seu código só é conferido quando o catálogo se resolve. Teste: `AddPermissoes_PermissaoRegistadaPorFabrica_NaoLancaEJuntaNoCatalogo`.
2. **`Todas` não expõe o array interno.** Devolve uma colecção só de leitura, para um cast não deixar alterar o singleton. Teste: `Todas_NaoExpoeOArrayInterno`.
3. **Fábrica do catálogo `static`,** para não capturar nada.
4. **Catálogo já registado** (revisão do Copilot ao pull request). O `AddPermissoes` substitui qualquer `CatalogoPermissoes` já registado (`RemoveAll` e `AddSingleton`, no lugar do `TryAddSingleton` do desenho): com o `TryAdd`, um catálogo registado antes pelo host ficava sem a base e sem as permissões dos módulos, contra a decisão 3. Um catálogo registado depois continua a ganhar; o guia diz que não se faz. Teste: `AddPermissoes_CatalogoJaRegistado_SubstituiPeloDaBaseEDosModulos`.

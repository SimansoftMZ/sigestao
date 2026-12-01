# Kit de testes — Plano

Fase 2 de 6 do sub-projecto 1 ([índice](2026-12-01-dados-distro.md)); especificação: [plataforma](../especificacoes/2026-11-30-plataforma-design.md), secções 9 (kit), 10 e 13; ADR 0016. Branch `feat/kit-testes`.

## Objectivo
Criar o `Simansoft.SiGestao.Testing`, com os contentores de PostgreSQL 19 e SQL Server 2025 (Azure SQL Edge em ARM64) e o `VerificadorModelo`, e a marca `.TextoLivre()` no `Core`. O job «Compilar e testar» passa a arrancar os dois contentores, sem mudar o `ci.yml`.

**Fora:** testes de isolamento (fase 3); verificação do modelo da Comunidade (fase 5); dependência do xUnit no kit (D14).

## Critérios de aceitação
1. Os testes abaixo passam localmente com Docker e no CI; o log do CI mostra `postgres:19` e `mcr.microsoft.com/mssql/server:2025-latest`.
2. Build sem avisos nem supressões IL (comando da fase 1); `dotnet format --verify-no-changes` passa.
3. O `Testing` herda `IsAotCompatible=true`, é empacotável e não refere o xUnit: `dotnet list src/Simansoft.SiGestao.Testing package` não mostra `xunit`.
4. Só entram `Testcontainers.PostgreSql`, `Testcontainers.MsSql` e `Microsoft.EntityFrameworkCore.SqlServer` (MIT) e `Npgsql.EntityFrameworkCore.PostgreSQL` (PostgreSQL License), na última versão estável compatível com o EF Core 11 (pelo menos as da secção 14).
5. Em Windows ARM64 com Docker, `dotnet test --no-build` passa sem configuração (verificação manual do responsável). Se o Azure SQL Edge não arrancar, `dotnet test --no-build --filter-not-trait "Sgbd=SqlServer"` corre só o PostgreSQL.

## Testes a escrever
Projecto novo `tests/Simansoft.SiGestao.Testing.Tests`, que refere o `Testing`, com `[assembly: AssemblyFixture(typeof(ContentoresSgbd))]` e um `Sgbds.cs` cujas linhas de Theory (`PostgreSql`, `SqlServer`) levam o trait `Sgbd`. Antes do código, a falha é o projecto `Testing` e os símbolos em falta. Os modelos do `VerificadorModeloTests` constroem-se sem base: `SqlServerConventionSetBuilder.CreateModelBuilder()` e `FinalizeModel()`, ou um contexto por caso.

| Ficheiro | Teste | Entrada | Resultado esperado |
|---|---|---|---|
| `VerificadorModeloTests.cs` | `Verificar_ModeloConforme_ListaVazia` | `string` com `HasMaxLength`, `string` e `string?` com `.TextoLivre()`, `string` com `.TextoLivre()` dentro de um tipo complexo, `decimal` com `HasPrecision`, `EntidadeDeEmpresa` com filtro «Empresa» | lista vazia |
| | `Verificar_IdentificadorCom31Caracteres_UmaViolacao` (Theory) | 31 caracteres numa tabela, coluna, chave primária, chave alternativa, índice ou chave estrangeira | 1 violação, que cita o identificador |
| | `Verificar_DecimalSemPrecisao_UmaViolacao` (Theory) | `decimal` e `decimal?` sem `HasPrecision`; tipo próprio com um `ValueConverter` para `decimal`, sem precisão | 1 violação, que cita a propriedade |
| | `Verificar_StringSemTamanho_UmaViolacao` (Theory) | `string` sem `HasMaxLength` nem `.TextoLivre()`; `enum` sem tamanho com `HasConversion<string>()` e com `HasConversion(new EnumToStringConverter<…>())`; `string` sem tamanho dentro de um tipo complexo (`ComplexProperty`) | 1 violação, que cita a propriedade |
| | `Verificar_TextoLivreEmChaveOuIndice_UmaViolacao` (Theory) | `string` com `.TextoLivre()` num índice e numa chave alternativa | 1 violação, que cita a propriedade |
| | `Verificar_EntidadeDeEmpresaSemFiltro_UmaViolacao` | `EntidadeDeEmpresa` registada só com `Entity<T>()` | 1 violação, que cita a entidade |
| | `Verificar_ConstrucaoDeSgbd_UmaViolacao` (Theory) | `HasColumnType`, `HasDefaultValueSql`, `HasComputedColumnSql` ou `IsRowVersion` | 1 violação, que cita a propriedade |
| `ContentoresTests.cs` | `ObterAsync_SgbdDesconhecido_LancaArgumentException` | `ObterAsync("Oracle")` num `ContentoresSgbd` novo | `ArgumentException` logo na chamada, sem arrancar nenhum contentor |
| | `NovaBase_Sgbd_CriaBaseNoMotorEsperado` (Theory por SGBD) | contexto mínimo cujo construtor recebe `DbContextOptions<ContextoMinimo>`, com `Configurar(new DbContextOptionsBuilder<ContextoMinimo>(), NovaBase()).Options` e `EnsureCreatedAsync` | `CanConnectAsync` verdadeiro; `ServerVersion` começa por `19` (PostgreSQL), `17.` (SQL Server 2025) ou `15.` (Azure SQL Edge, só em ARM64) |

Tipos novos, com comentário XML:
- `Core.Dados.ModeloExtensions`: `const string FiltroEmpresa = "Empresa"`; `const string AnotacaoTextoLivre`; `TextoLivre<T>()` sobre `PropertyBuilder<T>` e sobre `ComplexTypePropertyBuilder<T>`, que põe essa anotação; genérico para aceitar `string` e `string?` sem aviso de nulabilidade, e recusa com `InvalidOperationException` um `T` que não seja `string`.
- `Testing.Contentores.ContentoresSgbd : IAsyncDisposable`: `const string PostgreSql` e `SqlServer`; `Task<ContentorSgbd> ObterAsync(string sgbd, CancellationToken)`, que valida o `sgbd` antes de tudo e arranca o contentor no primeiro pedido (um por SGBD); `DisposeAsync` espera pelos arranques em curso, pára todos os contentores criados, mesmo os que falharam ao arrancar, e junta as falhas num `AggregateException` no fim, para uma não impedir as outras.
- `Testing.Contentores.ContentorSgbd` (abstracta): `string Sgbd`; `string NovaBase()`, cadeia de ligação para uma base com nome único, que o EF cria com `EnsureCreatedAsync` ou `MigrateAsync` (sem SQL à mão); `DbContextOptionsBuilder Configurar(DbContextOptionsBuilder opcoes, string cadeiaLigacao)` e a sobrecarga `DbContextOptionsBuilder<TContext> Configurar<TContext>(DbContextOptionsBuilder<TContext> opcoes, string cadeiaLigacao)`, que mantém o tipo do contexto.
- Internos, na mesma pasta: `ContentorPostgreSql` (`postgres:19`) e `ContentorSqlServer` (`mcr.microsoft.com/mssql/server:2025-latest`; com `RuntimeInformation.OSArchitecture == Architecture.Arm64`, `mcr.microsoft.com/azure-sql-edge` e espera por ligação aceite, porque não tem `sqlcmd`; cada tentativa da espera tem `ConnectTimeout` curto e qualquer falha de ligação, excepto o cancelamento, conta como «ainda não»).
- `Testing.Dados.VerificadorModelo`: `static IReadOnlyList<string> Verificar(IModel modelo)`, uma mensagem em português por violação; lê as anotações relacionais (`RelationalAnnotationNames`). Verifica todas as chaves declaradas (primária e alternativas) e as propriedades dos tipos complexos, recursivamente, com as mesmas regras das propriedades da entidade; as regras de `decimal` e de `string` usam o tipo guardado (`GetValueConverter()?.ProviderClrType ?? GetProviderClrType() ?? ClrType`, tirando o `Nullable`), para apanhar também os conversores explícitos; uma propriedade em chave, índice ou chave estrangeira tem de ter tamanho, mesmo com `.TextoLivre()`.

## Ficheiros a tocar
- `Directory.Packages.props`: os quatro pacotes do critério 4.
- `src/Simansoft.SiGestao.Testing/` (novo): `.csproj` (refere o `Core` e os quatro pacotes), `Contentores/ContentoresSgbd.cs`, `Contentores/ContentorSgbd.cs`, `Contentores/ContentorPostgreSql.cs`, `Contentores/ContentorSqlServer.cs`, `Dados/VerificadorModelo.cs`.
- `src/Simansoft.SiGestao.Core/Dados/ModeloExtensions.cs` (novo).
- `tests/Simansoft.SiGestao.Testing.Tests/` (novo): `.csproj`, `Sgbds.cs`, `Dados/VerificadorModeloTests.cs`, `Contentores/ContentoresTests.cs` (espelham as pastas do `Testing`).
- `SiGestao.slnx`: os dois projectos.

## Riscos
- **Regressão:** os testes de integração exigem Docker (ADR 0010); os unitários não, porque os contentores só arrancam a pedido. O SQL Server (~2 GB) alonga o job; anota-se o tempo no pull request.
- **AOT:** se uma API do Testcontainers ou dos provedores estiver anotada, anota-se o membro que a chama com `[RequiresUnreferencedCode]` e `[RequiresDynamicCode]`; nunca se suprime.
- **CLS:** `TextoLivre`, `Configurar` e `Verificar` expõem tipos do EF; levam `[CLSCompliant(false)]` se houver CS3001.
- **Modelo de desenho:** o `DbContext.Model` de execução pode não ter anotações como `HasDefaultValueSql`; quem verifica passa `GetService<IDesignTimeModel>().Model`.
- **Portabilidade:** o Azure SQL Edge, descontinuado e ao nível do 2019, pode divergir; uma falha só local em ARM64 investiga-se contra o CI (critério 5). As bases criam-se sem SQL próprio de um SGBD.
- **Segurança:** as palavras-passe dos contentores são geradas pelo Testcontainers e nunca ficam em ficheiros.
- **Concorrência:** as classes de testes correm em paralelo, cada uma com a sua base; os pedidos simultâneos a `ObterAsync` partilham o mesmo arranque.
- **Paragem sem teste automático:** a paragem dos contentores que falharam ao arrancar e a junção das falhas no `DisposeAsync` não têm teste, porque exigiriam simular falhas do Docker e abrir o `ContentorSgbd` a implementações falsas só para isso. Verificam-se por revisão; um contentor que escape é apanhado pelo Ryuk do Testcontainers.

## Etapas condicionais
- **Revisão de dados:** sim; o `VerificadorModelo` codifica as regras do ADR 0004 e o guardião confirma que estão todas.
- **Documentação:** sim; `docs/guias/testes.md` (Testcontainers, Docker, PostgreSQL 19 e SQL Server 2025, ARM64 e o filtro do critério 5, kit `Testing`) e `docs/guias/convencoes.md` (`.TextoLivre()`).

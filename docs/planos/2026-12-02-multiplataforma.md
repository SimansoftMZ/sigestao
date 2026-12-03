# CI em Linux, Windows e macOS — Plano

Pull request próprio a partir da `main`; ADR 0004, 0010 e 0016 (substituído pelo 0027). Branch `ci/multiplataforma`.

## Objectivo
O `ci.yml` passa a compilar e testar numa matriz `ubuntu-latest`, `windows-latest` e `macos-latest`, com um job agregador «Compilar e testar» que só passa se os três passarem. Em Windows, os testes `Sgbd=SqlServer` correm contra o SQL Server LocalDB da imagem, por um caminho novo do kit para uma instância externa dada por variável de ambiente.

**Fora:** PostgreSQL em Windows e macOS (o 17 da imagem Windows não é a versão suportada); contentores fora do Linux; acções de terceiros; mudar a protecção da `main`; apagar as bases criadas na instância externa.

## Critérios de aceitação
1. Os testes abaixo passam localmente (com Docker) e nos três jobs da matriz; os existentes continuam verdes.
2. Build sem avisos nem supressões IL; `dotnet format --verify-no-changes` passa.
3. No CI do PR: «Compilar e testar (ubuntu-latest)», «(windows-latest)» e «(macos-latest)» verdes, e «Compilar e testar» verde; o log de Linux mostra `postgres:19` e `mssql/server:2025-latest`; o de Windows mostra o `sqllocaldb info` e testes `Sgbd=SqlServer` executados; o de macOS não arranca contentores.
4. Prova do agregador (manual, no PR, revertida antes do merge): um commit que faça falhar um teste só em macOS deixa «Compilar e testar» vermelho, não «skipped».
5. Verificação manual do responsável em Windows ARM64: com `SIGESTAO_TESTES_SQLSERVER=Server=(localdb)\MSSQLLocalDB;Integrated Security=true`, `dotnet test --no-build --filter-trait "Sgbd=SqlServer"` passa sem Docker.
6. Só o artefacto `cobertura` (de Linux) é carregado; nenhum nome de artefacto se repete.

## Testes a escrever
Em `tests/Simansoft.SiGestao.Testing.Tests/Contentores/ContentoresTests.cs`. Antes do código, o novo falha por compilação (construtor interno e constante em falta), e o alterado falha em Windows ARM64 com LocalDB (o motor não começa por `15.`).

| Teste | Entrada | Resultado esperado |
|---|---|---|
| `ObterAsync_SqlServerExterno_UsaInstanciaSemContentor` (Fact, sem trait) | `await using var c = new ContentoresSgbd("Server=instancia-externa;Integrated Security=true")`; `ObterAsync(SqlServer)`; `NovaBase()` duas vezes | a tarefa completa sem Docker (passa em macOS); `Sgbd == SqlServer`; lidas com `SqlConnectionStringBuilder`, as duas cadeias têm `DataSource == "instancia-externa"`, `IntegratedSecurity`, `InitialCatalog` a começar por `t` e diferentes entre si; `DisposeAsync` não lança |
| `NovaBase_Sgbd_CriaBaseNoMotorEsperado` (alterado) | o mesmo; a instância é externa se `Environment.GetEnvironmentVariable(ContentoresSgbd.VariavelSqlServer)` não estiver em branco (só leitura do ambiente, nunca escrita) | com SQL Server externo, só `CanConnectAsync`, sem verificar o prefixo da versão; nos outros casos, como hoje |

Tipos e membros novos ou alterados (em `Testing.Contentores`):
- `ContentoresSgbd`: `public const string VariavelSqlServer = "SIGESTAO_TESTES_SQLSERVER"`; o construtor sem parâmetros (exigido pela `AssemblyFixture`) passa a `: this(Environment.GetEnvironmentVariable(VariavelSqlServer))`; `internal ContentoresSgbd(string? sqlServerExterno)` guarda a cadeia, com `null` se estiver em branco (a variável vazia é «não definida», o que o workflow usa em Linux e macOS). `Iniciar` passa a método de instância e cria `new ContentorSqlServer(_sqlServerExterno)`. O PostgreSQL não muda.
- `ContentorSqlServer(string? cadeiaExterna)`: com cadeia externa não constrói o `MsSqlContainer` (o `Build()` do Testcontainers exige Docker); `NovaBase()` usa o mesmo `SqlConnectionStringBuilder` de hoje sobre a cadeia externa ou a do contentor; `IniciarAsync` devolve `Task.CompletedTask` e `DisposeAsync` `ValueTask.CompletedTask` (não liga nem apaga nada; a primeira falha de ligação aparece no teste que a usa).
- `Simansoft.SiGestao.Testing.csproj`: `<InternalsVisibleTo Include="Simansoft.SiGestao.Testing.Tests" />`, para o teste não mexer no ambiente do processo, que é global e partilhado pelos testes em paralelo.

Só se prova no CI do PR (sem teste automático): a matriz, os filtros, o LocalDB, o agregador (critérios 3, 4 e 6) e a variável vazia em Linux (se contasse como externa, os testes de SQL Server de Linux falhavam).

## Ficheiros a tocar
- `.github/workflows/ci.yml`: job `compilar-e-testar-so`, nome `Compilar e testar (${{ matrix.so }})`, `strategy.fail-fast: false`, `matrix.include` com `so` e `filtro`: Linux `''`; Windows `--filter-not-trait Sgbd=PostgreSql`; macOS `--filter-not-trait Sgbd=PostgreSql --filter-not-trait Sgbd=SqlServer`. Passos: checkout, setup-dotnet, restaurar, compilar; «Verificar formatação» com `if: runner.os == 'Linux'`; «Arrancar LocalDB» com `if: runner.os == 'Windows'`: `sqllocaldb start MSSQLLocalDB` e `sqllocaldb info MSSQLLocalDB`; «Testar» com o comando de hoje mais `${{ matrix.filtro }}` e `env: SIGESTAO_TESTES_SQLSERVER: ${{ runner.os == 'Windows' && 'Server=(localdb)\MSSQLLocalDB;Integrated Security=true' || '' }}`; «Guardar cobertura» com `if: always() && runner.os == 'Linux'` e o nome `cobertura`. Job `compilar-e-testar`, nome `Compilar e testar`, `runs-on: ubuntu-latest`, `needs: compilar-e-testar-so`, `if: always()`, um passo que faz `exit 1` se `needs.compilar-e-testar-so.result != 'success'` (falhado, cancelado ou saltado). Sem `always()` o agregador ficaria «skipped», que a protecção conta como verde.
- `src/Simansoft.SiGestao.Testing/Contentores/ContentoresSgbd.cs` e `ContentorSqlServer.cs`; `Simansoft.SiGestao.Testing.csproj`.
- `tests/Simansoft.SiGestao.Testing.Tests/Contentores/ContentoresTests.cs`.
- Documentador: `docs/adr/0027-ci-multiplataforma.md` (novo, «Substitui: ADR `0016-integracao-no-ci.md`»; mantém as decisões do 0016 sobre versões suportadas, Testcontainers em Linux, Azure SQL Edge em ARM64 e evidência pendente; acrescenta matriz, agregador, LocalDB só como prova da ligação nativa e a variável do kit); `docs/adr/0016-integracao-no-ci.md` (Estado: «substituído por ADR 0027»); `docs/guias/testes.md` (matriz do CI, secção «Instância externa de SQL Server» com a variável, o exemplo LocalDB e as bases que ficam, ligação ao 0027); `docs/planos/2026-12-01-dados-distro.md` e `2026-12-01-distro-comunidade.md` (a evidência passa para o ADR 0027). A especificação e os planos já executados ficam como registo histórico.

## Riscos
- **Regressão:** em Linux nada muda além do agregador; o nome do check obrigatório mantém-se. O MTP falha com zero testes, logo um filtro errado não passa em silêncio.
- **Portabilidade:** o motor do LocalDB é o do Visual Studio (pode ser 16.x, não o SQL Server 2025); prova a ligação pela `Microsoft.Data.SqlClient.SNI.dll`, não a versão. A referência para o SQL Server continua a ser o contentor de Linux. Os testes não usam SQL próprio de um SGBD.
- **Concorrência:** muitos `EnsureCreated` em paralelo no LocalDB podem esgotar o `ConnectTimeout`; o arranque explícito da instância evita a espera do primeiro pedido. Se houver timeouts, limita-se o paralelismo só no passo de Windows.
- **Segurança:** a cadeia do CI usa autenticação integrada, sem palavra-passe; a variável nunca leva segredos versionados. O kit força `TrustServerCertificate=true` também na instância externa (é kit de testes; documenta-se).
- **Bases que ficam:** a instância externa acumula uma base por teste; no runner é descartável, localmente limpa-se à mão.
- **Tempo e custo:** os runners Windows e macOS são mais lentos; o agregador espera pelo mais lento. **AOT:** só `Environment.GetEnvironmentVariable`; sem reflexão.

## Etapas condicionais
- **Revisão de dados:** não; não toca em modelo EF Core nem em migrações (só na cadeia de ligação do kit).
- **Documentação:** sim; ADR 0027 e marca no 0016 (contrariar «Não há matriz de jobs» exige substituí-lo), guia de testes e planos pendentes que citam o 0016.

## Desvios

Registados depois da aprovação, sem reescrever o plano acima.

1. **Runner de macOS.** Usa-se `macos-26-intel` (macOS 26, x64) em vez de `macos-latest`, por decisão do responsável (2026-12-02): o `macos-latest` é arm64 e não arrancou em três tentativas, por falta de capacidade nos runners macOS arm64. Volta-se ao `macos-latest` quando a capacidade normalizar. Ver ADR 0027.
2. **Critério 5 (ARM64).** A verificação manual em Windows ARM64 não se faz: o .NET arm64 não liga ao LocalDB (erro 56, falta o `SQLUserInstance.dll` para arm64). O job de Windows do CI (x64, com LocalDB) cobre a ligação pela DLL nativa; em ARM64 usa-se o Docker, como indica o guia de testes.
3. **Motor do LocalDB.** O risco «Portabilidade» dizia que o motor do LocalDB «pode ser 16.x». Na imagem `windows-latest` é o 17.0.4025.3, o motor do SQL Server 2025; a versão continua a vir da imagem do runner, e a referência para o SQL Server é o contentor de Linux. Ver ADR 0027.

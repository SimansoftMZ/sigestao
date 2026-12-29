# ADR 0027 — CI em Linux, Windows e macOS

- **Estado:** aceite
- **Data:** 2026-12-02
- **Substitui:** ADR `0016-integracao-no-ci.md`
- **Alterado por:** ADR `0028-sgbd-e-azure.md` (SGBD suportados, Azure SQL Edge substituído em ARM64 e linha `azure` da matriz)

## Contexto

O ADR 0016 pôs os testes de integração no job «Compilar e testar», contra o PostgreSQL 19 e o SQL Server 2025 em contentores Testcontainers, sem matriz de jobs. Esse job corre só em Linux, por isso o código não era testado em Windows nem em macOS, e o `Microsoft.Data.SqlClient` só era provado no Linux, onde usa a implementação gerida do SNI. A `Microsoft.Data.SqlClient.SNI.dll` é uma dependência nativa só de Windows, e nenhuma execução do CI ligava ao SQL Server por essa via. O check obrigatório da `main` chama-se «Compilar e testar» e não pode mudar de nome sem alterar a protecção da `main`.

Restam duas forças. Os runners Windows têm o SQL Server LocalDB da imagem, que prova a ligação pela DLL nativa de Windows sem custo de instalação. A versão do motor vem da imagem do runner e o repositório não a controla: na primeira execução era a do motor 17.0, o mesmo do SQL Server 2025, mas isso pode mudar com a imagem. Instalar o SQL Server 2025 Express no runner levaria de 5 a 10 minutos por execução e uma descarga externa. O PostgreSQL 17 da imagem Windows não é a versão suportada, por isso o PostgreSQL não corre fora do Linux.

## Decisão

- **Matriz de três sistemas.** O job `compilar-e-testar-so` corre em `ubuntu-latest`, `windows-latest` e `macos-26-intel`, com o nome «Compilar e testar (`<sistema>`)». Com `fail-fast: false`, cada sistema corre até ao fim. O ADR 0028 acrescenta a linha `azure`, que corre em `ubuntu-latest` contra o contentor do Azure SQL Database e o PostgreSQL 18.
- **Runner de macOS: `macos-26-intel` (macOS 26, x64), não `macos-latest`.** O `macos-latest` é arm64 e não arrancou em três tentativas: o GitHub cancelou o job ao fim de 15 minutos na fila («The job was not acquired by Runner of type hosted even after multiple attempts», com aviso de restrições de capacidade nos runners macOS arm64). O `macos-26-intel` arrancou em segundos. Decisão do responsável, 2026-12-02. Volta-se ao `macos-latest` quando a capacidade normalizar; até lá, o macOS em arm64 fica sem prova no CI.
- **Alcance por sistema** (`matrix.filtro`):
  - **Linux:** tudo, com Testcontainers, nas imagens do ADR 0028 (`postgres:19` e `mcr.microsoft.com/mssql/server:2025-latest`; em ARM64, o contentor do Azure SQL Database). É a referência para o SQL Server.
  - **Windows:** sem os testes `Sgbd=PostgreSql`. Os `Sgbd=SqlServer` correm contra o SQL Server LocalDB da imagem (`Server=(localdb)\MSSQLLocalDB;Integrated Security=true`), por uma variável de ambiente, sem contentores. O passo «Arrancar LocalDB» faz `sqllocaldb start MSSQLLocalDB` e `sqllocaldb info MSSQLLocalDB`.
  - **macOS:** sem os testes `Sgbd=PostgreSql` nem `Sgbd=SqlServer`. Não arranca contentores.
- **O LocalDB é só prova da ligação nativa.** Em Windows prova-se que o `Microsoft.Data.SqlClient` liga pela sua DLL nativa de Windows. A versão do motor do LocalDB vem da imagem do runner e o repositório não a fixa. Na primeira execução era a do motor 17.0, o mesmo do SQL Server 2025, mas a referência para o SQL Server continua a ser o contentor de Linux, porque o LocalDB não é fixado pelo repositório.
- **Instância externa de SQL Server.** O kit de testes (`Simansoft.SiGestao.Testing`) lê a variável `SIGESTAO_TESTES_SQLSERVER` (constante `ContentoresSgbd.VariavelSqlServer`). Se estiver preenchida, o `ContentorSqlServer` não constrói o contentor: a `NovaBase()` usa a cadeia externa e `IniciarAsync` e `DisposeAsync` não ligam nem apagam nada. Em branco é o mesmo que não definida, e Linux e macOS deixam-na vazia.
- **Exceção ao ADR 0010.** O ADR 0010 mantém-se: os testes de integração usam SGBD real, não SQLite nem provedor em memória. A instância externa é uma excepção registada aqui, porque continua a ser um SGBD real, mas não é um contentor Docker. O ADR 0010 não é substituído.
- **Bases na instância externa.** Cada teste cria uma base com nome único na instância externa, e essas bases não são apagadas. No runner a instância é descartável; localmente limpa-se à mão. **Nota (2026-12-29):** o `Core.Tests` passou a apagar as suas bases de SQL Server no fim de cada teste, menos as partilhadas (ver o [guia de testes](../guias/testes.md#integração-com-testcontainers)); a decisão do kit mantém-se.
- **TrustServerCertificate.** O kit força `TrustServerCertificate=true` também na instância externa. É código de testes, não de produção.
- **Agregador.** O job `compilar-e-testar` (nome «Compilar e testar», em `ubuntu-latest`) depende dos três, corre com `if: always()` e faz `exit 1` se o resultado de qualquer um não for `success`. Sem `always()`, um sistema falhado ou cancelado deixava o agregador «skipped», que a protecção conta como verde.
- **Check obrigatório.** Continua a ser «Compilar e testar». A protecção da `main` não muda: é o agregador que passa ou falha, e os três checks por sistema não são obrigatórios.
- **Só funcionalidades do GitHub Actions.** Os workflows usam acções do próprio GitHub (`actions/checkout`, `actions/setup-dotnet`, `actions/upload-artifact`). Não entram acções de terceiros.
- **Cobertura.** Só o artefacto `cobertura` de Linux é carregado, com nome único.
- **Formatação.** `dotnet format --verify-no-changes` corre só em Linux; não depende do sistema, por isso não se repete nos outros.

Mantêm-se as decisões do 0016 que não mudam:

- Só são suportadas as versões que o CI testa. Quais são está no ADR 0028, que altera este ponto. As anteriores, incluindo o SQL Server 2022, não são suportadas.
- Quando sai uma versão estável nova de um SGBD, actualiza-se a imagem no kit, como manda o ADR 0028.
- Em ARM64, o kit troca o SQL Server pelo contentor do Azure SQL Database, fixo por digest (ADR 0028). A referência para o SQL Server é o CI Linux.
- A verificação pendente desde os ADR 0004 (substituído pelo 0028) e 0007 (aplicação das migrações da distro Comunidade no SQL Server 2025 e no PostgreSQL 19) faz-se no CI Linux.

## Alternativas consideradas

- **Só a matriz de sistemas, sem LocalDB:** rejeitada; o SqlClient ficava sem prova na DLL nativa de Windows.
- **Instalar o SQL Server 2025 Express no runner Windows:** rejeitada; 5 a 10 minutos por execução e uma descarga externa.
- **Só Linux como check obrigatório:** rejeitada; Windows e macOS deixavam de bloquear o merge.
- **Manter `macos-latest`:** rejeitada; o runner arm64 não arrancou e nenhum pull request passava.
- **Tirar o macOS do agregador:** rejeitada; o macOS deixava de bloquear o merge.
- **Três checks obrigatórios:** rejeitada; obriga a alterar a protecção da `main` por cada sistema.
- **PostgreSQL em Windows e macOS:** fora deste alcance; a imagem Windows tem o PostgreSQL 17, que não é a versão suportada.
- **Acções de terceiros:** fora deste alcance; só se usam funcionalidades de origem do GitHub Actions.

## Consequências

- Os três sistemas são testados em cada pull request, e o agregador espera pelo mais lento. Os runners Windows e macOS são mais lentos; o limite de 10 minutos do ADR 0016 mantém-se como gatilho de reavaliação do tempo do job.
- O código de Linux não muda, além do agregador; o nome do check obrigatório mantém-se.
- Um filtro errado não passa em silêncio: o Microsoft.Testing.Platform falha com zero testes.
- Localmente, um programador em Windows corre os testes `Sgbd=SqlServer` contra o LocalDB com a variável de ambiente, sem Docker, e um em macOS corre os testes sem trait `Sgbd`.
- **Windows ARM64.** O .NET arm64 não liga ao LocalDB (erro 56: falta o `SQLUserInstance.dll` para arm64). Num Windows ARM64, os testes de SQL Server usam o Docker, com o contentor do Azure SQL Database (ADR 0028), que substitui o Azure SQL Edge.
- **Evidência da primeira execução** (execução 46908258945 do PR #33, 2026-12-02):
  - `ubuntu-latest` (imagem ubuntu-26.04): 197 testes, 0 falhados; 53 s de testes; job em 1 min 26 s. Contentores `postgres:19` e `mcr.microsoft.com/mssql/server:2025-latest`.
  - `windows-latest` (imagem windows-2025-vs2026 20261123.321.1): `sqllocaldb info MSSQLLocalDB` mostra a versão 17.0.4025.3 (motor 17.0). 137 testes (todos menos os 60 de PostgreSQL), 0 falhados; 36 s de testes; job em 1 min 44 s. Os testes `Sgbd=SqlServer` correram contra o LocalDB.
  - `macos-26-intel` (imagem macos-26 20260824.0517.1, x64), execução 46916693896: 77 testes do repositório passaram em 44 s; job em 3 min 10 s; sem contentores.
- **Prova do agregador (feita).** Na execução 46916693896, um teste temporário falhou só em macOS: o job de macOS ficou falhado e «Compilar e testar» ficou vermelho, não «skipped». Na execução 46909720570, o job de macOS foi cancelado pelo GitHub por falta de runner e o agregador também ficou vermelho. O teste temporário foi retirado.
- **Risco conhecido em Linux.** Na execução 46909720570, na primeira tentativa, o contentor `mcr.microsoft.com/mssql/server:2025-latest` de um dos dois projectos de testes teve um erro fatal ao arrancar (o `sqlservr` saiu com código 1); o outro contentor do mesmo job arrancou bem, e a segunda tentativa, sem alterações, passou. É a única falha em cerca de 60 execuções do CI. A causa não está apurada. Repetiu-se no PR #31 (execução 46898285676, primeira tentativa), já com três projectos de testes. Os três contentores SQL Server arrancaram em menos de 2 s, e um deles terminou ao iniciar com «This program has encountered a fatal error» e «Last errno 11: Resource temporarily unavailable». A segunda tentativa, sem alterações, passou. Repetiu-se uma terceira vez no PR #38, que só alterava o `ROADMAP.md` (execução 47122967066, primeira tentativa), com o mesmo errno 11 e cinco testes `Sgbd=SqlServer` do `Comunidade.Tests` falhados. **Mitigação (2026-12-03):** nas linhas Linux (`ubuntu-latest` e `azure`), o passo «Testar» corre com `--max-parallel-test-modules 1`, por isso só arranca um contentor SQL Server de cada vez. O Windows e o macOS mantêm o paralelismo. Se a falha voltar com um só contentor, a causa não é o arranque simultâneo e reavalia-se.
- **Evidência das migrações da distro Comunidade** (PR #31, commit `f21020a`, execução 46898285676, segunda tentativa, 2026-12-02, job Linux antes da matriz). Fecha a pendência dos ADR 0004 (substituído pelo 0028) e 0007:
  - Runner ubuntu-26.04 (imagem 20261129.15.1), 4 processadores, 15,61 GB; Docker 29.4.2. Contentores `postgres:19`, `mcr.microsoft.com/mssql/server:2025-latest` e `testcontainers/ryuk:0.14.0`.
  - O `migrar` aplicou a `Inicial` nos dois SGBD: `20261202130922_Inicial` no PostgreSQL e `20261202130954_Inicial` no SQL Server, com o `ProductVersion` 11.0.0 (EF Core 11.0.0, Npgsql.EntityFrameworkCore.PostgreSQL 11.0.0). O `ContentoresTests.NovaBase_Sgbd_CriaBaseNoMotorEsperado` passou, o que indica PostgreSQL 19 e SQL Server 17.x (SQL Server 2025) em x64; o log não imprime a versão exacta.
  - 207 testes em 60 s; job em 1 min 57 s.
  - A versão do LocalDB pode mudar com a imagem do runner; regista-se a cada evidência nova.
- **Bases que ficam.** A instância externa acumula uma base por teste. É aceitável no runner, que é descartável; localmente limpa-se à mão. **Nota (2026-12-29):** o `Core.Tests` passou a apagar as suas bases de SQL Server no fim de cada teste, menos as partilhadas (ver o [guia de testes](../guias/testes.md#integração-com-testcontainers)); a decisão do kit mantém-se.
- **Concorrência no LocalDB.** Muitas criações de base em paralelo podem esgotar o `ConnectTimeout`. O arranque explícito da instância evita a espera do primeiro pedido. Se houver timeouts, limita-se o paralelismo só no passo de Windows.

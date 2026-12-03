# ADR 0028 — SGBD por níveis e serviços geridos do Azure

- **Estado:** aceite
- **Data:** 2026-12-02
- **Substitui:** ADR `0004-sgbd.md`

## Contexto

O ADR 0004 pôs no Nível 1 o PostgreSQL 19 e o SQL Server 2025, testados em contentores em cada pull request, e deu o Azure SQL Edge como substituto do SQL Server em ARM64. Em 2026-12-02 o responsável decidiu que o Azure SQL Database e o Azure Database for PostgreSQL são alvos suportados. Três factos mudam o quadro:

- a imagem `mcr.microsoft.com/mssql/azure-sql-db-server` puxa-se sem credenciais e tem as arquitecturas `linux/arm64` e `linux/amd64`, ambas nativas;
- o Azure SQL Edge (motor 15.0, ao nível do SQL Server 2019) está descontinuado pela Microsoft;
- o Azure Database for PostgreSQL tem o 18 em disponibilidade geral; o 19 está em pré-visualização, só na região East Asia.

O ADR 0027 põe a matriz de sistemas e o Azure SQL Edge em ARM64; este ADR altera esses pontos. O plano que implementa a decisão é `docs/planos/2026-12-02-azure.md`.

Forças: suportar os serviços que os clientes usam no Azure; manter o modelo portável entre SGBD; não tornar um check obrigatório dependente de uma pré-visualização sem o registar.

## Decisão

**Níveis.**

- **Nível 1, testado em cada pull request:**
  - PostgreSQL 19 (`postgres:19`) e PostgreSQL 18 (`postgres:18`);
  - SQL Server 2025 (`mcr.microsoft.com/mssql/server:2025-latest`);
  - Azure SQL Database, no contentor `mcr.microsoft.com/mssql/azure-sql-db-server`, fixo por digest;
  - Azure Database for PostgreSQL, testado com `postgres:18`, a versão que o serviço tem em disponibilidade geral.
- **Nível 2:** MySQL e Oracle, como no ADR 0004.

**O que «suportado» quer dizer para o Azure.** Cada pull request testa o código contra o motor do Azure SQL Database em contentor (pré-visualização) e contra `postgres:18`. Isto não substitui a validação num Azure real antes de pôr um cliente em produção. As migrações contra o Azure SQL Database ainda não foram medidas, e a `main` ainda não as tem.

**Regras de portabilidade.** Mantêm-se as do ADR 0004, sem alteração:

- todas as `string` têm `HasMaxLength`, excepto texto livre que não é chave, não entra em índice e não é pesquisado;
- todos os `decimal` têm `HasPrecision`;
- `DateTime` sempre em UTC, com `Kind` UTC;
- identificadores com 30 caracteres ou menos;
- sem tipos de coluna, funções ou SQL específicos de um SGBD;
- controlo de concorrência por coluna de versão gerida pela aplicação, não por `rowversion`;
- não depender da distinção entre string vazia e nulo (o Oracle não a faz).

**ARM64.** Em Windows ARM64 o kit troca o Azure SQL Edge pelo contentor do Azure SQL Database, sem configuração. O contentor tem arm64 nativo e é o motor que o serviço usa; o Azure SQL Edge está descontinuado e é de 2019.

**Criação de bases no Azure SQL Database.** Quando é o kit a arrancar o contentor, `NovaBase()` cria a própria base, uma de cada vez, com um trinco e ADO.NET: `CREATE DATABASE` numa ligação à `master` (tempo limite de 120 s), seguido de uma ligação de confirmação à base nova (até 10 tentativas, com 500 ms entre elas). Só então a base é devolvida ao teste, que cria as tabelas com `EnsureCreatedAsync`. Motivos:

- o motor falha `CREATE DATABASE` quando há criações em simultâneo logo depois de arrancar, e não só na primeira (ver Evidência);
- `EnsureCreatedAsync` num `DbContext` criado dentro do kit dava os avisos IL2026 e IL3050, que o AGENTS.md proíbe suprimir.

Com uma instância externa (`SIGESTAO_TESTES_SQLSERVER`) nada muda: o kit não contacta o motor em `NovaBase()`. Quem apontar a variável a um motor do Azure SQL Database acabado de arrancar pode ver o erro 42019 nas primeiras criações.

**Imagens.** O Azure SQL Database só tem a etiqueta `latest`. A imagem fixa-se por digest, `mcr.microsoft.com/mssql/azure-sql-db-server@sha256:2d19877a3d2e3fa1bc189a047513649490dde56e01072c41975c8522f1ae5601` (medido em 2026-12-02). A actualização é manual e faz-se em três sítios que fixam o digest: o kit (`ImagemSqlServerPorOmissao`), a linha `azure` do `ci.yml` e o teste que confirma o valor. Não há actualização automática.

**Variáveis de imagem.** `SIGESTAO_TESTES_IMAGEM_POSTGRESQL` (em branco: `postgres:19`) e `SIGESTAO_TESTES_IMAGEM_SQLSERVER` (em branco: a imagem da arquitectura). A instância externa tem precedência sobre a imagem.

**Licença da imagem.** O texto da licença do contentor (`container/LICENSE`, alvo de `aka.ms/azuresqldb-container-license`) diz que o software é licenciado como parte da subscrição dos serviços Azure e que sem subscrição activa não pode ser usado. A FAQ do mesmo repositório diz «No Azure subscription or credit card needed». As duas não coincidem. O responsável decidiu avançar em 2026-12-02. Quem não quiser usar a imagem corre com `--filter-not-trait "Sgbd=SqlServer"` ou com a instância externa. As imagens de SGBD são ferramentas de teste, não dependências no sentido do ADR 0017: não entram no código distribuído nem nos pacotes.

**Pré-visualização num check obrigatório.** A linha `azure` faz parte da matriz e o agregador «Compilar e testar» depende dela. Se a imagem mudar de licença, sair do MCR ou mudar de comportamento, a linha fica vermelha e o agregador com ela. O digest evita mudanças silenciosas. Se o MCR deixar de servir o digest, a linha falha até um pull request actualizar o digest, que é o caminho para resolver.

## Alternativas consideradas

- **Só a troca em ARM64, sem a linha `azure` no CI:** rejeitada; o motor do Azure não seria testado em nenhum pull request, e o suporte ao Azure não teria prova no CI.
- **Nada por agora:** rejeitada; o responsável pediu o suporte em 2026-12-02.
- **Contentor de serviço no workflow, com `SIGESTAO_TESTES_SQLSERVER` apontada a ele:** rejeitada; o CI não exercitaria o caminho que as máquinas ARM64 usam, em que o kit arranca o contentor e cria as bases.

## Consequências

- O job da linha `azure` corre em paralelo com os outros; demorou 2 min 10 s na primeira corrida, contra 1 min 28 s da linha `ubuntu-latest` (ver Evidência). O contentor do Azure SQL Database precisa de 2 GB de memória no mínimo; a documentação recomenda 4 GB e 2 CPU.
- O Azure SQL Database não aceita `USE` (Msg 40508) nem `BACKUP`/`RESTORE` (Msg 40510). O modelo e os testes não os usam.
- O Azure Database for PostgreSQL não dá superutilizador (o administrador é membro de `azure_pg_admin`) e só permite a lista de extensões do serviço. O modelo não usa extensões.
- **Risco observado, causa não determinada.** Em 2026-12-02, na sétima corrida a frio consecutiva da suite em cerca de dez minutos (cerca de 17 arranques do contentor do Azure SQL Database em hora e meia), o Docker Desktop 4.101.0 e o WSL da máquina ARM64 deixaram de responder, e só voltaram com `wsl --shutdown`. A causa não foi determinada. As cinco corridas seguintes, com 20 s de pausa entre elas, correram sem problema.
- Reavalia-se este ADR quando: o Azure SQL Database sair da pré-visualização ou a imagem mudar de licença; o PostgreSQL 19 tiver disponibilidade geral no Azure Database for PostgreSQL (a linha `azure` passa a testá-lo); as migrações forem medidas contra o Azure SQL Database.

## Evidência

### Herdada do ADR 0004 (2026-11-27 e 2026-11-28)

Teste exploratório com um modelo mínimo (entidade `Factura`) e um projecto de migrações por provedor, partilhando o mesmo modelo. Máquina Windows 11 em ARM64, Docker `linux/arm64` 29.9.3. EF Core 11.0.0, Npgsql 11.0.0, `Microsoft.EntityFrameworkCore.SqlServer` 11.0.0.

| Propriedade | PostgreSQL 17 | SQL Server |
|---|---|---|
| `Guid Id` (chave primária) | `uuid NOT NULL` | `uniqueidentifier NOT NULL` |
| `int Numero` | `integer NOT NULL` | `int NOT NULL` |
| `required string NomeCliente`, `HasMaxLength(200)` | `character varying(200) NOT NULL` | `nvarchar(200) NOT NULL` |
| `string? Observacoes`, sem tamanho | `text` (nulo) | `nvarchar(max) NULL` |
| `decimal Total`, `HasPrecision(18, 2)` | `numeric(18,2) NOT NULL` | `decimal(18,2) NOT NULL` |
| `DateTime EmitidaEm` | `timestamp with time zone NOT NULL` | `datetime2 NOT NULL` |
| `bool Anulada` | `boolean NOT NULL` | `bit NOT NULL` |
| Índice único `(EmpresaId, Numero)` | `CREATE UNIQUE INDEX "IX_Facturas_EmpresaId_Numero" ...` | `CREATE UNIQUE INDEX [IX_Facturas_EmpresaId_Numero] ...` |

- Nomes de tabela, coluna, chave e índice iguais nos dois SGBD; diferem só as aspas. Os scripts não são intercambiáveis: o PostgreSQL envolve o histórico num bloco `DO` e o SQL Server usa `IF OBJECT_ID(...) IS NULL` e `GO`.
- Nulabilidade igual: `NOT NULL` por omissão, excepto `Observacoes`.
- O modelo não precisou de `HasColumnType` nem de código por provedor. Não houve avisos do EF Core ao gerar as migrações.
- Aplicação: `dotnet ef database update` aplicou a migração no PostgreSQL 17 e, noutra execução, no Azure SQL Edge 15.0.2000.1574 (ARM64). No Azure SQL Edge, os tipos lidos de `INFORMATION_SCHEMA.COLUMNS` eram os da tabela, e o índice único rejeitou um duplicado.
- SQL Server 2022: não verificado. A imagem só existe para amd64 e não arranca por emulação em ARM64. A aplicação no SQL Server 2025 fica para o CI (ADR 0027).
- Regras não verificadas por essa prova: identificadores com 30 caracteres ou menos, string vazia contra nulo, concorrência por coluna de versão, e todo o Nível 2.

### Medições de 2026-12-02

**Azure SQL Database** (código de `origin/ci/multiplataforma`, Windows ARM64, contentor do responsável criado a partir de `latest`, que era o digest acima, `dotnet test --no-build --filter-trait "Sgbd=SqlServer"`, com `SIGESTAO_TESTES_SQLSERVER` apontada ao contentor):

| Corrida | Como | Resultado |
|---|---|---|
| 1 | Paralela, 80 s depois de `docker start` | 57 em 60. As 3 falhas: `CREATE DATABASE operation failed. Internal service error.` |
| 2 | Paralela | 60 em 60, 44 s |
| 3 | Em série (`--max-parallel-test-modules 1 --parallel none`) | 60 em 60, 2 min 34 s |

- As 3 falhas da corrida 1 deram-se no mesmo instante, nas primeiras criações de base depois do arranque.
- Causa, reproduzida 2 em 2: num motor acabado de arrancar, a primeira criação de base não pode concorrer com outras. Depois de uma criação concluída, as criações em simultâneo funcionam. Com uma criação sozinha antes das outras, a correcção resultou 2 em 2.
- Com o kit a arrancar o contentor e só uma criação de aquecimento no arranque (primeira versão), 10 corridas a frio da suite completa (201 testes): 9 sem falhas e 1 com uma falha `CREATE DATABASE operation failed. Please retry.` numa criação concorrente.
- Criação em série, numa versão intermédia que ainda sondava o motor: 6 corridas a frio da suite completa, zero falhas de SQL. Em cada uma passaram 200 dos 201 testes; a falha era de um teste da instância externa, causada por essa sondagem, que saiu do código.
- Versão final (a descrita na Decisão), suite completa a frio em Windows ARM64, com 20 s de pausa entre corridas: 3 corridas sem variáveis e 2 com `SIGESTAO_TESTES_IMAGEM_POSTGRESQL=postgres:18` (a combinação da linha `azure`). As 5 passaram 201 em 201, entre 1 min 32 s e 1 min 56 s, sem nenhum erro de criação de base. Os registos destas corridas não nomeiam as imagens arrancadas (o Testcontainers só as nomeia quando as puxa).
- CI do pull request #34 (commit `45f9717`, runners amd64): a linha `azure` puxou `postgres:18` e `mcr.microsoft.com/mssql/azure-sql-db-server@sha256:2d19877a…5601` e passou 201 em 201, em 2 min 10 s; a linha `ubuntu-latest` puxou `postgres:19` e `mcr.microsoft.com/mssql/server:2025-latest` e passou 201 em 201, em 1 min 28 s. O agregador «Compilar e testar» ficou verde.
- Migrações contra o Azure SQL Database: não medidas.

**PostgreSQL 18** (Windows ARM64, motor 18.7, `--filter-trait "Sgbd=PostgreSql"`, kit apontado temporariamente a `postgres:18`): os 59 testes do `Simansoft.SiGestao.Core.Tests` passaram. Em `Simansoft.SiGestao.Testing.Tests`, a única falha foi a asserção da versão «19», que a alteração corrige. Os 60 testes `Sgbd=SqlServer` também passaram no motor do Azure SQL Database, numa das corridas acima.

**Imagens do Azure** (`mcr.microsoft.com`, 2026-12-02): pull anónimo permitido; etiquetas só `latest`; Azure SQL Database em pré-visualização; o repositório do contentor diz que o CI é um cenário principal, que a imagem exige `ACCEPT_EULA=Y` e que não inclui auditoria, `BACKUP`/`RESTORE`, CDC, Change Event Streaming, Global Query, enclaves nem Key Vault; a pesquisa em texto integral e o PolyBase só existem em x64. O repositório diz que o contentor é para desenho, desenvolvimento e testes, e proíbe a produção.

**Azure Database for PostgreSQL** (Microsoft Learn, 2026-12-02): versões 18 (GA, 18.6), 17, 16, 15 e 14; o 19 está em pré-visualização, só na região East Asia, desde 2026-11-19. Não há imagem «Azure» para correr localmente; testa-se com `postgres:<versão>`.

## Referências

- ADR 0004 (substituído), ADR 0027 (alterado por este), ADR 0017 (dependências e licenças), ADR 0010 (testes com SGBD real).

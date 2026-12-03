# ADR 0016 — Testes de integração no CI

- **Estado:** substituído por ADR 0027
- **Data:** 2026-11-30

## Contexto

O ADR `0004-sgbd.md` põe o PostgreSQL e o SQL Server no Nível 1, testados em cada pull request na última versão estável de cada um: hoje o PostgreSQL 19 e o SQL Server 2025. A aplicação das migrações no SQL Server ficou por verificar, porque a imagem não arranca em ARM64 (ADR 0004 e `0007-migracoes.md`). O check obrigatório da `main` chama-se «Compilar e testar».

## Decisão

- Só são suportadas as versões que o CI testa, as do ADR 0004. As anteriores, incluindo o SQL Server 2022, não são suportadas.
- Os testes de integração correm dentro do job «Compilar e testar», contra os dois SGBD, com Testcontainers (`postgres:19` e `mcr.microsoft.com/mssql/server:2025-latest`). Não há matriz de jobs e as definições do repositório ficam como estão.
- A verificação pendente desde os ADR 0004 e 0007 faz-se com a aplicação das migrações da distro Comunidade em cada pull request, no SQL Server 2025 e no PostgreSQL 19; confirma também a compatibilidade do Npgsql 11 com o PostgreSQL 19.
- Em ARM64, o kit de testes troca sozinho o SQL Server pelo Azure SQL Edge (`mcr.microsoft.com/azure-sql-edge`). A referência para o SQL Server é o CI.
- Quando sai uma versão estável nova de um SGBD, actualiza-se a imagem no kit de testes, como manda o ADR 0004.

## Alternativas consideradas

- **Suportar também a versão mínima de cada SGBD (PostgreSQL 17 e SQL Server 2022):** rejeitada; o responsável prefere suportar só as versões mais recentes.
- **Testar a versão mínima e a mais recente de cada:** rejeitada; quase duplica o tempo e a memória do job.
- **Um job por SGBD:** rejeitada; muda os nomes dos checks e obriga a alterar a protecção da `main`.
- **Um SGBD em cada pull request e o outro só num workflow nocturno:** rejeitada; contraria o ADR 0004.

## Consequências

- Clientes com SQL Server 2022 ou PostgreSQL anterior ao 19 não são suportados.
- O job «Compilar e testar» fica mais lento, sobretudo pelo SQL Server (~2 GB de memória). Se passar dos 10 minutos, reavalia-se a decisão do job único.
- Localmente em ARM64, o Azure SQL Edge (motor 15.0, nível do SQL Server 2019, descontinuado) pode divergir do SQL Server 2025.
- A evidência do CI (versões dos motores e do EF Core, tempo do job) acrescenta-se a este ADR na implementação do sub-projecto «Dados e distro».

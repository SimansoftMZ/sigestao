# ADR 0016 — Versões de SGBD e integração no CI

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O ADR `0004-sgbd.md` põe o PostgreSQL e o SQL Server no Nível 1, testados em cada pull request, sem fixar versões. A aplicação das migrações no SQL Server ficou por verificar, porque a imagem não arranca em ARM64 (ADR 0004 e `0007-migracoes.md`). O check obrigatório da `main` chama-se «Compilar e testar».

## Decisão

- O Nível 1 suporta **PostgreSQL 19** e **SQL Server 2025**. As versões anteriores, incluindo o SQL Server 2022, não são suportadas.
- Os testes de integração correm dentro do job «Compilar e testar», contra os dois SGBD, com Testcontainers (`postgres:19` e `mcr.microsoft.com/mssql/server:2025-latest`). Não há matriz de jobs e as definições do repositório ficam como estão.
- A verificação pendente desde os ADR 0004 e 0007 passa a fazer-se no SQL Server 2025, com a aplicação das migrações da distro Comunidade em cada pull request.
- Em ARM64, o kit de testes troca sozinho o SQL Server pelo Azure SQL Edge (`mcr.microsoft.com/azure-sql-edge`). A referência para o SQL Server é o CI.
- Mudar uma versão suportada exige um ADR novo que substitua este.

## Alternativas consideradas

- **Versão mínima de cada SGBD (PostgreSQL 17 e SQL Server 2022):** rejeitada; o responsável prefere suportar só as versões mais recentes.
- **Versão mínima e mais recente de cada:** rejeitada; quase duplica o tempo e a memória do job.
- **Um job por SGBD:** rejeitada; muda os nomes dos checks e obriga a alterar a protecção da `main`.
- **Um SGBD em cada pull request e o outro só num workflow nocturno:** rejeitada; contraria o ADR 0004.

## Consequências

- Clientes com SQL Server 2022 ou PostgreSQL anterior ao 19 não são suportados.
- O job «Compilar e testar» fica mais lento, sobretudo pelo SQL Server (~2 GB de memória). Se passar dos 10 minutos, reavalia-se a decisão do job único.
- Localmente em ARM64, o Azure SQL Edge (motor 15.0, nível do SQL Server 2019, descontinuado) pode divergir do SQL Server 2025.
- A evidência do CI (versões do motor e do EF Core, tempo do job) acrescenta-se a este ADR na implementação do sub-projecto «Dados e distro».

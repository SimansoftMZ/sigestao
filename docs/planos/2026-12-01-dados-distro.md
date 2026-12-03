# Dados e distro — índice das fases

Implementação do sub-projecto 1 da Fase 1, desenhado nas secções 3 a 14 da [especificação da plataforma](../especificacoes/2026-11-30-plataforma-design.md). São sete fases, pela ordem das dependências. Cada uma tem plano, branch `feat/<tema>` e pull request próprios, e deixa sozinha `dotnet build`, `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` verdes. Nenhuma altera definições do repositório no GitHub nem publica pacotes.

| Ordem | Tema e plano | Entrega | Pacotes novos | Depende de |
|---|---|---|---|---|
| 1 | [`modelo-base`](2026-12-01-modelo-base.md) | `Entidade`, `EntidadeDeEmpresa`, `Empresa`, `NumeroFiscal`, `EmpresaActual` e `UtcConverter` no `Core`, com testes unitários; comentário de `InformacaoProduto.Licenca` (ADR 0017) | `Microsoft.EntityFrameworkCore.Relational` | — |
| 2 | [`kit-testes`](2026-12-01-kit-testes.md) | Projecto `Testing` (contentores PostgreSQL 19 e SQL Server 2025, Azure SQL Edge em ARM64, `VerificadorModelo`) e `.TextoLivre()`; os contentores entram no CI | `Testcontainers.PostgreSql`, `Testcontainers.MsSql`, `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.EntityFrameworkCore.SqlServer` | 1 |
| 3 | [`isolamento-empresa`](2026-12-01-isolamento-empresa.md) | `SiGestaoDbContext`, `EntidadeDeEmpresa<T>()`, filtro «Empresa», `Versao`, UTC e regras do `SaveChanges`, testados nos dois SGBD | — | 1 e 2 |
| 4 | [`escritas-lote`](2026-12-01-escritas-lote.md) | Interceptor de queries: escritas em lote e leituras entre empresas | — | 3 |
| 5 | [`distro-comunidade`](2026-12-01-distro-comunidade.md) | Host `Comunidade`, `Comunidade.Data`, migração `Inicial` nos dois provedores, comando `migrar`; evidência no ADR 0027 (substitui o 0016) | `Microsoft.EntityFrameworkCore.Design`; ferramenta `dotnet-ef` | 2 e 4 |
| 6 | [`dados-ficticios`](2026-12-01-dados-ficticios.md) | `SampleData` (gerador, cenário `Demonstracao`, `Semeador`) e comando `semear` | — | 5 |
| 7 | [`referencias-empresa`](2026-12-01-referencias-empresa.md) | No `EntidadeDeEmpresa<T>()`, a chave alternativa `(EmpresaId, Id)` substitui o índice; `ReferenciaDeEmpresa` e duas regras novas no `VerificadorModelo` (ADR 0025), testadas nos dois SGBD | — | 3 |

Pastas: o `Core`, o `Testing` e o `SampleData` organizam-se em pastas por conceito (no `Core`: `Dados/` e `Empresas/`), com namespaces iguais às pastas, e os projectos de testes espelham-nas ([convenções](../guias/convencoes.md#pastas-e-namespaces)); o build recusa um namespace diferente da pasta (IDE0130).

Licenças: MIT, excepto o Npgsql, que tem a PostgreSQL License (ADR 0017). As versões ficam em `Directory.Packages.props`, na última estável compatível com o EF Core 11.

## Critérios da secção 12 da especificação, por fase

1 e 10: todas. 2: fases 1, 2, 5 e 6. 3: fases 2 a 7. 4: fase 5. 5: fase 1 (empresa actual), 3, 4 e 7. 6: fase 1. 7 e 8: fase 6. 9: fases 2, 5 e 7. 11: fase 2 (verificação manual em ARM64). 12: os ADR já estão aceites e o ADR 0001 substituído; os guias são do documentador das fases 2 a 7. 13: todas.

## Emendas posteriores ao sub-projecto 1

- **Numeração:** o nome `FK_{Tabela}_Empresa` entra já na fase 3, porque nasce com `EntidadeDeEmpresa<T>()` e não custa nada. A coluna `Fuso` fica para o sub-projecto 2: a especificação dele põe-na na migração `Numeracao`, com `Empresa.Hoje` e a validação IANA.
- **Identidade:** as regras de escrita na `Empresa` e a `EmpresaActual` vinda do utilizador autenticado ficam para o sub-projecto 3. A fase 1 só deixa `Pais` e `NumeroFiscal` fixos depois da criação (só o `Nome` muda), o que o ADR 0019 já decide.
- **Auditoria:** nada entra; o `SaveChanges` e o interceptor das fases 3 e 4 não levam ganchos para o sub-projecto 4.
- **`InformacaoProduto.Licenca`:** fase 1.
- **Referências entre empresas (ADR 0025):** fase 7. A Comunidade não tem entidades de empresa, por isso a migração `Inicial` não muda, e a fase pode correr em paralelo com as fases 4 a 6. Tem de estar integrada antes do sub-projecto 2, onde está a primeira referência (`ContadorSerie` → `Serie`). O teste da fase 3 que espera o índice `IX_RegistoTeste_Empresa` passa a esperar a chave alternativa.

## Desvios e interpretações, para aprovação

1. **Projecto `Simansoft.SiGestao.Comunidade.Data`** (fase 5) com o `ComunidadeDbContext`. No host, criaria um ciclo: as migrações precisam do tipo do contexto e o host precisa das migrações para o `migrar`. A distro passa a ter quatro projectos; o critério 2 da especificação fala de três.
2. **`Semeador` recebe um contexto, não uma fábrica** (fase 6), até haver dados por empresa (sub-projecto 2).
3. **CLS:** se o EF Core, o Npgsql ou o Testcontainers não se declararem CLS-compliant, os membros públicos que expõem os seus tipos levam `[CLSCompliant(false)]`, e o `CLSCompliant(true)` do `Directory.Build.props` passa a valer só nos projectos empacotáveis (fase 5). A especificação não trata o assunto; o ADR 0011 pede regras CLS nos pacotes.
4. **Teste de integração no `Testing.Tests`** (fase 2), além dos unitários da especificação, para os contentores terem teste no pull request em que nascem. O `ContentoresSgbd` serve de fixture de assembly e arranca cada contentor a pedido, o que permite correr só o PostgreSQL com `--filter-not-trait "Sgbd=SqlServer"` (risco da secção 13).
5. **`EmpresaActual`:** qualquer segunda definição dá excepção, mesmo com o mesmo `Id`; `Guid.Empty` é recusado.
6. **Tracking:** uma query que ignore o filtro «Empresa» sem `AsNoTracking` na própria query é recusada, seja qual for o resultado (incluindo `Count`) ou o comportamento por omissão do contexto.
7. **`Id`:** nasce com o objecto e tem `private set`, por isso nunca chega vazio ao `SaveChanges`, que não lhe mexe. O ADR 0014 diz que o `SaveChanges` «trata do Id» e, nos tipos base, que o `Id` nasce com o objecto; segue-se a segunda regra.
8. **Comando desconhecido** no host da Comunidade dá erro, em vez de arrancar o host web.

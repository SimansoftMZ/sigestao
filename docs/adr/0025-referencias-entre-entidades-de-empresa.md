# ADR 0025 — Referências entre entidades de empresa

- **Estado:** aceite
- **Data:** 2026-12-01

## Contexto

O ADR `0015-isolamento-entre-empresas.md` protege a escrita de cada entidade de empresa pelo seu `EmpresaId`, mas não as chaves estrangeiras entre entidades de empresa. Nada impede, por exemplo, uma `Factura` da empresa A com o `ClienteId` de um `Cliente` da empresa B. O `SaveChanges` só valida o `EmpresaId` da própria entidade, e o `EntidadeDeEmpresa<T>()` só cria a chave estrangeira para `Empresa`. O filtro «Empresa» esconde o cliente da B na leitura, mas a referência grava-se na mesma: por um `Id` vindo de fora, por um `ExecuteUpdate` ou por uma importação. A revisão do pull request do isolamento (#25) apontou a falha. Os módulos de negócio da Fase 2 precisam desta regra, e também as entidades já especificadas nos sub-projectos 2 e 3 (`ContadorSerie`, `PerfilPermissao`, `Acesso`, `Convite`). O modelo tem de ser portável (ADR `0004-sgbd.md`): identificadores com 30 caracteres ou menos e nenhuma construção própria de um SGBD.

## Decisão

- **Chave alternativa.** `EntidadeDeEmpresa<T>()` cria, em todas as entidades de empresa, a chave alternativa `(EmpresaId, Id)` com o nome `AK_{Tabela}_Empresa`. Como começa pelo `EmpresaId`, ocupa o lugar do índice em `EmpresaId` que o ADR `0014-composicao-do-modelo-de-dados.md` prevê (`IX_{Tabela}_Empresa`). O nome da tabela continua limitado a 19 caracteres.
- **Referência de empresa.** Uma chave estrangeira de uma entidade de empresa para outra é composta: `(EmpresaId, XId)` aponta para a chave alternativa `(EmpresaId, Id)` da entidade referida. A base de dados recusa assim uma referência a uma linha de outra empresa, quer a escrita venha do `SaveChanges`, de um `ExecuteUpdate` ou de fora da aplicação.
- **Configuração.** A referência configura-se com o método `ReferenciaDeEmpresa` do `Core`. O método dá à chave estrangeira o nome `FK_{Tabela}_{Referencia}` e ao seu índice o nome `IX_{Tabela}_{Referencia}`, em que `{Referencia}` é o nome da propriedade sem o sufixo `Id` (por exemplo, `FK_Factura_Cliente`). Os nomes que o EF daria por omissão passam dos 30 caracteres.
- **Eliminação.** Estas chaves estrangeiras usam `Restrict`, `Cascade` ou `ClientSetNull`, nunca `SetNull`, porque o `SET NULL` da base poria também o `EmpresaId` a nulo. Quando o negócio pede que a referência fique vazia ao apagar a entidade referida, o módulo carrega antes os dependentes. O EF põe então a referência a nulo no mesmo `SaveChanges`, e a alteração fica na auditoria (ADR `0024-auditoria.md`).
- **Verificação.** O `VerificadorModelo` assinala duas violações:
  - uma chave estrangeira entre duas entidades de empresa que não inclua o `EmpresaId` dos dois lados;
  - o `SetNull` numa chave estrangeira que inclua o `EmpresaId`.
- **Erros.** A recusa da base chega como `DbUpdateException`; no `ExecuteUpdate`, chega como a excepção do provedor. O erro é igual para um `Id` que não existe e para um `Id` de outra empresa, por isso não revela dados de outra empresa nem que a linha existe. O `Core` não o traduz. O módulo que recebe o `Id` de uma referência lê a entidade com o filtro «Empresa» antes de gravar, e é dessa leitura que vem a mensagem em português.
- **Fora da regra.** Uma referência a uma entidade sem empresa (por exemplo, `Utilizador`) é uma chave estrangeira simples. A chave primária continua a ser o `Id`.

## Alternativas consideradas

- **Validação no `SaveChanges`:** rejeitada. Exige uma ida à base por cada referência que o contexto não segue, não cobre o `ExecuteUpdate` nem as escritas feitas fora da aplicação, e procurar pelo tipo sem genéricos arrisca avisos AOT (ADR `0003-aot.md`).
- **Chave estrangeira composta mais validação no `SaveChanges`:** rejeitada. Acrescenta código e as mesmas consultas, só para trocar a mensagem da base.
- **Chave alternativa só nas entidades referidas:** rejeitada. Um módulo que referisse uma entidade de outro módulo teria de mexer na configuração dela. Pôr a chave em todas mantém a regra igual e não custa mais, porque substitui o índice que já existia.
- **Chave primária `(EmpresaId, Id)`:** rejeitada. O ADR `0008-regras-de-dados.md` fixa uma chave `Guid` simples, e todas as chaves estrangeiras teriam de levar o `EmpresaId`, também as de entidades sem empresa.
- **`ON DELETE SET NULL` só na coluna da referência:** rejeitada. Só o PostgreSQL (desde a versão 15) o tem, e o EF não o gera.
- **Chave estrangeira simples nas referências opcionais com `SET NULL`:** rejeitada. Deixaria essas referências sem protecção entre empresas.
- **Recusar apagar a entidade referida enquanto houver referências opcionais:** rejeitada. O responsável prefere que a referência fique vazia, como a especificação do auto-registo previa.

## Consequências

- O ADR 0008 rejeitou as chaves naturais compostas. Esta decisão não as introduz: a chave primária continua a ser o `Guid`, e só a chave alternativa e as chaves estrangeiras entre entidades de empresa são compostas.
- Cada referência fica com um índice `(EmpresaId, XId)` em vez de `(XId)`. A chave alternativa não acrescenta índices, porque ocupa o lugar do `IX_{Tabela}_Empresa`. No SQL Server, cada índice não agrupado já inclui a chave agrupada (`Id`), por isso o tamanho fica quase igual.
- Quando a referência se faz por uma navegação, o EF copia o `EmpresaId` da entidade referida para a entidade que a refere. Se a entidade referida for de outra empresa, o `EmpresaId` muda, e o `SaveChanges` recusa a gravação antes de ir à base (ADR 0015).
- O EF não deixa mudar as propriedades de uma chave alternativa depois de gravadas. O `Id` e o `EmpresaId` já não mudavam (ADR 0015).
- A decisão afecta especificações já aprovadas, acertadas em conformidade:
  - o `Convite.PerfilId` (auto-registo) deixa de usar o `SET NULL`;
  - o `ContadorSerie.SerieId` (numeração), o `PerfilPermissao.PerfilId` e o `Acesso.PerfilId` (identidade) passam a referências de empresa.
- Implementa-se numa fase própria do sub-projecto 1 (`referencias-empresa`), depois da fase 3 e antes do sub-projecto 2, que tem a primeira referência (`ContadorSerie` → `Serie`). A Comunidade não tem entidades de empresa, por isso a migração `Inicial` não muda.
- Uma entidade sem empresa que refira uma entidade de empresa fica fora desta regra; decide-se quando aparecer um caso.

## Evidência

Prova de 2026-12-01 com o EF Core 11.0.0, o Npgsql 11.0.0, o PostgreSQL 19.0 e o Azure SQL Edge 15.0 (ARM64), descrita na secção 14 de `docs/especificacoes/2026-11-30-plataforma-design.md`. Resultados:

- O DDL tem a mesma forma nos dois SGBD, e os nomes dados à mão cabem nos 30 caracteres, ao contrário dos nomes por omissão.
- A base recusa a referência a outra empresa no `SaveChanges` e no `ExecuteUpdate`.
- Uma referência opcional nula grava.
- A cascata composta funciona na base.
- Com os dependentes carregados, o `ClientSetNull` põe a nulo só a referência.
- O `SetNull` composto falha: o SQL Server recusa criar a chave estrangeira, e o PostgreSQL falha ao apagar.

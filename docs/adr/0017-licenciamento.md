# ADR 0017 — Licenciamento

- **Estado:** substituído por ADR 0026
- **Data:** 2026-11-30
- **Substitui:** ADR `0001-licenciamento.md`

## Contexto

O siGestão é código aberto, mas quem o comercializa deve partilhar receitas com a Simansoft. O ADR 0001 só aceitava dependências com licença MIT, Apache-2.0 ou BSD. O Npgsql, único provedor do EF Core para PostgreSQL, que é SGBD de Nível 1 (ADR `0004-sgbd.md`), tem a PostgreSQL License: permissiva, aprovada pela OSI e compatível com a AGPL-3.0, mas fora dessa lista.

## Decisão

Licenciamento duplo: **AGPL-3.0-only** para todos, e **licença comercial** com partilha de receitas para quem quer comercializar sem abrir o seu código ou usar a marca siGestão. Aplica-se só a versão 3 da licença, sem a cláusula «ou posterior». Contribuições externas exigem **CLA** assinado, para a Simansoft poder licenciar o código comercialmente.

Só entram dependências com uma destas licenças permissivas: **MIT, Apache-2.0, BSD ou PostgreSQL**. Uma licença nova exige um ADR que substitua este.

O modelo comercial resume-se assim:

- **AGPL-3.0** para todos: uso, modificação e distribuição livres, com a obrigação de publicar o código de qualquer versão distribuída ou servida em rede.
- **Licença comercial** (acordo de parceiro com partilha de receitas) para quem quer comercializar sem publicar o seu código.
- **Marca:** só parceiros podem comercializar com o nome e o logótipo siGestão.
- **Limite aceite:** quem cumprir a AGPL por inteiro e não usar a marca pode comercializar sem acordo.

`LICENCIAMENTO.md` explica este modelo em linguagem simples. O texto do acordo de parceiro, do CLA e o registo da marca são tratados fora do repositório, com apoio jurídico.

## Alternativas consideradas

- **MPL-2.0 e Apache-2.0 como licença do siGestão:** não dão alavanca comercial.
- **Licença de código disponível:** deixa de ser open source.
- **Critério em vez de lista de licenças de dependências** («permissiva, aprovada pela OSI e compatível com a AGPL-3.0»): rejeitada; obriga a julgar cada dependência nova na revisão.

## Consequências

- O CLA é obrigatório para contribuições externas.
- Quem cumprir a AGPL e não usar a marca pode vender sem acordo.
- A marca tem de ser registada.
- Os textos legais têm de ser validados por jurista.
- A lista de licenças de dependências repete-se em `AGENTS.md` e `CONTRIBUTING.md`, que têm de acompanhar este ADR.

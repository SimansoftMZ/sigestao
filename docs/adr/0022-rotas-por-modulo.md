# ADR 0022 — Rotas por módulo

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O ADR `0020-api-http.md` pôs todas as rotas debaixo de `/v1`, em português, mas não disse como se organizam por baixo disso. O sub-projecto 3 deixou rotas sem prefixo (`/v1/perfis`, `/v1/acessos`), e cada módulo de negócio vai acrescentar as suas. O V1 organizava a API por área (`Acessos`, `Frota`, `Gestao`, `RH`, `Seguranca`) e usava «acessos» também para o controlo físico de entradas e saídas, que colidiria com `/v1/acessos`.

## Decisão

- Todas as rotas seguem `/v1/{modulo}/{recurso}…`, sem excepções.
- O módulo é o nome da área, em minúsculas e sem acentos. A plataforma (identidade, acessos e empresas) usa `seguranca`. Os módulos de negócio usam o seu nome, por exemplo `/v1/gestao/vendas` ou `/v1/rh/funcionarios`, e o que vem depois do prefixo decide-se na especificação de cada módulo.
- No OpenAPI, cada endpoint tem a etiqueta «Módulo — Recurso», por exemplo «Segurança — Perfis».
- As rotas do sub-projecto 3 passam para `seguranca` antes de serem implementadas; as empresas ficam em `/v1/seguranca/empresas` e `/v1/seguranca/empresas/actual`.

## Alternativas consideradas

- **Rotas sem prefixo:** rejeitada; os módulos colidem entre si (por exemplo, `/v1/acessos` da segurança e de um controlo de acessos físico) e o OpenAPI fica sem agrupamento.
- **`/v1/empresas`, como excepção ou como módulo próprio:** rejeitada; abre uma excepção à regra, ou cria um módulo com um só recurso. No V1, a instituição também ficava em `Seguranca`.

## Consequências

- Uma rota diz a que módulo pertence, o que ajuda a ler logs e a aplicar políticas por módulo.
- As rotas ficam mais longas.
- Cada especificação de módulo fixa o seu prefixo e a estrutura por baixo dele.
- Mudar o prefixo de um módulo depois de publicado é uma mudança incompatível (ADR 0020): exige `/v2`.

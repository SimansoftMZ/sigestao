# ADR 0029 — API HTTP

- **Estado:** aceite
- **Data:** 2026-12-13
- **Substitui:** ADR `0020-api-http.md`

## Contexto

O ADR 0020 decidiu os projectos da API, o grupo `/v1`, o JSON por source generator e os erros em `ProblemDetails`, e disse que uma distro obtém a API com duas chamadas. Ao construir a autenticação, duas chamadas não chegam. O `Api` precisa do contexto da distro como `SiGestaoDbContext` (que é abstracto: só a distro tem o contexto concreto e escolhe o SGBD), e o pipeline do pedido, que a fase 6 traz, tem de correr entre a autenticação e a autorização, o que não cabe no mapa de endpoints.

## Decisão

Uma distro chama três métodos de `Simansoft.SiGestao.Api`:

1. **`AddSiGestao<TContexto>()`**, no registo de serviços, com `TContexto : SiGestaoDbContext`. Regista o contexto da distro também como `SiGestaoDbContext`, no mesmo âmbito, sem construir outro contexto. Regista ainda a autenticação por tokens bearer, o Identity sobre o `UtilizadorStore` e o JSON por source generator com os `ProblemDetails`.
2. **`UseSiGestao()`**, no pipeline HTTP, que põe por ordem a autenticação, o middleware do pedido e a autorização. **Chega na fase 6**; até lá não existe.
3. **`MapSiGestao()`**, no mapa de endpoints, que mapeia o grupo `/v1` e o devolve para a distro lhe juntar os seus endpoints.

A distro continua a registar o seu `AddDbContext<TContexto>` (com o provedor do SGBD escolhido) e a `EmpresaActual`. O `Api` não constrói contextos.

As outras decisões do ADR 0020 passam para este ADR sem mudanças:

- **Projectos.** `Simansoft.SiGestao.Api` (biblioteca com o lado do servidor; os executáveis são os hosts das distros), `Simansoft.SiGestao.Api.Contracts` (DTO da API HTTP, sem dependências, CLS-compliant, com o contexto JSON por source generator; não são os contratos entre módulos do ADR 0005) e `Simansoft.SiGestao.Api.Client` (cliente HTTP tipado, criado na Fase 3). São nomes de estrutura segundo a regra do ADR 0013.
- **Endpoints.** Minimal API com o gerador de delegates (`EnableRequestDelegateGenerator`), para não haver avisos de AOT. Rotas em português, segundo o glossário.
- **Versionamento.** Todas as rotas debaixo de `/v1`, num grupo de rotas, com um documento OpenAPI por versão (`/openapi/v1.json`). Acrescentar endpoints ou campos opcionais não muda a versão. Uma mudança incompatível cria a `/v2`; a versão anterior mantém-se pelo menos 12 meses, marcada como obsoleta no OpenAPI.
- **Empresa do pedido.** Cabeçalho `X-Empresa` (ADR `0019-identidade-e-acessos.md`), descrito no OpenAPI nas operações que o exigem.
- **Erros.** `ProblemDetails` (RFC 9457), com mensagens em português, sem dados de outra empresa nem segredos.
- **JSON.** Só por source generator, em camelCase.
- **Documentação obrigatória.** Cada endpoint declara, em português, resumo, descrição, etiqueta e todas as respostas; os DTO têm comentários XML, que passam para o OpenAPI. Um teste da distro de referência lê o documento e falha se alguma operação não estiver documentada.

## Alternativas consideradas

- **Duas chamadas, com o pedido e a autorização como filtros do grupo `/v1`:** rejeitada; um endpoint mapeado fora do grupo ficaria sem tratamento do pedido, e o contexto da distro continuaria sem ligação ao `SiGestaoDbContext`.
- **`AddSiGestao` que recebe as opções e chama ele o `AddDbContext`:** rejeitada; obrigava o `Api` a conhecer os provedores de SGBD, que o ADR 0028 deixa às distros.
- As alternativas do ADR 0020 (outros nomes de projectos, endpoints no `Core` ou em cada distro, controllers MVC, `Asp.Versioning`, versão num cabeçalho, rotas sem versão) continuam rejeitadas, pelos motivos que lá estão.

## Consequências

- Uma distro acrescenta três linhas à inicialização. Até à fase 6 o `UseSiGestao()` não existe, por isso um endpoint que a distro junte ao grupo `/v1` fica anónimo.
- O `Api` depende do contexto da distro só pelo tipo `SiGestaoDbContext`. A escolha do SGBD continua na distro.
- A ordem da autenticação, do middleware e da autorização fixa-se na fase 6. Se essa ordem mudar, este ADR tem de ser substituído.
- O guia `docs/guias/api.md` diz o que existe em cada fase.

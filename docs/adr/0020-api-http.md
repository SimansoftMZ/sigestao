# ADR 0020 — API HTTP

- **Estado:** substituído por ADR 0029
- **Data:** 2026-11-30

## Contexto

A base é API-first (ADR `0011-interface-e-consumidores.md`): contratos e cliente HTTP em pacotes sem dependências de interface, OpenAPI publicado e API pública conforme às regras CLS. O ADR `0013-nomes-de-projectos.md` dá nomes universais do .NET aos projectos de estrutura, entre eles `Contracts` e `Client`. Esses dois nomes, sozinhos, confundem-se com os contratos entre módulos (ADR `0005-monolito-modular.md`) e com as aplicações de interface. As bibliotecas têm de ser compatíveis com AOT (ADR `0003-aot.md`), e as distros têm de poder reutilizar a API sem repetir a autenticação e as regras de acesso.

## Decisão

- **Projectos.**
  - `Simansoft.SiGestao.Api`: biblioteca com o lado do servidor (endpoints, autenticação, tratamento do pedido, autorização, OpenAPI). Expõe `AddSiGestao()` e `MapSiGestao()`. Os executáveis são os hosts das distros.
  - `Simansoft.SiGestao.Api.Contracts`: DTO da API HTTP, sem dependências, CLS-compliant, com o contexto JSON por source generator. Não são os contratos entre módulos do ADR 0005.
  - `Simansoft.SiGestao.Api.Client`: cliente HTTP tipado para as aplicações (MAUI, Blazor, web, consola), criado na Fase 3. As aplicações de interface têm nomes próprios, decididos na sua especificação.
  - São nomes de estrutura segundo a regra do ADR 0013.
- **Endpoints.** Minimal API com o gerador de delegates (`EnableRequestDelegateGenerator`), para não haver avisos de AOT. Rotas em português, segundo o glossário.
- **Versionamento.** Todas as rotas debaixo de `/v1`, num grupo de rotas, com um documento OpenAPI por versão (`/openapi/v1.json`). Acrescentar endpoints ou campos opcionais não muda a versão. Uma mudança incompatível cria a `/v2`; a versão anterior mantém-se pelo menos 12 meses, marcada como obsoleta no OpenAPI.
- **Empresa do pedido.** Cabeçalho `X-Empresa` (ADR `0019-identidade-e-acessos.md`), descrito no OpenAPI nas operações que o exigem.
- **Erros.** `ProblemDetails` (RFC 9457), com mensagens em português, sem dados de outra empresa nem segredos.
- **JSON.** Só por source generator, em camelCase.
- **Documentação obrigatória.** Cada endpoint declara, em português, resumo, descrição, etiqueta e todas as respostas; os DTO têm comentários XML, que passam para o OpenAPI. Um teste da distro de referência lê o documento e falha se alguma operação não estiver documentada.

## Alternativas consideradas

- **Nome `Simansoft.SiGestao.AspNetCore`:** rejeitado; diz o framework, não o conteúdo.
- **`Contracts` e `Client` sem o prefixo `Api`:** rejeitados; confundem-se com os contratos entre módulos e com as aplicações cliente.
- **Endpoints no `Core`:** rejeitado; o `Core` passaria a depender do ASP.NET Core e do Identity.
- **Endpoints em cada distro:** rejeitado; cada distro repetiria a autenticação e as regras de acesso.
- **Controllers MVC:** rejeitados; assentam em reflexão e não são compatíveis com AOT.
- **Biblioteca `Asp.Versioning`:** rejeitada; dependência nova cuja compatibilidade com AOT nas minimal API estaria por provar.
- **Versão num cabeçalho próprio:** rejeitada; não se vê no URL nem nos logs, e os clientes esquecem-se de a enviar.
- **Rotas sem versão:** rejeitado; uma mudança incompatível partiria os clientes existentes.

## Consequências

- As distros obtêm a API com duas chamadas e acrescentam os endpoints dos seus módulos no mesmo grupo `/v1`.
- Uma mudança incompatível obriga a manter duas versões durante pelo menos 12 meses.
- Um endpoint sem documentação parte o CI.
- Os módulos de negócio (Fase 2) decidem na sua especificação onde ficam os seus DTO.

## Evidência

Descrita na secção 15 de `docs/especificacoes/2026-11-30-identidade-design.md`: numa biblioteca com `IsAotCompatible=true`, `MapGet` e `MapPost` com delegates dão IL2026 e IL3050, que desaparecem com `EnableRequestDelegateGenerator=true`; `AddOpenApi()` não dá avisos.

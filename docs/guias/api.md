# API HTTP

A API está em dois projectos: `Simansoft.SiGestao.Api`, a biblioteca do servidor (endpoints, Identity e tokens bearer), e `Simansoft.SiGestao.Api.Contracts`, com os DTO e o contexto JSON, sem dependências. As decisões estão no [ADR 0029](../adr/0029-api-http.md), que substitui o 0020, e as rotas no [ADR 0022](../adr/0022-rotas-por-modulo.md).

> **O que existe nesta fase (fase 5 da identidade).** Só `entrar` e `renovar`. Ainda não há autenticação por omissão no grupo `/v1` nem `UseSiGestao()`: chegam na fase 6. Até lá, um endpoint que a distro junte ao grupo `/v1` fica anónimo. Também não há cabeçalho `X-Empresa` lido, nem OpenAPI, nem endpoints para criar utilizadores ou empresas.

## Rotas

As rotas seguem `/v1/{modulo}/{recurso}`, com o módulo em minúsculas e sem acentos. A plataforma usa o módulo `seguranca`.

Existem nesta fase:

| Método e rota | Acesso |
|---|---|
| `POST /v1/seguranca/autenticacao/entrar` | Anónimo |
| `POST /v1/seguranca/autenticacao/renovar` | Anónimo |

Estão previstas as restantes, pelo [plano da identidade](../planos/2026-12-10-identidade.md). Nenhuma existe ainda:

| Fase | Rotas previstas |
|---|---|
| 6 | `GET /v1/seguranca/eu`; `POST /v1/seguranca/eu/palavra-passe` |
| 8 | `GET` e `POST /v1/seguranca/empresas`; `GET` e `POST /v1/seguranca/utilizadores`; `PUT /v1/seguranca/utilizadores/{id}`; `PUT /v1/seguranca/utilizadores/{id}/palavra-passe` |
| 9 | `GET` e `PUT /v1/seguranca/empresas/actual`; `GET /v1/seguranca/permissoes`; `GET` e `POST /v1/seguranca/perfis`; `PUT` e `DELETE /v1/seguranca/perfis/{id}` |
| 10 | `GET` e `POST /v1/seguranca/acessos`; `PUT` e `DELETE /v1/seguranca/acessos/{id}`; `PUT /v1/seguranca/acessos/{id}/palavra-passe` |

## Registo numa distro

```csharp
builder.Services.AddScoped<EmpresaActual>();          // a distro
builder.Services.AddDbContext<MeuContexto>(...);      // a distro, com o provedor do SGBD escolhido
builder.Services.AddSiGestao<MeuContexto>();

var app = builder.Build();
// app.UseSiGestao();                                 // previsto na fase 6; ainda não existe
var v1 = app.MapSiGestao();                           // o grupo /v1, para a distro juntar os seus endpoints
```

**`AddSiGestao<TContexto>()`** regista:

- o contexto da distro também como `SiGestaoDbContext`, no mesmo âmbito;
- `TimeProvider.System`, só se a distro não tiver registado outro;
- a autenticação por tokens bearer: acesso de 1 hora e renovação de 14 dias;
- o Identity sobre o `UtilizadorStore`, com as regras de palavra-passe, o bloqueio e a confirmação pelo estado activo;
- o JSON por source generator e os `ProblemDetails`.

**`MapSiGestao()`** mapeia o grupo `/v1` e devolve-o. Os endpoints da distro acrescentam-se a esse grupo. `entrar` e `renovar` são anónimos por marcação própria.

**O que a distro regista ela própria:**

- **o contexto**, derivado de `SiGestaoDbContext`, com `AddDbContext` e o provedor do SGBD (ADR 0028);
- **a `EmpresaActual`**, com âmbito de pedido, que o contexto usa para o filtro «Empresa»;
- **a Data Protection**: os tokens são protegidos por ela. Em produção as chaves têm de ser persistentes e partilhadas por todas as instâncias da distro; senão um token emitido por uma instância pode não ser aceite por outra. A Comunidade faz isto na fase 7.

## Entrar

`POST /v1/seguranca/autenticacao/entrar`

Pedido (`application/json`):

```json
{
  "email": "<email>",
  "palavraPasse": "<palavra-passe>"
}
```

O email entra em qualquer capitalização. Com sucesso, a resposta é o `AccessTokenResponse` do ASP.NET Core, escrito pelo próprio handler bearer:

```json
{
  "tokenType": "Bearer",
  "accessToken": "<token-de-acesso>",
  "expiresIn": 3600,
  "refreshToken": "<token-de-renovacao>"
}
```

- O **token de acesso** vale **1 hora** (`expiresIn` é 3600).
- O **token de renovação** vale **14 dias**.

Recusas, todas em `ProblemDetails`:

| Estado | Quando | `detail` |
|---|---|---|
| 400 | `email` ou `palavraPasse` nulos ou vazios | Indique o email e a palavra-passe. |
| 401 | palavra-passe errada, email inexistente, utilizador inactivo, sem palavra-passe ou com a conta bloqueada | O email ou a palavra-passe estão errados, ou a conta está temporariamente bloqueada. |

Todos os 401 têm a mesma mensagem, para não revelar se o email existe, se a conta está inactiva ou bloqueada, nem se a palavra-passe está certa.

Um email que não se consegue pesquisar conta como inexistente: é o caso de um email que o normalizador do Identity não aceita (por exemplo, com `U+FFFE`) ou que tem `U+0000`, que o PostgreSQL não guarda em texto. A resposta é o mesmo 401, nos dois SGBD.

**Bloqueio.** A quinta falha seguida com a palavra-passe errada bloqueia a conta durante **15 minutos** (`BloqueadoAte`) e põe a contagem de falhas a zero. Uma entrada certa põe a contagem a zero. Durante o bloqueio, o endpoint não confere a palavra-passe: a resposta é a mesma com a palavra-passe certa ou errada, e a tentativa não muda o fim do bloqueio nem a contagem. Se a resposta dependesse da palavra-passe, quem bloqueasse a conta teria tentativas ilimitadas com confirmação. O bloqueio vale para todos os utilizadores.

**Tempo de resposta.** Quando não há palavra-passe para conferir (email inexistente, utilizador inactivo, sem palavra-passe ou com a conta bloqueada), o endpoint confere a palavra-passe recebida contra um hash fixo, para o tempo se aproximar do de uma palavra-passe errada. O hash fixo calcula-se no primeiro pedido que precisa dele, que por isso demora mais. Não há teste de tempos: não se afirma que os tempos sejam iguais.

## Renovar

`POST /v1/seguranca/autenticacao/renovar`

Pedido:

```json
{
  "tokenRenovacao": "<token-de-renovacao>"
}
```

Com sucesso, a resposta é um `AccessTokenResponse` com tokens novos, do mesmo formato da entrada.

| Estado | Quando | `detail` |
|---|---|---|
| 400 | `tokenRenovacao` nulo ou vazio | Indique o token de renovação. |
| 401 | token expirado (14 dias), inválido, ou o token de acesso usado no lugar do de renovação | A sessão terminou. Entre de novo. |
| 401 | utilizador inactivo | A sessão terminou. Entre de novo. |
| 401 | carimbo de segurança mudou (por exemplo, por `UpdateSecurityStampAsync`) | A sessão terminou. Entre de novo. |

A validade é medida pelo `TimeProvider` do contentor. A renovação não pede palavra-passe.

Limites desta fase:

- A renovação **não anula** o token de renovação anterior: esse continua a valer até expirar ou até mudar o carimbo de segurança.
- Nenhum endpoint aceita ainda o token de acesso. A recusa de um token de acesso de utilizador inactivo ou com carimbo mudado chega com o middleware da fase 6.

## Erros

Os erros que os endpoints devolvem são `ProblemDetails` (RFC 9457), com `Content-Type` `application/problem+json`, `status` e `detail` com a mensagem em português. As mensagens nunca trazem email, palavra-passe, token nem hash.

**JSON inválido, limite desta fase.** Um pedido cujo corpo o ASP.NET Core não consegue ler é recusado antes de chegar ao endpoint, e a resposta ainda não segue a regra acima:

| Corpo do pedido | Resposta |
|---|---|
| `null` ou vazio | 400 sem corpo |
| JSON malformado, ou um campo com o tipo errado | 400 em `application/problem+json`, com `title` e `errors` em inglês e sem `detail` |

O tratamento destas recusas, com `detail` em português, chega na fase 6, no `UseSiGestao()`, para todas as rotas.

Os erros do Identity (`IdentityResult`) também saem em português, com o `Code` original (por exemplo, `PasswordTooShort` ou `DuplicateEmail`). Nesta fase só chegam ao código, porque nenhum endpoint cria ou altera utilizadores. As fases 8 e 10 traduzem-nos em 400 e 409.

## Palavra-passe

- Tem **pelo menos 12 caracteres**.
- **Sem regras de composição**: não se exige maiúscula, minúscula, algarismo nem símbolo.
- A regra vale quando o `UserManager` define a palavra-passe (criação ou mudança). Nesta fase nenhum endpoint o faz. Com 11 caracteres, o `CreateAsync` recusa com `PasswordTooShort` e não grava nada.

## Email

O email é o nome de utilizador. Guarda-se como foi indicado e pesquisa-se em maiúsculas invariantes, por isso a entrada não depende da capitalização. A configuração do Identity não restringe os caracteres do nome de utilizador.

## DTO e JSON

- Os pedidos são DTO em `Simansoft.SiGestao.Api.Contracts` com o prefixo `Pedido`: `PedidoEntrar` e `PedidoRenovar`. As respostas próprias terão o prefixo `Resposta` (a partir da fase 6).
- As propriedades são em português e saem em camelCase: `palavraPasse`, `tokenRenovacao`.
- A resposta dos tokens é o `AccessTokenResponse` do ASP.NET Core, com os nomes que ele escreve (`tokenType`, `accessToken`, `expiresIn`, `refreshToken`).
- O JSON é só por source generator: `SiGestaoJsonContext` (camelCase), que tem de listar cada DTO com `[JsonSerializable]`. Sem essa linha, o DTO não se serializa em AOT.

## Versionamento

Todas as rotas estão em `/v1`. Acrescentar endpoints ou campos opcionais não muda a versão. Uma mudança incompatível cria a `/v2`, e a `/v1` mantém-se pelo menos 12 meses, marcada como obsoleta (ADR 0029).

## Ainda não existe

Estes pontos chegam em fases seguintes, como está no plano da identidade:

- **Fase 6:** autenticação por omissão no grupo `/v1`; `UseSiGestao()`; as recusas de JSON inválido em `ProblemDetails` com `detail` em português; o middleware do pedido, que lê o utilizador do token a cada pedido; o cabeçalho `X-Empresa`, com `AcessoActual` e os metadados `.ExigeEmpresa()`, `.ExigePermissao(...)` e `.ExigeAdministradorInstalacao()`; `eu` e a palavra-passe temporária. A marca `MudarPalavraPasse` existe no modelo, mas nenhum endpoint a aplica antes da fase 6.
- **Fase 7:** OpenAPI em `/openapi/v1.json`; a Data Protection da Comunidade; a exigência de HTTPS no guia de distros.
- **Fase 8 em diante:** criação e alteração de empresas e utilizadores, perfis e acessos pela API.
- **Fora deste sub-projecto:** registo público (3b), passkeys e logins externos (3c), e o `Api.Client`, previsto para a Fase 3 (ADR 0029).

## Limites conhecidos

- **Bloqueio com pedidos em paralelo.** A contagem de falhas grava-se com a `Versao`. Se vários pedidos com a palavra-passe errada para a mesma conta correrem em simultâneo, só um conta; os outros recebem a mensagem genérica sem contar. Quem envie lotes em paralelo consegue mais de 5 tentativas antes do bloqueio. Um incremento atómico fica para decisão, com os limites por IP da fase 3b.
- **O store grava o contexto do pedido.** `CreateAsync` e `UpdateAsync` chamam o `SaveChangesAsync` do contexto partilhado, que grava tudo o que o pedido tiver pendente. Duas criações com o mesmo email em simultâneo não se traduzem em `DuplicateEmail`: a excepção da base de dados sobe. A fase 8, a primeira que cria utilizadores pela API, trata disto.

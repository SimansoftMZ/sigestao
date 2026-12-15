# API HTTP

A API está em dois projectos: `Simansoft.SiGestao.Api`, a biblioteca do servidor (endpoints, Identity, tokens bearer e tratamento de cada pedido), e `Simansoft.SiGestao.Api.Contracts`, com os DTO e o contexto JSON, sem dependências. As decisões estão no [ADR 0029](../adr/0029-api-http.md), que substitui o 0020, e as rotas no [ADR 0022](../adr/0022-rotas-por-modulo.md).

> **O que existe nesta fase (fase 7 da identidade).** As rotas de autenticação (`entrar` e `renovar`, anónimas), o `GET` e o `POST` do próprio utilizador (`eu`), o `UseSiGestao()` que trata cada pedido, o cabeçalho `X-Empresa`, as exigências dos endpoints e o documento OpenAPI (ver [OpenAPI](#openapi)). Ainda não há endpoints para criar utilizadores ou empresas.

## Rotas

Existem estas rotas:

| Método e rota | Acesso |
|---|---|
| `POST /v1/seguranca/autenticacao/entrar` | Anónimo |
| `POST /v1/seguranca/autenticacao/renovar` | Anónimo |
| `GET /v1/seguranca/eu` | Autenticado; também com a palavra-passe temporária |
| `POST /v1/seguranca/eu/palavra-passe` | Autenticado; também com a palavra-passe temporária |

As rotas seguintes estão previstas pelo [plano da identidade](../planos/2026-12-10-identidade.md). Nenhuma existe ainda:

| Fase | Rotas previstas |
|---|---|
| 8 | `GET` e `POST /v1/seguranca/empresas`; `GET` e `POST /v1/seguranca/utilizadores`; `PUT /v1/seguranca/utilizadores/{id}`; `PUT /v1/seguranca/utilizadores/{id}/palavra-passe` |
| 9 | `GET` e `PUT /v1/seguranca/empresas/actual`; `GET /v1/seguranca/permissoes`; `GET` e `POST /v1/seguranca/perfis`; `PUT` e `DELETE /v1/seguranca/perfis/{id}` |
| 10 | `GET` e `POST /v1/seguranca/acessos`; `PUT` e `DELETE /v1/seguranca/acessos/{id}`; `PUT /v1/seguranca/acessos/{id}/palavra-passe` |

## Registo numa distro

```csharp
builder.Services.AddScoped<EmpresaActual>();          // a distro
builder.Services.AddDbContext<MeuContexto>(...);      // a distro, com o provedor do SGBD escolhido
builder.Services.AddSiGestao<MeuContexto>();

var app = builder.Build();
app.UseSiGestao();                                    // o tratamento de cada pedido
var v1 = app.MapSiGestao();                           // o grupo /v1, para a distro juntar os seus endpoints
app.MapOpenApi().AllowAnonymous();                    // o documento OpenAPI, se a distro o servir (ver OpenAPI)
```

**`AddSiGestao<TContexto>()`** regista:

- o contexto da distro também como `SiGestaoDbContext`, no mesmo âmbito;
- `TimeProvider.System`, só se a distro não tiver registado outro;
- a autenticação por tokens bearer: acesso de 1 hora e renovação de 14 dias;
- o Identity sobre o `UtilizadorStore`, com as regras de palavra-passe, o bloqueio e a confirmação pelo estado activo;
- a autorização, o `AcessoActual` (âmbito de pedido) e as respostas 401 e 403 em `ProblemDetails`;
- a recusa do corpo que não se consegue ler, por `ThrowOnBadRequest`;
- o JSON por source generator e os `ProblemDetails`;
- o OpenAPI `v1` (`AddOpenApi`), com o esquema bearer, o `X-Empresa` e as respostas (ver [OpenAPI](#openapi)).

**`UseSiGestao()`** põe no pipeline, por esta ordem:

1. a recusa do corpo que não se consegue ler (ver [Erros](#erros));
2. a autenticação: lê o token bearer, se o pedido o trouxer;
3. o tratamento do pedido: utilizador, palavra-passe temporária, `X-Empresa`, `EmpresaActual`, `AcessoActual` e as exigências dos metadados (ver [Tratamento do pedido](#tratamento-do-pedido));
4. a autorização: recusa com 401 um endpoint que exige autenticação sem utilizador autenticado.

Chama-se antes de `MapSiGestao()`. Não se chama `UseRouting()` depois dele: o routing implícito do `WebApplication` já corre antes do middleware da distro.

**`MapSiGestao()`** mapeia o grupo `/v1` e devolve-o. Os endpoints da distro acrescentam-se a esse grupo. Quando é chamado (sobre o `WebApplication` ou sobre um grupo de rotas) sem `UseSiGestao()` chamado antes, lança `InvalidOperationException` («Chame UseSiGestao() antes de MapSiGestao().»). Sem essa guarda, o `WebApplication` põe sozinho a autenticação e a autorização, e as exigências de empresa, permissão e marca não se conferiam.

**O que a distro regista ela própria:**

- **o contexto**, derivado de `SiGestaoDbContext`, com `AddDbContext` e o provedor do SGBD (ADR 0028);
- **a `EmpresaActual`**, com âmbito de pedido, que o contexto usa para o filtro «Empresa»;
- **a Data Protection**: os tokens são protegidos por ela. Em produção as chaves têm de ser persistentes e partilhadas por todas as instâncias da distro; senão um token emitido por uma instância pode não ser aceite por outra. A Comunidade faz isto com `ProteccaoDados:Pasta` e o nome da aplicação com `ProteccaoDados:Aplicacao` (ver [criar uma distro](criar-uma-distro.md#api-http-e-openapi));
- **o tratador da autorização**, só se quiser outras respostas: se o registar depois do `AddSiGestao<TContexto>()`, substitui o do siGestão e as respostas 401 e 403 deixam de ser `ProblemDetails`.

## Autenticação por omissão

O grupo `/v1` exige autenticação, mesmo num endpoint com uma política explícita que não a peça (o requisito de utilizador autenticado soma-se à política do endpoint). `entrar` e `renovar` têm `AllowAnonymous()` no seu subgrupo, e essa marcação ganha. Um endpoint fora do `/v1` não herda esta regra: sem metadados fica anónimo, e com uma das exigências abaixo passa a exigir autenticação.

Um endpoint anónimo não passa pelo tratamento do pedido: não lê o utilizador, não lê o `X-Empresa` e não aplica a palavra-passe temporária.

## Tratamento do pedido

Num pedido autenticado, o passo 3 do pipeline confere, por esta ordem:

| Passo | Quando | Estado | `detail` |
|---|---|---|---|
| 1. Utilizador | O utilizador do token não existe, está inactivo, ou o carimbo de segurança do token já não é o dele | 401 | A sessão terminou. Entre de novo. |
| 2. Palavra-passe temporária | A marca `MudarPalavraPasse` está ligada e o endpoint não tem `PermitePalavraPasseTemporaria` | 403 | Tem de mudar a palavra-passe antes de continuar. |
| 3. `X-Empresa` | Repetido, vazio ou que não é um GUID | 400 | O cabeçalho X-Empresa tem de ter um só identificador de empresa (GUID). |
| 3. `X-Empresa` | Sem acesso à empresa; igual para uma empresa que não existe e para o GUID vazio | 403 | Não tem acesso a esta empresa. |
| 4. Administrador da instalação | O endpoint tem `ExigeAdministradorInstalacao()` e o utilizador não é administrador | 403 | Só um administrador da instalação pode fazer este pedido. |
| 5. Empresa em falta | O endpoint tem `ExigeEmpresa()` ou `ExigePermissao(...)` e o pedido não tem `X-Empresa` | 400 | Indique a empresa no cabeçalho X-Empresa. |
| 6. Permissão | O endpoint tem `ExigePermissao(...)` e o perfil nessa empresa não a tem | 403 | O seu perfil nesta empresa não tem a permissão «*código*». |

Um pedido autenticado faz uma consulta à base sem `X-Empresa` (o utilizador) e duas com ele (o utilizador e o acesso, com o perfil e as permissões). Um pedido para um endpoint que não existe também passa pelos passos 1 a 3.

## X-Empresa, EmpresaActual e AcessoActual

O cliente indica a empresa do pedido no cabeçalho `X-Empresa`, com um GUID.

- Um `X-Empresa` válido, com acesso, define a `EmpresaActual`. Isto vale também num endpoint sem exigências. Só o middleware a define, no máximo uma vez por pedido: um endpoint lê-a, não a define.
- Com acesso, o middleware também define o `AcessoActual`, injectável e com âmbito de pedido:
  - `Administrador`: o perfil do utilizador nessa empresa é o Administrador;
  - `Permissoes`: os códigos do perfil nessa empresa, com comparação exacta; vazio sem empresa;
  - `Tem(codigo)`: verdadeiro para o Administrador, que tem todas as permissões, e nos outros se o código está nas permissões.
- Sem `X-Empresa`, a `EmpresaActual` fica nula e o `AcessoActual` fica por definir: `Administrador` é falso e `Permissoes` vazio.
- Num endpoint anónimo, o `X-Empresa` é ignorado, mesmo que seja inválido. Por isso `entrar` com `X-Empresa: lixo` responde como sem o cabeçalho, e um `/v1` sem token com `X-Empresa: lixo` responde 401, não 400.

## Exigências dos endpoints

Um endpoint, ou um grupo, declara o que exige com um de três metadados. Cada um acrescenta também `RequireAuthorization()`, com a política por omissão da aplicação, e um requisito de autorização que só passa quando o middleware do `UseSiGestao()` conferiu as exigências. Por isso vale num endpoint fora do `/v1`, e um endpoint com exigências numa aplicação sem `UseSiGestao()` responde 403. Um endpoint com exigências não pode ser anónimo (nem por herança de um grupo com `AllowAnonymous()`): a montagem da rota lança `InvalidOperationException`.

| Metadado | Exige | Recusa |
|---|---|---|
| `.ExigeEmpresa()` | `X-Empresa` com uma empresa a que o utilizador tem acesso | 400 se faltar o cabeçalho; 403 sem acesso |
| `.ExigePermissao("Area.Accao")` | o mesmo, e o perfil nessa empresa tem a permissão | 400 e 403 como acima; 403 «O seu perfil nesta empresa não tem a permissão «…»» |
| `.ExigeAdministradorInstalacao()` | que o utilizador seja administrador da instalação; não exige empresa | 403 |

- O `.ExigePermissao` valida só a forma do código (`Area.Accao`) quando a rota é mapeada, e lança `ArgumentException` se não for. Não confere se a permissão existe no catálogo.
- O Administrador de uma empresa passa em qualquer `.ExigePermissao` dessa empresa.
- As exigências do grupo e as do endpoint somam-se.

## Eu

`GET /v1/seguranca/eu` devolve os dados do utilizador autenticado e as empresas a que tem acesso, por ordem do nome. Não precisa de `X-Empresa`.

Resposta `200`:

```json
{
  "id": "<guid>",
  "nome": "<nome>",
  "email": "<email>",
  "administradorInstalacao": false,
  "mudarPalavraPasse": false,
  "empresas": [
    { "id": "<guid>", "nome": "<nome da empresa>", "perfil": "<nome do perfil>", "administrador": true }
  ]
}
```

`POST /v1/seguranca/eu/palavra-passe` muda a palavra-passe do próprio utilizador.

Pedido (`application/json`):

```json
{
  "palavraPasseActual": "<palavra-passe actual>",
  "palavraPasseNova": "<palavra-passe nova>"
}
```

| Estado | Quando | `detail` |
|---|---|---|
| 400 | campo nulo ou vazio | Indique a palavra-passe actual e a nova. |
| 400 | conta bloqueada, pelo bloqueio do `entrar` | A conta está temporariamente bloqueada por excesso de tentativas falhadas. Tente de novo mais tarde. |
| 400 | palavra-passe actual errada | A palavra-passe actual está errada. |
| 400 | palavra-passe nova igual à actual | A palavra-passe nova tem de ser diferente da actual. |
| 400 | palavra-passe nova recusada pelas regras (ver [Palavra-passe](#palavra-passe)) | a descrição do erro do Identity, em português, separadas por espaço se houver mais de uma |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 409 | a conta mudou entretanto (concorrência) | A conta foi alterada entretanto. Tente de novo. |

- Uma palavra-passe actual errada conta para o bloqueio, como no `entrar`. A quinta falha seguida bloqueia a conta por 15 minutos. Com a conta bloqueada, a resposta é a de bloqueio e a palavra-passe actual não se confere.
- Uma recusa que não seja a da palavra-passe actual não grava nada: a palavra-passe actual confere-se sem gravar, mesmo quando o hash dela está num formato antigo.
- Com sucesso, a contagem de tentativas falhadas volta a zero, na mesma gravação da mudança.
- Com sucesso, a resposta é um `AccessTokenResponse` com tokens novos, do mesmo formato do `entrar`. A marca `MudarPalavraPasse` fica desligada.
- **As outras sessões terminam.** A mudança muda o carimbo de segurança, e todos os tokens anteriores deixam de valer, os de acesso e de renovação desta sessão incluídos. Um pedido com eles responde 401 (passo 1 do tratamento do pedido, ou o `renovar`).

## Palavra-passe temporária

A marca `MudarPalavraPasse` indica que a palavra-passe foi definida por outra pessoa. Enquanto estiver ligada, o utilizador só usa o que o deixa mudá-la:

- passam só os endpoints com `PermitePalavraPasseTemporaria`, que são as duas rotas de `eu`;
- os outros pedidos autenticados respondem 403 «Tem de mudar a palavra-passe antes de continuar.», também os de rotas que não existem e os que a distro acrescenta;
- `entrar` e `renovar` não são afectados.

Nenhum endpoint desta fase liga a marca. A criação e a redefinição de palavras-passe, que a ligam, chegam nas fases 8 e 10. `GET eu` mostra o valor em `mudarPalavraPasse`.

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

A renovação **não anula** o token de renovação anterior: esse continua a valer até expirar ou até mudar o carimbo de segurança. Um token de acesso de utilizador inactivo ou com carimbo mudado é recusado no pedido seguinte, pelo passo 1 do [tratamento do pedido](#tratamento-do-pedido).

## Erros

Os erros que os endpoints devolvem são `ProblemDetails` (RFC 9457), com `Content-Type` `application/problem+json`, `status` e `detail` com a mensagem em português. As mensagens nunca trazem email, palavra-passe, token nem hash.

**Não autenticado.** Um pedido sem token, com token inválido ou expirado, a um endpoint que exige autenticação, responde 401 «É preciso entrar para usar este recurso.». Um token válido de uma sessão terminada (passo 1 do tratamento do pedido) responde 401 «A sessão terminou. Entre de novo.». Todo o 401 leva `WWW-Authenticate: Bearer`, sem `error=`, para não dizer se o token expirou, foi revogado ou nunca existiu. Um endpoint que ponha o seu próprio desafio mantém-no.

**Sem permissão.** A autorização responde 403 «Não tem permissão para este pedido.» quando uma política recusa. As exigências de empresa, permissão e marca não passam por ela: têm as mensagens da tabela do [tratamento do pedido](#tratamento-do-pedido).

**Corpo que não se consegue ler.** Recusado antes de chegar ao endpoint, em todas as rotas, em `ProblemDetails`. A resposta nunca ecoa o pedido: não traz o corpo nem a mensagem da excepção, e o middleware não escreve logs.

| Pedido | Estado | `detail` |
|---|---|---|
| corpo `null` ou vazio, JSON malformado, ou um campo com o tipo errado | 400 | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| `Content-Type` que não é `application/json` | 415 | O corpo do pedido tem de ser application/json. |
| outro estado do leitor, como 413 ou 408 | o mesmo estado | O pedido não se consegue ler. |

Os parâmetros de rota e de query mal formados, na distro, dão o mesmo 400.

Os erros do Identity (`IdentityResult`) também saem em português, com o `Code` original (por exemplo, `PasswordTooShort` ou `DuplicateEmail`). Só chegam ao código de `eu/palavra-passe`, porque nenhum endpoint cria ou altera utilizadores. As fases 8 e 10 traduzem-nos em 400 e 409.

## Palavra-passe

- Tem **pelo menos 12 caracteres**.
- **Sem regras de composição**: não se exige maiúscula, minúscula, algarismo nem símbolo.
- A regra vale quando o `UserManager` define a palavra-passe. Nesta fase isso acontece só na mudança pelo `eu/palavra-passe`. Com 11 caracteres, a mudança responde 400 e não grava nada. A criação de utilizadores chega na fase 8.

## Email

O email é o nome de utilizador. Guarda-se como foi indicado e pesquisa-se em maiúsculas invariantes, por isso a entrada não depende da capitalização. A configuração do Identity não restringe os caracteres do nome de utilizador.

## DTO e JSON

- Os pedidos são DTO em `Simansoft.SiGestao.Api.Contracts` com o prefixo `Pedido`: `PedidoEntrar`, `PedidoRenovar` e `PedidoMudarPalavraPasse`.
- As respostas próprias têm o prefixo `Resposta`: `RespostaEu`, com as empresas em `RespostaEuEmpresa`.
- As propriedades são em português e saem em camelCase: `palavraPasse`, `tokenRenovacao`, `palavraPasseActual`.
- A resposta dos tokens é o `AccessTokenResponse` do ASP.NET Core, com os nomes que ele escreve (`tokenType`, `accessToken`, `expiresIn`, `refreshToken`).
- O JSON é só por source generator: `SiGestaoJsonContext` (camelCase), que tem de listar cada DTO com `[JsonSerializable]`. Sem essa linha, o DTO não se serializa em AOT.

## OpenAPI

`GET /openapi/v1.json` devolve o documento OpenAPI da versão `v1`. Fica fora do grupo `/v1` e não exige token: na Comunidade é público. Cada distro decide se o serve e com que autenticação ([criar uma distro](criar-uma-distro.md#api-http-e-openapi)).

O documento traz:

- o título «siGestão», a versão `v1` e o esquema `Bearer` (`http`, `bearer`), com os tokens opacos de `entrar`;
- o cabeçalho `X-Empresa` (obrigatório, GUID) nas operações que exigem empresa ou permissão (`.ExigeEmpresa()`, `.ExigePermissao(...)`); nas outras não aparece. Se o endpoint já declara o cabeçalho (por exemplo, com `[FromHeader(Name = "X-Empresa")]`), o documento usa essa declaração e marca-a obrigatória, sem a duplicar. Só um cabeçalho conta: uma query com o mesmo nome fica como está e o cabeçalho acrescenta-se;
- a autenticação e as respostas `ProblemDetails`, conforme a rota:
  - uma rota com autorização (metadados `IAuthorizeData`, `AuthorizationPolicy` ou `IAuthorizationRequirementData`, ou a `FallbackPolicy` da aplicação) leva o requisito `Bearer` e as respostas 400, 401 e 403. Se a política efectiva nomeia esquemas e nenhum é o bearer do siGestão, fica sem o requisito `Bearer` (a distro documenta o seu esquema), mas mantém o 401 e o 403;
  - uma rota sem autorização e sem `AllowAnonymous()` passa pelo tratamento do pedido quando traz um token: leva a autenticação como opcional (um requisito vazio e o `Bearer`) e as respostas 400, 401 (só sessão terminada; um token inválido não autentica e o pedido segue) e 403;
  - uma rota com `AllowAnonymous()` fica sem autenticação nem estas respostas;
  - nas operações com corpo, 400 e 415, também sem autorização (como `entrar`);
  - o 400 junta só as causas que se aplicam: o `X-Empresa` em falta ou inválido, se o endpoint exige empresa ou permissão; o `X-Empresa` inválido quando enviado, nas outras rotas que não são anónimas; e o corpo ilegível ou com campos em falta, se a operação tem corpo;
  - e as que o endpoint declara, como o 409 de `eu/palavra-passe`, com a sua própria descrição (`[ProducesResponseType<ProblemDetails>(409, Description = ...)]` no método, porque o `ProducesProblem` não aceita descrição);
- a descrição dos DTO, tirada dos comentários XML do `Api.Contracts`.

As descrições das respostas são em português. Os estados com texto genérico no transformador (200, 400, 401, 403, 404, 409, 415, 422 e 500) trocam a frase inglesa do estado, ou uma descrição vazia, por esse texto; os outros estados ficam com o que o endpoint declara. Cada operação tem de estar documentada: o teste `OpenApiTests` da Comunidade falha com uma operação sem resumo, descrição, etiqueta ou resposta (ver [testes](testes.md#documentação-openapi)).

## Versionamento

Todas as rotas estão em `/v1`. Acrescentar endpoints ou campos opcionais não muda a versão. Uma mudança incompatível cria a `/v2`, e a `/v1` mantém-se pelo menos 12 meses, marcada como obsoleta (ADR 0029).

## Ainda não existe

Estes pontos chegam em fases seguintes, como está no plano da identidade:

- **Fase 8 em diante:** criação e alteração de empresas e utilizadores, perfis e acessos pela API; a ligação da marca `MudarPalavraPasse` na criação de utilizadores e na redefinição.
- **Fora deste sub-projecto:** registo público (3b), passkeys e logins externos (3c), e o `Api.Client`, previsto para a Fase 3 (ADR 0029).

## Limites conhecidos

- **Só se validam sessões do esquema bearer do siGestão.** Um endpoint com exigências (`ExigeEmpresa`, `ExigePermissao`, `ExigeAdministradorInstalacao`) não pode ter uma política com outro esquema de autenticação. Senão, cada pedido a esse endpoint lança `InvalidOperationException` (erro 500), antes de ler a base: o pedido podia chegar ao endpoint com a identidade de um esquema e as permissões validadas de outro. Sem outro esquema, um pedido sem token responde 401. O esquema de autenticação por omissão da aplicação tem de ser o bearer do siGestão (o `AddSiGestao` regista-o assim): senão, cada pedido a um endpoint que não seja anónimo, com ou sem exigências, ou a uma rota que não existe, lança `InvalidOperationException`. Um pedido com token a uma rota que não existe passa pelas mesmas verificações de um endpoint sem exigências (utilizador, carimbo, palavra-passe temporária, `X-Empresa`) antes do 404. Um endpoint da distro sem exigências e com uma política de outro esquema não passa pelas verificações do siGestão (utilizador activo, carimbo, palavra-passe temporária): fica à responsabilidade da distro.
- **O OpenAPI trata qualquer política como exigindo autenticação.** Uma rota com política (por exemplo, `RequireAuthorization(p => p.RequireAssertion(_ => true))`) fica documentada com o `Bearer` obrigatório, mesmo que a política aceite pedidos sem token: não se sabe, em geral, o que uma asserção aceita. Uma distro com uma política assim usa `AllowAnonymous()` ou documenta a operação ela própria.
- **Desactivação durante um pedido.** Um utilizador desactivado depois do passo 1 do tratamento do pedido acaba esse pedido. O pedido seguinte já é recusado.
- **Bloqueio com pedidos em paralelo.** A contagem de falhas grava-se com a `Versao`. Se vários pedidos com a palavra-passe errada para a mesma conta correrem em simultâneo, só um conta; os outros recebem a mensagem genérica sem contar. Quem envie lotes em paralelo consegue mais de 5 tentativas antes do bloqueio. O mesmo vale para as falhas da palavra-passe actual em `eu/palavra-passe`. Um incremento atómico fica para decisão, com os limites por IP da fase 3b.
- **A renovação não anula o token de renovação anterior.** Ver [Renovar](#renovar).
- **O store grava o contexto do pedido.** `CreateAsync` e `UpdateAsync` chamam o `SaveChangesAsync` do contexto partilhado, que grava tudo o que o pedido tiver pendente. Duas criações com o mesmo email em simultâneo não se traduzem em `DuplicateEmail`: a excepção da base de dados sobe. A fase 8, a primeira que cria utilizadores pela API, trata disto.

# API HTTP

A API está em dois projectos: `Simansoft.SiGestao.Api`, a biblioteca do servidor (endpoints, Identity, tokens bearer e tratamento de cada pedido), e `Simansoft.SiGestao.Api.Contracts`, com os DTO e o contexto JSON, sem dependências. As decisões estão no [ADR 0029](../adr/0029-api-http.md), que substitui o 0020, e as rotas no [ADR 0022](../adr/0022-rotas-por-modulo.md).

> **O que existe.** As rotas de autenticação (`entrar`, `renovar`, `metodos`, a entrada com chave de acesso e a entrada com um fornecedor externo, anónimas), o nonce dos fornecedores externos (ver [Nonce de fornecedor externo](#nonce-de-fornecedor-externo)) e a entrada com um fornecedor externo (ver [Entrar com um fornecedor](#entrar-com-um-fornecedor)), com o registo com um fornecedor, que cria a conta sem palavra-passe (ver [Registar com um fornecedor](#registar-com-um-fornecedor)), a associação, a listagem e a remoção dos logins externos da conta (ver [Logins externos](#logins-externos)), a confirmação do email por link (`eu/email/confirmar` e `autenticacao/confirmar-email`), a recuperação da palavra-passe por link (`autenticacao/recuperar` e `autenticacao/redefinir`) e os avisos de segurança (ver [Avisos de segurança](#avisos-de-segurança)), as de `eu`, com as formas de entrar da conta e as chaves de acesso, as do administrador da instalação (empresas e utilizadores), as da empresa actual, das permissões, dos perfis, dos acessos, da redefinição da palavra-passe por acesso e dos convites, com a aceitação do link, que é anónima (ver [Convites](#convites)), e o registo público, ligado por `Identidade:AutoRegisto` (ver [Registo público](#registo-público)); o `UseSiGestao()` que trata cada pedido, os limites de pedidos por IP com 429 (ver [Limites de pedidos](#limites-de-pedidos)), o cabeçalho `X-Empresa`, as exigências dos endpoints e o documento OpenAPI (ver [OpenAPI](#openapi)).

## Rotas

Existem estas rotas:

| Método e rota | Acesso |
|---|---|
| `POST /v1/seguranca/autenticacao/entrar` | Anónimo |
| `POST /v1/seguranca/autenticacao/renovar` | Anónimo |
| `POST /v1/seguranca/autenticacao/chave-acesso/opcoes` | Anónimo, com o limite `autenticacao`; só com `Identidade:Passkeys:Dominio` (ver [Entrar com chave de acesso](#entrar-com-chave-de-acesso)) |
| `POST /v1/seguranca/autenticacao/chave-acesso` | Anónimo, com os limites `autenticacao` e `falhas-entrada`; só com `Identidade:Passkeys:Dominio` |
| `GET /v1/seguranca/autenticacao/metodos` | Anónimo, com o limite `metodos` (ver [Formas de entrar](#formas-de-entrar)) |
| `POST /v1/seguranca/autenticacao/externo/nonce` | Anónimo, com o limite `autenticacao`; 404 sem fornecedor externo configurado (ver [Nonce de fornecedor externo](#nonce-de-fornecedor-externo)) |
| `POST /v1/seguranca/autenticacao/externo` | Anónimo, com o limite `autenticacao`, e `falhas-entrada`; responde 202 com o token de registo quando há registo com um fornecedor (ver [Entrar com um fornecedor](#entrar-com-um-fornecedor) e [Registar com um fornecedor](#registar-com-um-fornecedor)) |
| `POST /v1/seguranca/autenticacao/confirmar-email` | Anónimo |
| `POST /v1/seguranca/autenticacao/recuperar` | Anónimo |
| `POST /v1/seguranca/autenticacao/redefinir` | Anónimo |
| `POST /v1/seguranca/registo` | Anónimo, com envio de email; só com `Identidade:AutoRegisto` |
| `POST /v1/seguranca/registo/concluir` | Anónimo; só com `Identidade:AutoRegisto`; aceita o link do email ou o token do registo com um fornecedor (ver [Registar com um fornecedor](#registar-com-um-fornecedor)) |
| `GET /v1/seguranca/eu` | Autenticado; também com a palavra-passe temporária |
| `POST /v1/seguranca/eu/palavra-passe` | Autenticado; também com a palavra-passe temporária. Numa conta sem palavra-passe, define-a (ver [Definir a palavra-passe](#definir-a-palavra-passe)) |
| `DELETE /v1/seguranca/eu/palavra-passe` | Autenticado, com sessão recente; sem a palavra-passe temporária |
| `GET /v1/seguranca/eu/metodos` | Autenticado; sem a palavra-passe temporária |
| `POST /v1/seguranca/eu/email/confirmar` | Autenticado; também com a palavra-passe temporária |
| `POST /v1/seguranca/eu/chaves-acesso/opcoes` | Autenticado, com sessão recente; sem a palavra-passe temporária |
| `POST /v1/seguranca/eu/chaves-acesso` | Autenticado, com sessão recente; sem a palavra-passe temporária; 30 tentativas por hora por utilizador (ver [Chaves de acesso](#chaves-de-acesso)) |
| `GET /v1/seguranca/eu/chaves-acesso` | Autenticado; sem a palavra-passe temporária |
| `PUT /v1/seguranca/eu/chaves-acesso/{id}` | Autenticado; sem a palavra-passe temporária |
| `DELETE /v1/seguranca/eu/chaves-acesso/{id}` | Autenticado, com sessão recente; sem a palavra-passe temporária |
| `POST /v1/seguranca/eu/logins-externos` | Autenticado, com sessão recente; sem a palavra-passe temporária |
| `GET /v1/seguranca/eu/logins-externos` | Autenticado; sem a palavra-passe temporária |
| `DELETE /v1/seguranca/eu/logins-externos/{id}` | Autenticado, com sessão recente; sem a palavra-passe temporária |
| `GET /v1/seguranca/empresas` | Administrador da instalação, sem `X-Empresa` |
| `POST /v1/seguranca/empresas` | Administrador da instalação, sem `X-Empresa` |
| `GET /v1/seguranca/utilizadores` | Administrador da instalação, sem `X-Empresa` |
| `POST /v1/seguranca/utilizadores` | Administrador da instalação, sem `X-Empresa` |
| `PUT /v1/seguranca/utilizadores/{id}` | Administrador da instalação, sem `X-Empresa` |
| `PUT /v1/seguranca/utilizadores/{id}/palavra-passe` | Administrador da instalação, sem `X-Empresa` |
| `GET /v1/seguranca/empresas/actual` | Autenticado, com `X-Empresa` |
| `PUT /v1/seguranca/empresas/actual` | Com `X-Empresa` e a permissão `Empresa.Alterar` |
| `GET /v1/seguranca/permissoes` | Autenticado, com `X-Empresa` |
| `GET /v1/seguranca/perfis` | Com `X-Empresa` e a permissão `Perfis.Gerir` |
| `POST /v1/seguranca/perfis` | Com `X-Empresa` e a permissão `Perfis.Gerir` |
| `PUT /v1/seguranca/perfis/{id}` | Com `X-Empresa` e a permissão `Perfis.Gerir` |
| `DELETE /v1/seguranca/perfis/{id}` | Com `X-Empresa` e a permissão `Perfis.Gerir` |
| `GET /v1/seguranca/acessos` | Com `X-Empresa` e a permissão `Acessos.Gerir` |
| `POST /v1/seguranca/acessos` | Com `X-Empresa` e a permissão `Acessos.Gerir` |
| `PUT /v1/seguranca/acessos/{id}` | Com `X-Empresa` e a permissão `Acessos.Gerir` |
| `DELETE /v1/seguranca/acessos/{id}` | Com `X-Empresa` e a permissão `Acessos.Gerir` |
| `GET /v1/seguranca/convites` | Com `X-Empresa` e a permissão `Acessos.Gerir` |
| `POST /v1/seguranca/convites` | Com `X-Empresa`, a permissão `Acessos.Gerir` e envio de email |
| `DELETE /v1/seguranca/convites/{id}` | Com `X-Empresa` e a permissão `Acessos.Gerir` |
| `POST /v1/seguranca/convites/{id}/reenviar` | Com `X-Empresa`, a permissão `Acessos.Gerir` e envio de email |
| `POST /v1/seguranca/convites/aceitar` | Anónimo, com envio de email |
| `PUT /v1/seguranca/acessos/{id}/palavra-passe` | Com `X-Empresa` e a permissão `Utilizadores.RedefinirPalavraPasse` |

Os acessos e a redefinição da palavra-passe por acesso estão em [Acessos e redefinição](#acessos-e-redefinição), os convites em [Convites](#convites) e o registo público em [Registo público](#registo-público). As rotas de registo só existem com `Identidade:AutoRegisto` ligado; sem ela, respondem 404.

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
- a `EmpresaActual`, com `TryAddScoped`: só se a distro não a tiver registado antes;
- o `ContextoAuditoria`, com `TryAddScoped`, ao lado da `EmpresaActual`: só se a distro não o tiver registado antes;
- `TimeProvider.System`, só se a distro não tiver registado outro;
- os limites de pedidos por IP (`AddRateLimiter`, com as políticas `publico`, `autenticacao` e `metodos`, e o `LimitesPedidos`, em memória; ver [Limites de pedidos](#limites-de-pedidos));
- a autenticação por tokens bearer: acesso de 1 hora e renovação de 14 dias;
- os fornecedores de tokens do Identity para a confirmação de email (24 horas) e a recuperação (1 hora), registados por tipo, sem reflexão (ver [Confirmação do email](#confirmação-do-email));
- o Identity sobre o `UtilizadorStore`, com as regras de palavra-passe, o bloqueio e a confirmação pelo estado activo;
- a autorização, o `AcessoActual` (âmbito de pedido) e as respostas 401 e 403 em `ProblemDetails`;
- o catálogo de permissões (`CatalogoPermissoes`), com `AddPermissoes()`: a base e as permissões que a distro registar com `AddPermissoes(...)`, antes ou depois deste registo. Um `CatalogoPermissoes` registado à mão antes é substituído;
- a recusa do corpo que não se consegue ler, por `ThrowOnBadRequest`;
- o JSON por source generator e os `ProblemDetails`;
- o OpenAPI `v1` (`AddOpenApi`), com o esquema bearer, o `X-Empresa` e as respostas (ver [OpenAPI](#openapi)).

**`UseSiGestao()`** põe no pipeline, por esta ordem:

1. a recusa do corpo que não se consegue ler (ver [Erros](#erros));
2. os limites de pedidos por IP (`UseRateLimiter`), antes da autenticação, para que um pedido recusado não chegue a ler o token (ver [Limites de pedidos](#limites-de-pedidos)). Um `UseForwardedHeaders` da distro, se a houver, tem de vir antes deste passo: a chave é o IP do pedido;
3. a autenticação: lê o token bearer, se o pedido o trouxer;
4. o tratamento do pedido: utilizador, palavra-passe temporária, `X-Empresa`, `EmpresaActual`, `AcessoActual` e as exigências dos metadados (ver [Tratamento do pedido](#tratamento-do-pedido)), e põe na auditoria a origem `Api` e o IP do pedido, em todos os que chegam a este passo; o autor só entra depois de validada a sessão;
5. a autorização: recusa com 401 um endpoint que exige autenticação sem utilizador autenticado.

Chama-se antes de `MapSiGestao()`. Não se chama `UseRouting()` depois dele: o routing implícito do `WebApplication` já corre antes do middleware da distro.

**`MapSiGestao()`** mapeia o grupo `/v1` e devolve-o. Os endpoints da distro acrescentam-se a esse grupo. Quando é chamado (sobre o `WebApplication` ou sobre um grupo de rotas) sem `UseSiGestao()` chamado antes, lança `InvalidOperationException` («Chame UseSiGestao() antes de MapSiGestao().»). Sem essa guarda, o `WebApplication` põe sozinho a autenticação e a autorização, e as exigências de empresa, permissão e marca não se conferiam.

**O que a distro regista ela própria:**

- **o contexto**, derivado de `SiGestaoDbContext`, com `AddDbContext` e o provedor do SGBD (ADR 0028);
- **a `EmpresaActual`**, com âmbito de pedido, que o contexto usa para o filtro «Empresa». O `AddSiGestao` regista-a só se a distro não a tiver registado antes, por isso a distro pode omiti-la ou registá-la à sua maneira;
- **a Data Protection**: os tokens são protegidos por ela. Em produção as chaves têm de ser persistentes e partilhadas por todas as instâncias da distro; senão um token emitido por uma instância pode não ser aceite por outra. A Comunidade faz isto com `ProteccaoDados:Pasta` e o nome da aplicação com `ProteccaoDados:Aplicacao` (ver [criar uma distro](criar-uma-distro.md#api-http-e-openapi));
- **o tratador da autorização**, só se quiser outras respostas: se o registar depois do `AddSiGestao<TContexto>()`, substitui o do siGestão e as respostas 401 e 403 deixam de ser `ProblemDetails`.

## Autenticação por omissão

O grupo `/v1` exige autenticação, mesmo num endpoint com uma política explícita que não a peça (o requisito de utilizador autenticado soma-se à política do endpoint). O grupo `/v1/seguranca/autenticacao` (`entrar`, `renovar`, `metodos`, `chave-acesso/opcoes`, `chave-acesso`, `confirmar-email`, `recuperar` e `redefinir`) tem `AllowAnonymous()`, e essa marcação ganha. A rota `POST /v1/seguranca/convites/aceitar` também é anónima: tem um grupo próprio com `AllowAnonymous()`, fora do grupo dos convites, que exige `Acessos.Gerir`. Um endpoint fora do `/v1` não herda esta regra: sem metadados fica anónimo, e com uma das exigências abaixo passa a exigir autenticação.

Um endpoint anónimo não passa pelo tratamento do pedido: não lê o utilizador, não lê o `X-Empresa` e não aplica a palavra-passe temporária. Leva só a origem e o IP para a auditoria: o autor fica vazio, mesmo que o pedido traga um token no cabeçalho.

## Tratamento do pedido

Num pedido autenticado, o passo 3 do pipeline confere, por esta ordem:

| Passo | Quando | Estado | `detail` |
|---|---|---|---|
| 1. Utilizador | O utilizador do token não existe, está inactivo, ou o carimbo de segurança do token já não é o dele | 401 | A sessão terminou. Entre de novo. |
| 2. Palavra-passe temporária | A marca `MudarPalavraPasse` está ligada e o endpoint não tem `PermitePalavraPasseTemporaria` | 403 | Tem de mudar a palavra-passe antes de continuar. |
| 2a. Sessão recente | O endpoint exige sessão recente (exigência interna, ver [Sessão recente](#sessão-recente)) e o token não tem entrada recente | 403 | Entre de novo para continuar. |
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

Um endpoint, ou um grupo, declara o que exige com um dos metadados da tabela. Os três primeiros acrescentam também `RequireAuthorization()`, com a política por omissão da aplicação, e um requisito de autorização que só passa quando o middleware do `UseSiGestao()` conferiu as exigências. Por isso vale num endpoint fora do `/v1`, e um endpoint com exigências numa aplicação sem `UseSiGestao()` responde 403. Um endpoint com uma destas três exigências não pode ser anónimo (nem por herança de um grupo com `AllowAnonymous()`): a montagem da rota lança `InvalidOperationException`.

| Metadado | Exige | Recusa |
|---|---|---|
| `.ExigeEmpresa()` | `X-Empresa` com uma empresa a que o utilizador tem acesso | 400 se faltar o cabeçalho; 403 sem acesso |
| `.ExigePermissao("Area.Accao")` | o mesmo, e o perfil nessa empresa tem a permissão | 400 e 403 como acima; 403 «O seu perfil nesta empresa não tem a permissão «…»» |
| `.ExigeAdministradorInstalacao()` | que o utilizador seja administrador da instalação; não exige empresa | 403 |
| `.ExigeEnvioEmail()` | envio de email disponível (ver [criar uma distro](criar-uma-distro.md#email)); não exige autenticação | 503 sem envio |

- O `.ExigePermissao` valida só a forma do código (`Area.Accao`) quando a rota é mapeada, e lança `ArgumentException` se não for. Não confere se a permissão existe no catálogo.
- O Administrador de uma empresa passa em qualquer `.ExigePermissao` dessa empresa.
- As exigências do grupo e as do endpoint somam-se.
- O `.ExigeEnvioEmail()` não põe `RequireAuthorization()`: serve também a endpoints anónimos. Corre como filtro do endpoint, depois da autenticação e da leitura do corpo, por isso os 401, 403 e 400 do tratamento do pedido e do corpo vêm antes do 503.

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

`POST /v1/seguranca/eu/palavra-passe` muda a palavra-passe do próprio utilizador, ou define-a numa conta que não a tem (ver [Definir a palavra-passe](#definir-a-palavra-passe)).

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
| 400 | conta sem palavra-passe, com a actual indicada | Esta conta não tem palavra-passe: deixe a actual em branco. |
| 400 | conta sem palavra-passe, com a nova vazia | Indique a palavra-passe nova. |
| 403 | conta sem palavra-passe, sem sessão recente | Entre de novo para continuar. |
| 409 | a conta mudou entretanto (concorrência) | A conta foi alterada entretanto. Tente de novo. |

- Uma palavra-passe actual errada conta para o bloqueio, como no `entrar`. A quinta falha seguida bloqueia a conta por 15 minutos. Com a conta bloqueada, a resposta é a de bloqueio e a palavra-passe actual não se confere.
- Uma recusa que não seja a da palavra-passe actual não grava nada: a palavra-passe actual confere-se sem gravar, mesmo quando o hash dela está num formato antigo.
- Com sucesso, a contagem de tentativas falhadas volta a zero, na mesma gravação da mudança.
- Com sucesso, a resposta é um `AccessTokenResponse` com tokens novos, do mesmo formato do `entrar`. A marca `MudarPalavraPasse` fica desligada.
- **Aviso.** Com sucesso, o email confirmado recebe o aviso `palavra-passe-mudada` (ver [Avisos de segurança](#avisos-de-segurança)).
- **As outras sessões terminam.** A mudança, a definição e a retirada da palavra-passe mudam o carimbo de segurança, e todos os tokens anteriores deixam de valer, os de acesso e de renovação desta sessão incluídos. Um pedido com eles responde 401 (passo 1 do tratamento do pedido, ou o `renovar`).
- **Momento de entrada.** A mudança com a actual refresca o `momento_entrada` (ver [Sessão recente](#sessão-recente)).

### Formas de entrar da conta

`GET /v1/seguranca/eu/metodos` devolve as formas de entrar da conta que contam: a palavra-passe, as chaves de acesso e os logins externos activos. Não tem corpo, nem `X-Empresa`, nem limite de pedidos.

Resposta `200`:

```json
{
  "palavraPasse": true,
  "chavesAcesso": [
    { "id": "<guid>", "nome": "<nome>", "criadaEm": "<data>", "ultimaUtilizacaoEm": null }
  ],
  "loginsExternos": [
    { "id": "<guid>", "fornecedor": "Microsoft", "email": "<email>", "criadoEm": "<data>", "ultimaUtilizacaoEm": null }
  ]
}
```

- Uma forma desligada na instalação não aparece: sem passkeys, `chavesAcesso` vem vazio; um login de fornecedor não configurado não se lista, nem um login removido.
- A resposta não traz a chave pública nem o identificador do fornecedor de cada chave ou login.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | — | — |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | com a palavra-passe temporária | Tem de mudar a palavra-passe antes de continuar. |

### Definir a palavra-passe

Uma conta sem palavra-passe (que entra só por chave de acesso ou login externo) define-a pelo mesmo `POST /v1/seguranca/eu/palavra-passe`, com a `palavraPasseNova` e sem `palavraPasseActual`. O ramo escolhe-se pela conta, não pelo pedido:

- **Conta com palavra-passe:** o pedido muda-a, como antes. Exige a actual e não exige sessão recente.
- **Conta sem palavra-passe, com a actual indicada:** 400 «Esta conta não tem palavra-passe: deixe a actual em branco.». Esta falha não conta para o bloqueio.
- **Conta sem palavra-passe, sem a actual:** exige sessão recente (ver [Sessão recente](#sessão-recente)). Sem ela, 403 «Entre de novo para continuar.», e nada se grava.

Com sucesso, a palavra-passe nova passa as regras de [Palavra-passe](#palavra-passe), o hash grava-se e sai o aviso `palavra-passe-definida`. A resposta é um `AccessTokenResponse` com tokens novos e o `momento_entrada` copiado, não refrescado (ver [Sessão recente](#sessão-recente)).

### Retirar a palavra-passe

`DELETE /v1/seguranca/eu/palavra-passe` retira a palavra-passe da conta. Pedido (`application/json`):

```json
{
  "palavraPasseActual": "<palavra-passe actual>"
}
```

Exige sessão recente (403 «Entre de novo para continuar.») e não aceita a palavra-passe temporária (403 «Tem de mudar a palavra-passe antes de continuar.»). Não tem `X-Empresa`.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | retirada; `AccessTokenResponse` com tokens novos | — |
| 400 | `palavraPasseActual` nula ou vazia | Indique a palavra-passe actual. |
| 400 | conta bloqueada, pelo bloqueio do `entrar` | A conta está temporariamente bloqueada por excesso de tentativas falhadas. Tente de novo mais tarde. |
| 400 | palavra-passe actual errada (conta como falha para o bloqueio) | A palavra-passe actual está errada. |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | sem sessão recente, ou com a palavra-passe temporária | Entre de novo para continuar; ou Tem de mudar a palavra-passe antes de continuar. |
| 409 | a conta não tem palavra-passe | A conta não tem palavra-passe. |
| 409 | a conta ficaria sem outra forma de entrar | A conta tem de ficar com pelo menos uma forma de entrar. |
| 409 | a conta mudou entretanto (concorrência, ou o hash é outro depois de bloquear) | A conta foi alterada entretanto. Tente de novo. |
| 415 | `Content-Type` que não é `application/json` | O corpo do pedido tem de ser application/json. |

- **Só se a conta ficar com outra forma de entrar.** Contam a chave de acesso (se a instalação tem passkeys ligadas), cada login externo activo de um fornecedor ligado, e a própria palavra-passe, que sai. Uma conta só com palavra-passe não a pode retirar, e uma conta com uma chave numa instalação sem passkeys também não: a chave desligada não conta. Recusa-se com 409 e nada muda.
- **Bloqueio e concorrência.** A actual confere-se antes da transacção, e uma falha conta para o bloqueio, como no mudar. Depois, a transacção bloqueia a linha do utilizador e relê-a. Se o hash relido não for o conferido, 409.
- **Com sucesso,** a palavra-passe fica sem hash e sai o aviso `palavra-passe-retirada`. A resposta é um `AccessTokenResponse` com tokens novos e o `momento_entrada` copiado, não refrescado. O carimbo muda e os tokens anteriores, os desta sessão incluídos, respondem 401.

### Chaves de acesso

As chaves de acesso (passkeys) registam-se, listam-se, renomeiam-se e apagam-se em `/v1/seguranca/eu/chaves-acesso`. Só existem com `Identidade:Passkeys:Dominio` configurado (ver [criar uma distro](criar-uma-distro.md#formas-de-entrar)); sem ele, as rotas respondem 404. Não valem com a palavra-passe temporária. A ordem das recusas é a de `eu`: 401, depois 403 (palavra-passe temporária e sessão recente), e só então 404.

| Método e rota | Faz | Sessão recente | Sucesso |
|---|---|---|---|
| `POST /v1/seguranca/eu/chaves-acesso/opcoes` | Pede as opções para registar uma chave e o estado | sim | 200, `RespostaOpcoesChaveAcesso` |
| `POST /v1/seguranca/eu/chaves-acesso` | Regista a chave | sim | 201, `RespostaChaveAcesso` |
| `GET /v1/seguranca/eu/chaves-acesso` | Lista as chaves da conta | não | 200, lista de `RespostaChaveAcesso` |
| `PUT /v1/seguranca/eu/chaves-acesso/{id}` | Muda o nome de uma chave | não | 200, `RespostaChaveAcesso` |
| `DELETE /v1/seguranca/eu/chaves-acesso/{id}` | Apaga uma chave | sim | 200, `AccessTokenResponse` |

**Opções.** `POST …/chaves-acesso/opcoes`, sem corpo. Resposta `200`:

```json
{
  "opcoes": { "…": "opções de criação WebAuthn" },
  "estado": "<estado de uso único>"
}
```

- `opcoes` são as opções de criação da credencial, que o cliente passa ao navegador (`parseCreationOptionsFromJSON`). O RP ID é o `Identidade:Passkeys:Dominio`; a verificação do utilizador e a chave residente são obrigatórias; a atestação é `none`; só se aceitam ES256 (-7) e RS256 (-257); o tempo limite é de 5 minutos.
- `estado` vale **5 minutos** e usa-se uma só vez, no registo. Fica ligado ao utilizador: o estado de outro utilizador não serve.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | — | — |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | sem sessão recente, ou com a palavra-passe temporária | Entre de novo para continuar. (sem sessão recente), ou Tem de mudar a palavra-passe antes de continuar. (com a palavra-passe temporária) |
| 404 | sem `Identidade:Passkeys:Dominio` | Esta forma de entrar não está configurada nesta instalação. |
| 409 | a conta já tem 20 chaves | Já tem 20 chaves de acesso: apague uma antes de registar outra. |

**Registo.** `POST /v1/seguranca/eu/chaves-acesso`, com `PedidoRegistarChaveAcesso` no corpo (`application/json`):

```json
{
  "credencial": { "…": "credencial do navegador, como objecto JSON" },
  "estado": "<estado das opções>",
  "nome": "<nome>"
}
```

O nome tem de ter entre 1 e 100 caracteres, sem espaços no início nem no fim.

| Estado | Quando | `detail` |
|---|---|---|
| 201 | chave registada; `RespostaChaveAcesso` | — |
| 400 | nome inválido | O nome da chave deve ter entre 1 e 100 caracteres, sem espaços no início nem no fim. |
| 400 | credencial ou estado nulos ou vazios | Indique a credencial e o estado. |
| 400 | estado expirado, alterado, de outro utilizador ou já usado, ou registo de estados cheio nesta instância | O pedido expirou ou já foi usado. Peça opções novas. |
| 400 | identificador da credencial que não se lê, ou credencial que o handler não aceita (também com origem não configurada, que deixa um aviso no log, sem a origem) | A chave de acesso não foi aceite. |
| 400 | corpo que não se consegue ler (ver [Erros](#erros)) | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | sem sessão recente, ou com a palavra-passe temporária | Entre de novo para continuar. (sem sessão recente), ou Tem de mudar a palavra-passe antes de continuar. (com a palavra-passe temporária) |
| 404 | sem `Identidade:Passkeys:Dominio` | Esta forma de entrar não está configurada nesta instalação. |
| 409 | a credencial já está registada, na conta ou em outra | Esta chave de acesso já está registada. |
| 409 | a conta já tem 20 chaves | Já tem 20 chaves de acesso: apague uma antes de registar outra. |
| 409 | a conta mudou entretanto (concorrência) | A conta foi alterada entretanto. Tente de novo. |
| 415 | `Content-Type` que não é `application/json` | O corpo do pedido tem de ser application/json. |
| 429 | mais de 30 tentativas com estado válido na última hora, do mesmo utilizador (com `Retry-After`) | Demasiados pedidos. Tente de novo mais tarde. |

- **Estado de uso único.** Um estado usa-se uma só vez nesta instância: um segundo pedido com o mesmo estado responde 400. O registo guarda só o hash, em memória, até 100 000 valores válidos. Cheio, recusa os pedidos com a mesma mensagem e a instância escreve um aviso (`Warning`) no registo, sem o valor. Com várias instâncias, ver [criar uma distro](criar-uma-distro.md#formas-de-entrar).
- **Limite de 20.** A contagem faz-se antes de gravar, sem bloqueio. Dois pedidos em simultâneo podem deixar a conta com 21 chaves; não dá acesso a ninguém.
- **Limite de 30 por hora.** Por utilizador, em janela deslizante (ver [Limites de pedidos](#limites-de-pedidos)). Só contam os pedidos cujo estado se lê, do próprio utilizador: um nome ou um estado em falta, ou um estado forjado ou alterado, não contam. Uma credencial recusada com estado válido conta, e gasta o estado. O 429 não gasta o estado. Os `opcoes` não têm este limite. Ao atingi-lo, o registo deixa um aviso no log com o nome do limite e a chave (`utilizador:` e o identificador, nunca o email).
- **Aviso.** Com sucesso, o email confirmado recebe o aviso `chave-acesso-registada`.

**Listar.** `GET /v1/seguranca/eu/chaves-acesso`, sem corpo. Ordem: data de criação e depois o identificador. Cada item tem `id`, `nome`, `criadaEm` e `ultimaUtilizacaoEm`; a resposta não traz a chave pública nem a credencial.

**Renomear.** `PUT /v1/seguranca/eu/chaves-acesso/{id}`, com `PedidoRenomearChaveAcesso` no corpo (`{ "nome": "<nome>" }`), com as mesmas regras de nome. Não tem `versao`: uma alteração simultânea da mesma chave responde 409 à segunda.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | nome mudado; `RespostaChaveAcesso` | — |
| 400 | nome inválido | O nome da chave deve ter entre 1 e 100 caracteres, sem espaços no início nem no fim. |
| 400 | corpo que não se consegue ler (ver [Erros](#erros)) | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | com a palavra-passe temporária | Tem de mudar a palavra-passe antes de continuar. |
| 404 | sem `Identidade:Passkeys:Dominio` | Esta forma de entrar não está configurada nesta instalação. |
| 404 | a chave não existe, ou é de outro utilizador | A chave de acesso não existe. |
| 409 | a mesma chave foi alterada entretanto | A conta foi alterada entretanto. Tente de novo. |
| 415 | `Content-Type` que não é `application/json` | O corpo do pedido tem de ser application/json. |

**Apagar.** `DELETE /v1/seguranca/eu/chaves-acesso/{id}`, sem corpo.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | apagada; `AccessTokenResponse` com tokens novos | — |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | sem sessão recente, ou com a palavra-passe temporária | Entre de novo para continuar. (sem sessão recente), ou Tem de mudar a palavra-passe antes de continuar. (com a palavra-passe temporária) |
| 404 | sem `Identidade:Passkeys:Dominio` | Esta forma de entrar não está configurada nesta instalação. |
| 404 | a chave não existe, ou é de outro utilizador | A chave de acesso não existe. |
| 409 | a chave é a última forma de entrar da conta | A conta tem de ficar com pelo menos uma forma de entrar. |
| 409 | a conta mudou entretanto (concorrência) | A conta foi alterada entretanto. Tente de novo. |

- **Nunca a última forma de entrar.** Contam as outras formas da conta, como no `DELETE eu/palavra-passe` (ver [Formas de entrar da conta](#formas-de-entrar-da-conta)). Se a chave é a única, 409 e nada muda.
- **Com sucesso,** a chave sai e o carimbo de segurança muda: as outras sessões terminam (401). Os tokens novos levam o `momento_entrada` copiado, não refrescado (ver [Sessão recente](#sessão-recente)). Se a resposta se perder e o cliente repetir o pedido, a segunda chamada responde 404.
- **Aviso.** Com sucesso, o email confirmado recebe o aviso `chave-acesso-removida`.

**Avisos e registos.** Os avisos `chave-acesso-registada` e `chave-acesso-removida` seguem as regras dos [Avisos de segurança](#avisos-de-segurança): só para email confirmado, sem link nem token, e pela fila. Não trazem o nome da chave: quem a regista escolhe o texto, e o email de segurança não o repete. Um registo recusado por origem não configurada deixa um aviso no log, sem a origem; a resposta continua a ser 400. Os logs não trazem o estado, a credencial nem a chave pública.

### Logins externos

Os logins externos da conta (Microsoft, Google, Apple e Facebook, com o token clássico ou o ID token do Limited Login) associam-se, listam-se e removem-se em `/v1/seguranca/eu/logins-externos`. Não têm limite de pedidos próprio e não valem com a palavra-passe temporária. Os passos 1 a 3 do [tratamento do pedido](#tratamento-do-pedido) (401, 403 e 400 do `X-Empresa`) aplicam-se como em `eu`. Nenhuma resposta traz o token, o nonce nem a chave do fornecedor.

**Associar.** `POST /v1/seguranca/eu/logins-externos`, com `PedidoAssociarLoginExterno` no corpo (`application/json`):

```json
{
  "fornecedor": "Microsoft",
  "token": "<ID token do fornecedor>",
  "nonce": "<nonce>"
}
```

O `nonce` é o que se pediu em [Nonce de fornecedor externo](#nonce-de-fornecedor-externo). Resposta `201` com a linha associada, `{ "id", "fornecedor", "email", "criadoEm", "ultimaUtilizacaoEm" }`, como os itens de `loginsExternos` em [Formas de entrar da conta](#formas-de-entrar-da-conta).

| Estado | Quando | `detail` |
|---|---|---|
| 201 | associado | — |
| 400 | campo vazio, token com mais de 16 KiB, nonce com mais de 1 KiB, ou fornecedor que não é Microsoft, Google, Apple nem Facebook | Indique o fornecedor, o token e o nonce. |
| 400 | token ou nonce não aceites (assinatura, emissor, audiência, validade, nonce em falta, diferente, gasto ou não emitido), ou um token clássico do Facebook que o Graph recusa | O token do fornecedor não foi aceite. Peça um nonce novo e tente de novo. |
| 400 | outra recusa do Identity | A descrição do erro, em português |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | sem sessão recente, ou com a palavra-passe temporária | Entre de novo para continuar. (sem sessão recente), ou Tem de mudar a palavra-passe antes de continuar. (com a palavra-passe temporária) |
| 404 | o fornecedor está desligado nesta instalação | Esta forma de entrar não está configurada nesta instalação. |
| 409 | o par do fornecedor e da conta externa já está associado, à mesma conta ou a outra (sem dizer qual) | Esta conta externa já está associada. |
| 409 | a associação mudou entretanto (concorrência, ou reactivação simultânea) | A conta foi alterada entretanto. Tente de novo. |
| 503 | o fornecedor não responde: metadados ou chaves inacessíveis (sem configuração em cache), ou o Graph do Facebook com rede, tempo esgotado, 5xx, 407, 429, um erro passageiro ou resposta acima de 256 KiB | O fornecedor não respondeu. Tente de novo dentro de momentos. |
| 415 | `Content-Type` que não é `application/json` | O corpo do pedido tem de ser application/json. |

- **Validação.** O token e o nonce validam-se como no [nonce](#nonce-de-fornecedor-externo): um token recusado não gasta o nonce, e um válido gasta-o. Se os metadados ou as chaves do fornecedor não chegarem à instalação, a associação responde 503, sem gastar o nonce, e fica um aviso com o fornecedor e o tipo do erro. No Facebook, o Graph que não responde, ou responde com um erro passageiro, dá o mesmo 503, com um aviso com o estado HTTP e o código, quando os há.
- **Email.** O `email` é a afirmação `email` do token, ou, no Facebook, o `email` de `/me`, se for texto de 1 a 256 caracteres; senão fica nulo. A instalação não o confirma.
- **Facebook sem email.** O Facebook pode não devolver o `email`: a associação faz-se na mesma, com o `email` nulo.
- **Reactivação.** Um par que já esteve associado e foi removido volta na mesma linha (o mesmo `id`), e pode passar para outra conta. O `criadoEm` passa a ser o da reactivação, e o `email` mantém o da primeira associação.
- **Aviso.** Com sucesso, o email confirmado recebe o aviso `forma-entrada-associada` (ver [Avisos de segurança](#avisos-de-segurança)).

**Listar.** `GET /v1/seguranca/eu/logins-externos`, sem corpo. Resposta `200` com a lista de `RespostaLoginExterno`, a mesma de `loginsExternos` em `eu/metodos`: os logins activos da conta de fornecedores configurados, por `criadoEm` e depois `id`.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | — | — |
| 400 | `X-Empresa` repetido, vazio ou que não é GUID | O cabeçalho X-Empresa tem de ter um só identificador de empresa (GUID). |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | com a palavra-passe temporária | Tem de mudar a palavra-passe antes de continuar. |

**Remover.** `DELETE /v1/seguranca/eu/logins-externos/{id}`, sem corpo.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | removido; `AccessTokenResponse` com tokens novos | — |
| 400 | `X-Empresa` repetido, vazio ou que não é GUID | O cabeçalho X-Empresa tem de ter um só identificador de empresa (GUID). |
| 401 | o utilizador deixou de existir para o pedido | A sessão terminou. Entre de novo. |
| 403 | sem sessão recente, ou com a palavra-passe temporária | Entre de novo para continuar. (sem sessão recente), ou Tem de mudar a palavra-passe antes de continuar. (com a palavra-passe temporária) |
| 404 | o login não existe, é de outra conta, já foi removido ou é de um fornecedor desligado | O login externo não existe. |
| 409 | o login é a última forma de entrar da conta | A conta tem de ficar com pelo menos uma forma de entrar. |
| 409 | a conta mudou entretanto (concorrência) | A conta foi alterada entretanto. Tente de novo. |

- **Nunca a última forma de entrar.** Contam a palavra-passe, as chaves de acesso e os outros logins activos da conta (ver [Formas de entrar da conta](#formas-de-entrar-da-conta)). Se o login é a única, 409 e nada muda.
- **Com sucesso,** o login fica com a data de remoção e o carimbo de segurança muda: os tokens anteriores, desta e das outras sessões, respondem 401 no pedido seguinte. Os tokens novos da resposta levam o `momento_entrada` copiado, não refrescado (ver [Sessão recente](#sessão-recente)).
- **Aviso.** Com sucesso, o email confirmado recebe o aviso `forma-entrada-removida`.
- **Repetição.** Se a resposta se perder e o cliente repetir o pedido, a segunda chamada responde 404.

## Palavra-passe temporária

A marca `MudarPalavraPasse` indica que a palavra-passe foi definida por outra pessoa. Enquanto estiver ligada, o utilizador só usa o que o deixa mudá-la:

- passam só os endpoints com `PermitePalavraPasseTemporaria`, que são as rotas de `eu` de `GET eu`, `POST eu/palavra-passe` e `POST eu/email/confirmar`; `GET eu/metodos` e `DELETE eu/palavra-passe` não passam;
- os outros pedidos autenticados respondem 403 «Tem de mudar a palavra-passe antes de continuar.», também os de rotas que não existem e os que a distro acrescenta;
- `entrar`, a entrada com chave de acesso e `renovar` não são afectados.

A criação de utilizadores (`POST utilizadores`) e as redefinições de palavra-passe (`PUT utilizadores/{id}/palavra-passe` e `PUT acessos/{id}/palavra-passe`) ligam-na (ver [Administrador da instalação](#administrador-da-instalação) e [Acessos e redefinição](#acessos-e-redefinição)). `GET eu` mostra o valor em `mudarPalavraPasse`.

## Confirmação do email

Quem tem o email por confirmar confirma-o em dois passos: pede um link, e abre-o com o utilizador e o token que ele traz. Os dois passos usam o Identity (`GenerateEmailConfirmationTokenAsync` e `ConfirmEmailAsync`), com a Data Protection.

**Pedir o link.** `POST /v1/seguranca/eu/email/confirmar`, sem corpo, para o email do utilizador autenticado. Vale também com a palavra-passe temporária, como o resto de `eu`.

| Estado | Quando | `detail` |
|---|---|---|
| 202 | o email segue para a fila de envio; a resposta não traz corpo | — |
| 409 | o email já está confirmado. Vê-se antes do limite, por isso quem já confirmou não gasta o limite | O email já está confirmado. |
| 429 | mais de 3 pedidos na última hora, do mesmo utilizador (ver [Limites de pedidos](#limites-de-pedidos)) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |
| 503 | sem envio de email disponível | O envio de email não está disponível nesta instalação. |

O email tem um link `{Email:UrlCliente}/email/confirmar?utilizador={id}&token={token}`, com o `Email:UrlCliente` sem barra final e o token codificado. O link leva o `Id` do utilizador, nunca o email.

**Confirmar.** `POST /v1/seguranca/autenticacao/confirmar-email`, anónimo, com `PedidoConfirmarEmail` no corpo (`application/json`):

```json
{
  "utilizadorId": "<guid>",
  "token": "<token do link>"
}
```

O token vai no corpo, nunca no caminho do pedido.

| Estado | Quando | `detail` |
|---|---|---|
| 204 | o email fica confirmado, e as sessões do utilizador terminam (ver abaixo) | — |
| 400 | token vazio ou que não confere: utilizador inexistente ou inactivo, token de outro utilizador, alterado, expirado ou já usado | O link de confirmação é inválido ou expirou. |
| 400 | corpo que não se consegue ler (ver [Erros](#erros)) | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| 409 | a conta mudou entretanto (concorrência) | A conta foi alterada entretanto. Tente de novo. |
| 429 | mais de 10 pedidos no minuto, do mesmo IP (política `publico`, partilhada com `recuperar` e `redefinir`) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |
| 503 | sem envio de email disponível | O envio de email não está disponível nesta instalação. |

- **O 400 é sempre o mesmo** para os casos da tabela, para não dizer se o utilizador existe. Uma conta inactiva também responde 400.
- **Validade.** O link de confirmação vale **24 horas**. O token de recuperação da palavra-passe (1 hora) é outro, e não confirma nada (ver [Recuperação da palavra-passe](#recuperação-da-palavra-passe)). A validade mede-se pelo relógio do sistema, não pelo `TimeProvider` do contentor.
- **Uso único.** Confirmar muda o carimbo de segurança, e o token fica ligado a ele: o mesmo link responde 400 à segunda vez. Qualquer outra mudança da conta também o invalida.
- **As sessões terminam.** Confirmar o email muda o carimbo de segurança. Os tokens de acesso e de renovação que o utilizador tinha deixam de valer (401, passo 1 do [tratamento do pedido](#tratamento-do-pedido) ou o `renovar`); o utilizador tem de entrar de novo.
- Os logs não trazem o token, o email nem o link.

## Recuperação da palavra-passe

Quem esqueceu a palavra-passe pede um link por email e define outra com ele. Os dois passos são anónimos. O link usa o token de recuperação do Identity (`GeneratePasswordResetTokenAsync` e `ResetPasswordAsync`), protegido pela Data Protection, e vale **1 hora**.

**Pedir o link.** `POST /v1/seguranca/autenticacao/recuperar`, com `PedidoRecuperarPalavraPasse` no corpo (`application/json`):

```json
{
  "email": "<email>"
}
```

| Estado | Quando | `detail` |
|---|---|---|
| 202 | sempre, salvo as recusas abaixo: exista ou não a conta, esteja ou não activa e confirmada | — |
| 400 | `email` nulo ou vazio | Indique o email. |
| 429 | mais de 3 pedidos por hora para o mesmo email, ou mais de 10 por minuto do mesmo IP (ver [Limites de pedidos](#limites-de-pedidos)) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |
| 503 | sem envio de email disponível | O envio de email não está disponível nesta instalação. |

- **Não enumera contas.** A resposta 202 é a mesma, com o mesmo corpo (vazio) e os mesmos cabeçalhos, para qualquer email. Só a conta **activa e com o email confirmado** recebe o link: para as outras não se gera token nem se envia nada.
- **Limite antes da procura.** O limite conta antes de procurar a conta, também para emails sem conta, por isso o 429 não revela nada. A chave é `email:{normalizado}` (o email em maiúsculas invariantes), no limitador público (`TentarEnvioPublico`). É a mesma chave que o registo público usa: os pedidos dos dois somam-se, no limite de 3 por hora. Não colide com `utilizador:{id:N}` nem com `{empresa:N}:{email}`, que estão noutros contadores.
- **Email que não se pesquisa** (ver [Entrar](#entrar)) responde 202 sem gastar o limite e sem enviar nada.
- **Tempo de resposta.** Só as contas válidas geram token e enfileiram o email, em microssegundos e sem rede; a procura na base corre para todos. É a decisão do [ADR 0021](../adr/0021-auto-registo-convites-e-email.md), que só exige que a resposta não espere pelo envio.
- O link é `{Email:UrlCliente}/palavra-passe/redefinir?utilizador={id}&token={token}`, com o `Email:UrlCliente` sem barra final e o token codificado. O link leva o `Id` do utilizador, nunca o email.
- O `recuperar` passa pelo CAPTCHA, se a distro registou um (ver [Limites de pedidos](#limites-de-pedidos)), antes do corpo.

**Redefinir.** `POST /v1/seguranca/autenticacao/redefinir`, com `PedidoConcluirRecuperacao` no corpo (`application/json`):

```json
{
  "utilizadorId": "<guid>",
  "token": "<token do link>",
  "palavraPasse": "<palavra-passe nova>"
}
```

| Estado | Quando | `detail` |
|---|---|---|
| 204 | token válido e palavra-passe aceite | — |
| 400 | token ou palavra-passe vazios; utilizador inexistente ou inactivo; token de outro utilizador, alterado, expirado ou já usado; token de outra finalidade, como o de confirmação do email | O link de recuperação é inválido ou expirou. |
| 400 | palavra-passe recusada pelas regras (ver [Palavra-passe](#palavra-passe)); só chega com token válido | as descrições do Identity, em português |
| 400 | corpo que não se consegue ler (ver [Erros](#erros)) | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| 409 | a conta mudou entretanto (concorrência) | A conta foi alterada entretanto. Tente de novo. |
| 429 | mais de 10 pedidos por minuto do mesmo IP (política `publico`) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |
| 503 | sem envio de email disponível | O envio de email não está disponível nesta instalação. |

- **Sempre a mesma resposta.** Os casos da primeira linha de 400 têm a mesma mensagem, para não dizer se o utilizador existe. A validação da palavra-passe só corre com um token válido: com token inválido, uma palavra-passe curta responde à mesma mensagem. O token continua a valer depois de uma palavra-passe recusada, e o mesmo link serve com outra palavra-passe.
- **Com sucesso,** a palavra-passe muda e o hash grava-se com o carimbo de segurança novo, num só `SaveChanges`. Ficam também:
  - a contagem de tentativas falhadas a zero e o bloqueio acabado: a conta fica desbloqueada;
  - a marca `mudarPalavraPasse` desligada: o utilizador escolheu a palavra-passe;
  - **todas as sessões terminadas**: o pedido é anónimo, não há uma sessão «actual» a poupar. Os tokens de acesso e de renovação anteriores respondem 401 (passo 1 do [tratamento do pedido](#tratamento-do-pedido)) ou recusam-se no `renovar`.
- A resposta 204 não traz tokens. O utilizador entra de novo com `entrar`.
- **A palavra-passe antiga não é recusada.** Quem a esqueceu pode voltar a escolhê-la. Ao contrário da [redefinição pelo administrador](#recuperação-de-uma-empresa), que a recusa, esta rota não compara com a actual.
- **Uso único.** O token fica ligado ao carimbo de segurança: depois de uma redefinição, o mesmo link responde 400. Dois pedidos com o mesmo link em simultâneo: um ganha, e o outro responde 400 (pelo carimbo) ou 409 (concorrência).
- **Validade.** O link vale 1 hora, e a validade mede-se como na [confirmação do email](#confirmação-do-email).
- **Avisos.** Com sucesso, o email confirmado recebe o aviso `palavra-passe-mudada` (ver [Avisos de segurança](#avisos-de-segurança)).
- **Auditoria.** Com sucesso, fica o evento `Seguranca.RecuperacaoConcluida`, com o utilizador como afectado, sem autor nem empresa, e o IP do pedido. Fica na mesma gravação da mudança; uma recusa não deixa evento.
- Os logs não trazem o token, o email nem o link.

## Avisos de segurança

Quando a palavra-passe de uma conta muda, o email da conta recebe um aviso. Há cinco caminhos, e cada um tem o seu aviso:

| Quem muda a palavra-passe | Pelo caminho | Aviso (`tipo`) | Para quem | Diz |
|---|---|---|---|---|
| o próprio utilizador | `POST eu/palavra-passe` | `palavra-passe-mudada` | o próprio | «A sua palavra-passe foi mudada.» |
| o próprio utilizador, numa conta sem palavra-passe | `POST eu/palavra-passe` | `palavra-passe-definida` | o próprio | «Foi definida uma palavra-passe na sua conta.» |
| o próprio utilizador | `DELETE eu/palavra-passe` | `palavra-passe-retirada` | o próprio | «A palavra-passe da sua conta foi retirada.» |
| quem tem o link | `POST autenticacao/redefinir` | `palavra-passe-mudada` | o utilizador do link | «A sua palavra-passe foi mudada.» |
| o administrador (da instalação ou de uma empresa) | `PUT utilizadores/{id}/palavra-passe` e `PUT acessos/{id}/palavra-passe` | `palavra-passe-redefinida` | o utilizador redefinido | «A sua palavra-passe foi redefinida por *nome de quem redefiniu*.» |

Todos os avisos dizem, no fim: «Se não foi você, recupere a palavra-passe e fale com o administrador.» Os avisos de chaves de acesso (`chave-acesso-registada` e `chave-acesso-removida`) não estão nesta tabela: têm as mesmas regras e estão em [Chaves de acesso](#chaves-de-acesso). Os de logins externos (`forma-entrada-associada` e `forma-entrada-removida`) também têm as mesmas regras, estão em [Logins externos](#logins-externos), e dizem o nome do fornecedor.

- **Só para email confirmado.** Uma conta com o email por confirmar não recebe aviso; a operação corre igual e responde como se o aviso existisse.
- **Sem envio, não se avisa.** Sem envio de email disponível (ver [criar uma distro](criar-uma-distro.md#email)), a mudança faz-se e nada se envia. Não há recusa por isso.
- **Sem link nem token.** Os avisos não trazem link, token, palavra-passe nem hash. O nome do utilizador e o de quem redefiniu vão codificados no HTML.
- **Pela fila de envio.** O aviso entra na fila em memória e só depois sai: a resposta não espera pelo envio. Se a fila estiver cheia, o aviso perde-se e fica um registo de aviso (`Warning`) com o tipo.
- **Limite.** Os avisos de palavra-passe não passam por limite de envio. O aviso de acesso recebido (`acesso-recebido`, ver [Convites](#convites)) passa, pelo limite do email da empresa.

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
- Os dois tokens levam a afirmação `momento_entrada`: o instante desta entrada, em segundos Unix UTC. Vai dentro do token, protegido pela Data Protection, por isso o cliente não a lê nem a forja. Ver [Sessão recente](#sessão-recente).

Recusas, todas em `ProblemDetails`:

| Estado | Quando | `detail` |
|---|---|---|
| 400 | `email` ou `palavraPasse` nulos ou vazios | Indique o email e a palavra-passe. |
| 401 | palavra-passe errada, email inexistente, utilizador inactivo, sem palavra-passe ou com a conta bloqueada | O email ou a palavra-passe estão errados, ou a conta está temporariamente bloqueada. |
| 429 | o IP tem 20 falhas na última hora, ou mais de 60 pedidos de autenticação no minuto (ver [Limites de pedidos](#limites-de-pedidos)) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |

Todos os 401 têm a mesma mensagem, para não revelar se o email existe, se a conta está inactiva ou bloqueada, nem se a palavra-passe está certa.

O 400 vem antes de qualquer contagem: um corpo sem email ou palavra-passe não ocupa lugar no contador de falhas. Com o IP travado, um pedido a 429 não verifica a palavra-passe, mesmo que esteja certa.

Um email que não se consegue pesquisar conta como inexistente: é o caso de um email que o normalizador do Identity não aceita (por exemplo, com `U+FFFE`) ou que tem `U+0000`, que o PostgreSQL não guarda em texto. A resposta é o mesmo 401, nos dois SGBD.

**Bloqueio.** A quinta falha seguida com a palavra-passe errada bloqueia a conta durante **15 minutos** (`BloqueadoAte`) e põe a contagem de falhas a zero. Uma entrada certa põe a contagem a zero. Durante o bloqueio, o endpoint não confere a palavra-passe: a resposta é a mesma com a palavra-passe certa ou errada, e a tentativa não muda o fim do bloqueio nem a contagem. Se a resposta dependesse da palavra-passe, quem bloqueasse a conta teria tentativas ilimitadas com confirmação. O bloqueio vale para todos os utilizadores.

**Tempo de resposta.** Quando não há palavra-passe para conferir (email inexistente, utilizador inactivo, sem palavra-passe ou com a conta bloqueada), o endpoint confere a palavra-passe recebida contra um hash fixo, para o tempo se aproximar do de uma palavra-passe errada. O hash fixo calcula-se no primeiro pedido que precisa dele, que por isso demora mais. Não há teste de tempos: não se afirma que os tempos sejam iguais.

### Entrar com chave de acesso

Entra-se com uma chave de acesso (passkey) registada na conta, sem palavra-passe. São duas rotas anónimas, com os limites de [Limites de pedidos](#limites-de-pedidos). Sem `Identidade:Passkeys:Dominio`, as duas respondem 404.

**Opções.** `POST /v1/seguranca/autenticacao/chave-acesso/opcoes`, sem corpo. Resposta `200`:

```json
{
  "opcoes": { "…": "opções de pedido WebAuthn" },
  "estado": "<estado de uso único>"
}
```

- `opcoes` são as opções de pedido da credencial, que o cliente passa ao navegador (`parseRequestOptionsFromJSON`). Não trazem `allowCredentials`: a conta ainda não é conhecida, e o navegador escolhe a chave. A verificação do utilizador é obrigatória e o tempo limite é de 5 minutos.
- `estado` vale **5 minutos** e usa-se uma só vez, na entrada. Não fica ligado a nenhum utilizador, e sem o autenticador da chave não serve de nada.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | — | — |
| 404 | sem `Identidade:Passkeys:Dominio` | Esta forma de entrar não está configurada nesta instalação. |
| 429 | mais de 60 pedidos de autenticação no minuto, do mesmo IP (ver [Limites de pedidos](#limites-de-pedidos)) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |

**Entrada.** `POST /v1/seguranca/autenticacao/chave-acesso`, com `PedidoEntrarChaveAcesso` no corpo (`application/json`):

```json
{
  "credencial": { "…": "credencial do navegador, como objecto JSON" },
  "estado": "<estado das opções>"
}
```

Com sucesso, a resposta é o `AccessTokenResponse` de `entrar`, do mesmo formato, e o `momento_entrada` é o instante desta entrada (ver [Sessão recente](#sessão-recente)).

| Estado | Quando | `detail` |
|---|---|---|
| 200 | asserção válida; `AccessTokenResponse` | — |
| 400 | `credencial` que não é um objecto, ou `estado` nulo ou vazio; não conta | Indique a credencial e o estado. |
| 400 | corpo que não se consegue ler (ver [Erros](#erros)) | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| 401 | qualquer falha da lista abaixo; conta para as falhas de entrada | A chave de acesso não foi aceite. |
| 404 | sem `Identidade:Passkeys:Dominio` | Esta forma de entrar não está configurada nesta instalação. |
| 415 | `Content-Type` que não é `application/json` | O corpo do pedido tem de ser application/json. |
| 429 | o IP tem 20 falhas na última hora, ou mais de 60 pedidos de autenticação no minuto (ver [Limites de pedidos](#limites-de-pedidos)) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |

Depois da validação do corpo (credencial em objecto e estado preenchido), toda a falha responde a mesma 401 e conta para o `falhas-entrada` do IP. A resposta não diz o motivo; o log diz só a categoria (ver **Logs**, abaixo). As falhas são:

- o estado expirado (5 minutos), alterado, de outro propósito (por exemplo, o do registo de chave) ou já usado;
- a credencial desconhecida ou já apagada, a assinatura errada, a origem fora de `Identidade:Passkeys:Origens`, o `userHandle` que não bate, ou uma credencial mal formada;
- a conta inactiva, ou uma chave que não é da conta a que a asserção aponta;
- um contador que não sobe (ver abaixo).

- **Uso único do estado.** O estado gasta-se só quando a asserção passa. Uma asserção falsa não o gasta, e conta como falha. Depois de uma entrada com sucesso, o mesmo estado responde 401.
- **Contador.** Um contador novo tem de ser maior do que o guardado na chave. A excepção é a chave que nunca teve contador (zero no guardado e no novo), que entra: as passkeys sincronizadas entre aparelhos costumam dar zero. Com sucesso, a chave guarda o contador, a marca de cópia, a verificação do utilizador e a data da última utilização.
- **Falhas de palavra-passe.** A entrada com chave não olha para o bloqueio da conta (`BloqueadoAte`) e não toca na contagem de falhas de palavra-passe. Por isso, uma conta bloqueada por palavra-passe entra com a chave, e as falhas aqui não a bloqueiam (ver [Entrar](#entrar)).
- **Palavra-passe temporária.** A entrada emite os tokens, mas a marca `MudarPalavraPasse` continua a valer em cada pedido: o utilizador só usa o que a [palavra-passe temporária](#palavra-passe-temporária) deixa.
- **Sem CAPTCHA.** A entrada com chave não passa pelo `IFiltroCaptcha`: uma asserção não se adivinha, e o `falhas-entrada` trava o abuso.
- **Estado por instância.** O registo dos estados usados fica em memória, como no registo de chaves; ver [criar uma distro](criar-uma-distro.md#formas-de-entrar).
- **Logs.** Cada 401 deixa um só registo, com a categoria: «credencial mal formada», «estado inválido», «asserção recusada», «origem recusada», «estado já usado», «conta que não pode entrar», «contador que não sobe» ou «corrida» (gravação concorrente, ou chave apagada entretanto). A origem recusada sai como aviso (`Warning`), as outras como informação (`Information`). O contador que não sobe aparece como «asserção recusada», porque o `PasskeyHandler` já o recusa; «contador que não sobe» só aparece numa corrida. Os registos não trazem o estado, a credencial, a asserção nem a origem.

## Entrar com um fornecedor

`POST /v1/seguranca/autenticacao/externo` troca o ID token de um fornecedor externo, com o nonce, pelos tokens do siGestão. É anónimo, tem o limite `autenticacao` e os de falhas de entrada (ver [Limites de pedidos](#limites-de-pedidos)), e não passa pelo CAPTCHA. O nonce vem de [Nonce de fornecedor externo](#nonce-de-fornecedor-externo).

Pedido (`application/json`), `PedidoEntrarExterno`:

```json
{
  "fornecedor": "Google",
  "token": "<ID token do fornecedor>",
  "nonce": "<nonce>",
  "nome": "<nome, opcional>"
}
```

- `fornecedor` é `Microsoft`, `Google`, `Apple` ou `Facebook`, com estas maiúsculas. Um nome fora da lista responde 400.
- `nome` é opcional, até 200 caracteres. A Apple só o dá no primeiro login, por isso o cliente deve enviá-lo quando o tem. Só se usa se a entrada levar ao [registo com um fornecedor](#registar-com-um-fornecedor); um login associado ignora-o. O conteúdo valida-se só na conclusão do registo.
- Com sucesso, a resposta é o `AccessTokenResponse` de `entrar`, do mesmo formato, e o `momento_entrada` é o instante desta entrada (ver [Sessão recente](#sessão-recente)).

Resposta `200` com o `AccessTokenResponse`, ou `202` com o token de registo, quando a entrada leva ao [registo com um fornecedor](#registar-com-um-fornecedor). Recusas, todas em `ProblemDetails`:

| Estado | Quando | `detail` | Conta para as falhas |
|---|---|---|---|
| 400 | `fornecedor`, `token` ou `nonce` nulos ou vazios; `token` com mais de 16 KiB ou `nonce` com mais de 1 KiB; fornecedor fora da lista; `nome` com mais de 200 caracteres | Indique o fornecedor, o token e o nonce. | não |
| 400 | corpo que não se consegue ler (ver [Erros](#erros)) | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. | não |
| 202 | não há login associado, o fornecedor garante o email, não há conta com esse email e o registo público está ligado (`Identidade:AutoRegisto`) | — (`RespostaRegistoExterno`, ver [Registar com um fornecedor](#registar-com-um-fornecedor)) | não |
| 401 | token ou nonce não aceites (assinatura, emissor, audiência, validade, nonce em falta, diferente, gasto ou não emitido), um token clássico do Facebook que o Graph recusa, ou um argumento que o `Core` recusa | O token do fornecedor não foi aceite. Peça um nonce novo e tente de novo. | sim |
| 401 | login associado removido; conta associada inactiva; ou não há login e nem a associação automática nem o registo se aplicam (ver abaixo) | Esta conta externa não está associada. Entre de outra forma e associe-a, ou registe-se. | sim |
| 404 | o fornecedor está desligado nesta instalação | Esta forma de entrar não está configurada nesta instalação. | não |
| 409 | a conta, o login ou o acesso mudou entre a leitura e a gravação, ou um par gravado em simultâneo, mesmo que já removido | A conta foi alterada entretanto. Tente de novo. | não |
| 503 | o fornecedor não responde: metadados ou chaves inacessíveis (sem configuração em cache), ou o Graph do Facebook com rede, tempo esgotado, 5xx, 407, 429, um erro passageiro ou resposta acima de 256 KiB | O fornecedor não respondeu. Tente de novo dentro de momentos. | não |
| 415 | `Content-Type` que não é `application/json` | O corpo do pedido tem de ser application/json. | não |
| 429 | o IP tem 20 falhas na última hora, ou mais de 60 pedidos de autenticação no minuto | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) | não |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. | não |

- **Metadados e chaves.** Sem configuração em cache, metadados ou chaves inacessíveis dão 503 e não gastam o nonce; o aviso diz o fornecedor e o tipo do erro, sem o URI. Com configuração em cache, uma renovação falhada não dá 503: valida-se com a configuração guardada. Um token ilegível, como `lixo` ou `a.b.c`, dá 401 sem descarregar nada. **Limite conhecido:** com a configuração em cache antiga e as chaves do fornecedor já rodadas, um token bom continua a dar 401.
- **Nonce.** Um token recusado não gasta o nonce, e um 400, um 404 ou um 503 do fornecedor nem chegam a validá-lo. Mas um token válido gasta-o logo, seja qual for a resposta depois: o 200, o 202, o 401 de conta não associada e o 409. Por isso, para tentar outra vez com um token que passou a validação, o cliente pede um nonce novo. O 409 pede-o sempre.
- **Corrida.** O 409 vem de uma alteração simultânea da conta ou de um par que outro pedido acabou de gravar, mesmo que já o tenha removido. A entrada nunca reactiva um login removido: a linha mantém o dono e o `RemovidoEm`. A entrada limpa o estado da base antes de responder, e não conta como falha. Outra falha de gravação, sem o par gravado, segue como erro do servidor.
- **Facebook.** O Facebook aceita o token de acesso clássico ou o ID token do Limited Login (iOS). O caminho escolhe-se pela forma do token: um JWT compacto valida-se por OIDC, com nonce, como a Microsoft, a Google e a Apple (ver [Facebook Limited Login](criar-uma-distro.md#facebook-limited-login-ios)); qualquer outro texto valida-se no Graph (ver [Facebook clássico](criar-uma-distro.md#facebook-clássico)). Um token clássico que o Graph recusa responde 401 com a mesma mensagem de token recusado, e um Graph que não responde, ou que responde com um erro passageiro, dá 503. O Limited Login dá 503 só se os metadados ou as chaves dele não chegarem à instalação; os erros do token dele dão 401. Os dois tokens dão o mesmo login «Facebook», porque o `sub` do Limited Login é tratado como o `id` do clássico. Sem login associado, o Facebook responde 401 e nunca regista nem associa sozinho, nos dois tokens, porque não garante o email (ver [Associação automática](#associação-automática)). O 404 só vale para um fornecedor que a instalação não configurou.

### Associação automática

Com o login já associado, a entrada entra com a conta dele. Sem login associado, o fornecedor pode associar o login a uma conta, desde que garanta que o email é do titular (regra P6):

1. **Login associado.** O par do fornecedor e do identificador da conta externa (`sub`; na Microsoft, `tid` e `oid`) procura-se, também nos logins removidos. Se o login estiver activo e a conta do dono puder entrar, entra-se e a última utilização grava-se. Se estiver removido, ou a conta do dono estiver inactiva, responde 401 e nada se associa: um login removido só volta pela associação manual (ver [Logins externos](#logins-externos)).
2. **Sem login associado, com email garantido.** A conta é a do email do token, pesquisada como em [Email](#email). Associa-se o login e entra-se, e a conta recebe o aviso `forma-entrada-associada`, com o nome do fornecedor (ver [Avisos de segurança](#avisos-de-segurança)). A associação só se faz com a conta com o email confirmado e que pode entrar.
3. **Sem conta para o email**, com o `Identidade:AutoRegisto` ligado, responde 202 e leva ao [registo com um fornecedor](#registar-com-um-fornecedor). Com o registo desligado, responde 401 com a mensagem de conta não associada.
4. **Em qualquer outro caso** sem login associado, responde 401 com a mensagem de conta não associada, e não diz porquê: com o email por confirmar, sem garantia do email, ou com o email que não se pesquisa.

O email é garantido assim, por fornecedor, com a afirmação `email` do token:

- **Google:** `email_verified` verdadeiro, e o domínio do email (depois do último `@`) igual a `gmail.com` ou à afirmação `hd` (sem distinguir maiúsculas).
- **Apple:** `email_verified` verdadeiro.
- **Microsoft:** `xms_edov` verdadeiro.
- **Facebook:** nunca.

«Verdadeiro» é o booleano `true` ou o texto `"true"`, sem distinguir maiúsculas, porque a Apple manda texto. Sem a afirmação `email`, não há garantia.

- **Bloqueio e palavra-passe.** Como a entrada com chave de acesso, a entrada com fornecedor não olha para o bloqueio (`BloqueadoAte`) e não toca na contagem de falhas de palavra-passe: uma conta bloqueada entra com o fornecedor. A palavra-passe temporária continua a valer em cada pedido (ver [Palavra-passe temporária](#palavra-passe-temporária)).
- **Falhas de entrada.** A reserva faz-se depois das validações do pedido e antes de validar o token. Conta cada 401 das duas linhas acima; um 200, um 202, um 400, um 404, um 409, um 415, um 429 e um 503 não contam. Com 20 falhas na última hora, o pedido responde 429 sem validar o token, mesmo que esteja certo.
- **Logs.** Os avisos de 503 dizem o fornecedor e o tipo do erro; os de recusa do Graph dizem o estado HTTP e o código. Nenhum traz o token, o nonce, a chave do fornecedor, o URI nem a mensagem do Graph. Um token que o OIDC recusa não deixa registo.

## Registar com um fornecedor

Quem não tem conta, e cujo email o fornecedor garante, cria a conta com o fornecedor, sem palavra-passe. É o registo público de [Registo público](#registo-público), com o token do fornecedor no lugar do link por email, e só existe com `Identidade:AutoRegisto=true`. Com o registo desligado, a entrada responde 401 como antes.

**Quando há registo.** `POST /v1/seguranca/autenticacao/externo` responde 202 só quando se cumprem todas estas condições:

- não há login associado para o par do fornecedor e do identificador da conta externa, nem removido;
- o fornecedor garante o email (ver [Entrar com um fornecedor](#entrar-com-um-fornecedor));
- o email pesquisa-se e não tem conta;
- `Identidade:AutoRegisto` está ligado.

**Quando não há registo.** A entrada responde 401 com a mensagem de conta não associada, e nada se grava, nos casos seguintes: login removido (um login removido nunca regista nem se reactiva); conta com o email por confirmar, ou que não pode entrar (essa conta segue para a associação automática, que também recusa); fornecedor que não garante o email, como o Facebook, que nunca o garante.

**O 202.** Corpo `RespostaRegistoExterno` (`application/json`):

```json
{
  "token": "<token do registo com o fornecedor>",
  "email": "<email garantido pelo fornecedor>",
  "nome": "<nome do pedido de entrada, ou null>"
}
```

- `email` é o do token do fornecedor. `nome` é o campo `nome` do pedido de entrada, se o cliente o mandou, e `null` se não.
- `token` vale **24 horas**, é protegido pela Data Protection com um propósito próprio, e não serve para o link do email nem o do email serve aqui. Leva o email, o fornecedor, o identificador da conta externa e o nome. Não se vê em claro.
- O 202 não envia email, não grava nada e não conta nas falhas de entrada. Um token válido gasta o nonce, como em qualquer resposta depois da validação (ver [Nonce](#entrar-com-um-fornecedor)).
- O cliente mostra o formulário com o email e o nome já preenchidos, e pede os dados da empresa.

**Concluir.** `POST /v1/seguranca/registo/concluir` com o token do fornecedor, sem palavra-passe:

```json
{
  "token": "<token do registo com o fornecedor>",
  "nome": "<nome, opcional>",
  "nomeEmpresa": "<nome da empresa>",
  "pais": "MZ",
  "numeroFiscal": "<número fiscal>",
  "fuso": "Africa/Maputo"
}
```

- A conclusão tenta primeiro o token do link do email, com o caminho de sempre, que exige palavra-passe. Se esse não abre, tenta o do fornecedor. Se nenhum abre, responde 400.
- Com o token do fornecedor, a palavra-passe não se aceita: se vier `palavraPasse`, responde 400. A conta nasce sem palavra-passe, e quem a quiser define-a depois em `eu/palavra-passe` (ver [Definir a palavra-passe](#definir-a-palavra-passe)).
- **Origem do nome.** Vale o `nome` do pedido de conclusão, se vier; senão, o `nome` do token, que veio do pedido de entrada. Se nenhum dos dois vier, responde 400.
- Com sucesso, numa só transacção, criam-se a conta, confirmada e sem palavra-passe, o login externo do fornecedor com o email, a empresa, o perfil Administrador e o acesso. Responde **200** com o `AccessTokenResponse`, como no registo com link.
- Um token do fornecedor não é de uso único. Depois de uma conclusão com sucesso, outra igual responde 409, pelo email ou pelo login.

| Estado | Quando | `detail` |
|---|---|---|
| 400 | token do fornecedor com `palavraPasse` | O registo com um fornecedor não leva palavra-passe. |
| 400 | token do fornecedor sem nome, no pedido nem no token, ou com dados da empresa em falta | Indique o nome e os dados da empresa (nome, país, número fiscal e fuso). |
| 400 | token que não abre nem como link do email nem como token do fornecedor (alterado, expirado ou de outro propósito) | O link de registo é inválido ou expirou. |
| 400 | token de registo com o fornecedor Facebook, que o registo nunca emite (um token forjado fecha-se assim, antes do 404 e do limite) | O link de registo é inválido ou expirou. |
| 404 | o token é do fornecedor e esse fornecedor está desligado nesta instalação | Esta forma de entrar não está configurada nesta instalação. |
| 409 | já existe conta com este email (criada depois do 202, ou numa corrida) | Já existe uma conta com este email: entre, ou recupere a palavra-passe. |
| 409 | já existe login deste fornecedor e desta conta externa, activo ou removido (associado a outra conta, ou gravado entretanto) | Esta conta externa já foi associada a uma conta. Entre de outra forma. |
| 429 | o IP já concluiu `Identidade:RegistosPorIpPorDia` registos nas últimas 24 horas (com `Retry-After`) | Demasiados pedidos. Tente de novo mais tarde. |

- **Nada fica gravado numa recusa.** A conta, a empresa e o login voltam atrás, incluindo nos 409.
- **O login removido não volta.** Um login removido da mesma conta externa responde 409, e a linha fica removida, com o dono antigo.
- **Limite.** Os registos com um fornecedor contam no mesmo `Identidade:RegistosPorIpPorDia` do registo com link, e só os 200 gastam o lugar.
- **Ordem das recusas:** token (400) → palavra-passe com token do fornecedor (400) → nome e dados da empresa (400) → fornecedor desligado (404) → limite do IP (429) → empresa (409) → conta ou login (409).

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
| 429 | mais de 60 pedidos de autenticação no minuto, do mesmo IP (ver [Limites de pedidos](#limites-de-pedidos)) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |

A validade é medida pelo `TimeProvider` do contentor. A renovação não pede palavra-passe.

A renovação copia o `momento_entrada` do token de renovação para os tokens novos e **não o refresca** (ver [Sessão recente](#sessão-recente)).

A renovação **não anula** o token de renovação anterior: esse continua a valer até expirar ou até mudar o carimbo de segurança. Um token de acesso de utilizador inactivo ou com carimbo mudado é recusado no pedido seguinte, pelo passo 1 do [tratamento do pedido](#tratamento-do-pedido).

## Sessão recente

Um endpoint que exige sessão recente responde 403 «Entre de novo para continuar.» quando o token não tem entrada recente: o `momento_entrada` tem mais de **10 minutos**, ou o token não o tem.

- **O momento é o da entrada.** Conta a partir da emissão de tokens que não é uma renovação: `entrar`, a entrada com chave de acesso, a entrada com um fornecedor externo, a conclusão do registo (`registo/concluir`), a aceitação de um convite com conta nova (`convites/aceitar`) e a mudança da palavra-passe (`eu/palavra-passe`, com a actual). Definir e retirar a palavra-passe não são entrar: copiam o momento, não o refrescam (ver [Formas de entrar da conta](#formas-de-entrar-da-conta)).
- **A renovação não refresca.** Passados 10 minutos, `renovar` dá tokens novos com o mesmo `momento_entrada`, e o 403 continua. Para o recuperar, o utilizador entra de novo com `entrar`.
- **Sem a afirmação, 403.** Um token sem `momento_entrada`, por exemplo um emitido antes desta versão, responde 403 do mesmo modo, e a renovação não lhe põe um.
- **Ordem.** O 403 vem depois de o utilizador ser válido (401) e da palavra-passe temporária (403), e antes do `X-Empresa`.
- **Interna.** A exigência (`ExigeSessaoRecente`) é `internal`. Usam-na o `DELETE eu/palavra-passe`, as rotas de [chaves de acesso](#chaves-de-acesso) que registam e apagam, e as de [logins externos](#logins-externos) que associam e removem. A definição da palavra-passe em `eu/palavra-passe` confere a mesma regra no código (`PedidoMiddleware.EntrouHaPouco`), só para a conta sem palavra-passe.

## Formas de entrar

`GET /v1/seguranca/autenticacao/metodos` é anónimo e não tem corpo. Diz que formas de entrar a instalação tem configuradas. Tem o limite `metodos`: 60 pedidos por minuto e por IP, com contador próprio, que não é o de `autenticacao`. Por isso não gasta o de `entrar`, `renovar`, das rotas de [entrada com chave de acesso](#entrar-com-chave-de-acesso) nem da [entrada com um fornecedor externo](#entrar-com-um-fornecedor) (ver [Limites de pedidos](#limites-de-pedidos)). Ao passar o limite, responde 429 com `Retry-After`.

Resposta `200`:

```json
{
  "palavraPasse": true,
  "chavesAcesso": true,
  "fornecedores": [
    { "fornecedor": "Microsoft", "clientIds": ["<guid>"] },
    { "fornecedor": "Facebook", "clientIds": ["<app id>"] }
  ]
}
```

- `palavraPasse` é sempre `true`. `chavesAcesso` é `true` quando `Identidade:Passkeys:Dominio` está configurado. É um booleano: as chaves de cada utilizador estão em [Formas de entrar da conta](#formas-de-entrar-da-conta).
- `fornecedores` traz só os configurados, pela ordem Microsoft, Google, Apple e Facebook. Cada um traz os `clientIds` que a instalação aceita: o client ID da Microsoft, os da Google e da Apple, e o `AppId` do Facebook.
- **Nunca traz segredos.** O `AppSecret` do Facebook não sai na resposta.
- Sem nenhuma forma configurada: `palavraPasse` `true`, `chavesAcesso` `false` e `fornecedores` vazio.

**Forma não configurada.** Um endpoint que exige uma forma de entrar (`ExigeFormaEntrada`, `internal`) responde 404 «Esta forma de entrar não está configurada nesta instalação.» quando ela não está configurada. Não exige autenticação. Usam-no as rotas de [chaves de acesso](#chaves-de-acesso) e as de [entrada com chave de acesso](#entrar-com-chave-de-acesso).

## Nonce de fornecedor externo

`POST /v1/seguranca/autenticacao/externo/nonce`, sem corpo. É anónimo e tem o limite `autenticacao` (ver [Limites de pedidos](#limites-de-pedidos)). O cliente pede o nonce, passa-o ao fornecedor (Microsoft, Google ou Apple) e devolve-o com o ID token que o fornecedor emitir. No token clássico do Facebook, o nonce não vai no token: o cliente envia-o junto com o token no pedido. O ID token do Limited Login traz o nonce, como os outros fornecedores OIDC.

Resposta `200`:

```json
{
  "nonce": "<nonce>"
}
```

| Estado | Quando | `detail` |
|---|---|---|
| 200 | pelo menos um fornecedor externo configurado; `RespostaNonceExterno` | — |
| 404 | nenhum fornecedor externo configurado | Esta forma de entrar não está configurada nesta instalação. |
| 429 | mais de 60 pedidos de autenticação no minuto, do mesmo IP | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |

- **Validade.** O nonce vale **10 minutos**.
- **Uso único.** O nonce gasta-se só quando um ID token válido o apresenta. Um token recusado (assinatura, emissor, audiência, validade, nonce em falta ou diferente) não o gasta, e o cliente pode tentar de novo com outro token dentro dos 10 minutos. Um nonce gasto ou expirado não serve.
- **Afirmação `nonce` do token.** Pode trazer o nonce tal como veio, ou o seu SHA-256 em hexadecimal, sem distinguir maiúsculas. A Apple pede o hash no fluxo nativo.
- **Facebook.** Com só o Facebook configurado, a rota responde 200. No token clássico do Facebook o nonce é obrigatório, mas não vai no token, que não traz a afirmação `nonce`: o nonce gasta-se só com um token que o Graph aceita. No ID token do Limited Login o nonce vai no token, e valida-se como nos outros OIDC.
- **Por instância.** O registo dos nonces gastos fica em memória, por instância, como o das chaves de acesso (ver [criar uma distro](criar-uma-distro.md#formas-de-entrar)).
- **Onde se usa.** Esta rota só emite o nonce. A associação de um login externo à conta está em [Logins externos](#logins-externos), e a entrada com um fornecedor em [Entrar com um fornecedor](#entrar-com-um-fornecedor).

## Administrador da instalação

Seis rotas, só para o administrador da instalação (`.ExigeAdministradorInstalacao()`). Um utilizador sem a marca recebe 403 «Só um administrador da instalação pode fazer este pedido.», sem `X-Empresa` ou com o de uma empresa a que tem acesso; um `X-Empresa` inválido ou de outra empresa é recusado antes, como na [tabela do tratamento do pedido](#tratamento-do-pedido). Nenhuma exige empresa.

| Método e rota | Faz | Sucesso |
|---|---|---|
| `GET /v1/seguranca/empresas` | Lista todas as empresas, por nome e id | 200, lista de `RespostaEmpresa` |
| `POST /v1/seguranca/empresas` | Cria a empresa, o perfil Administrador e o acesso do utilizador indicado | 201, `RespostaEmpresa` |
| `GET /v1/seguranca/utilizadores` | Lista todos os utilizadores, por nome e id, sem segredos | 200, lista de `RespostaUtilizador` |
| `POST /v1/seguranca/utilizadores` | Cria o utilizador com palavra-passe temporária | 201, `RespostaUtilizador` |
| `PUT /v1/seguranca/utilizadores/{id}` | Altera o nome, o estado activo e a marca de administrador | 200, `RespostaUtilizador` |
| `PUT /v1/seguranca/utilizadores/{id}/palavra-passe` | Redefine a palavra-passe (ver [Recuperação de uma empresa](#recuperação-de-uma-empresa)) | 200, `RespostaUtilizador` |

As listas não têm paginação. O 201 não traz `Location`, porque ainda não há leitura por id.

DTO (camelCase):

- `PedidoCriarEmpresa`: `nome`, `pais`, `numeroFiscal`, `fuso` (IANA, por exemplo `Africa/Maputo`) e `administradorId`, o utilizador que fica Administrador da empresa.
- `RespostaEmpresa`: `id`, `nome`, `pais`, `numeroFiscal`, `fuso` e `versao`.
- `PedidoCriarUtilizador`: `nome`, `email`, `palavraPasse` e `administradorInstalacao`.
- `PedidoAlterarUtilizador`: `nome`, `activo`, `administradorInstalacao` e `versao`, a versão lida no `GET`.
- `PedidoRedefinirPalavraPasse`: `palavraPasse`.
- `RespostaUtilizador`: `id`, `nome`, `email`, `activo`, `administradorInstalacao`, `mudarPalavraPasse` e `versao`. Não traz hash, carimbo de segurança nem tentativas falhadas.

| Rota | Estado | Quando | `detail` |
|---|---|---|---|
| `POST empresas` | 400 | campo nulo | Indique o nome, o país, o número fiscal e o fuso. |
| `POST empresas` | 400 | a `Empresa` recusa os dados | a mensagem do construtor, sem o nome do parâmetro |
| `POST empresas` | 404 | `administradorId` não existe | O utilizador não existe. |
| `POST empresas` | 409 | já há empresa com o mesmo país e número fiscal (sem distinguir maiúsculas) | Já existe uma empresa com este número fiscal neste país. |
| `POST utilizadores` | 400 | campo nulo | Indique o nome, o email e a palavra-passe. |
| `POST utilizadores` | 400 | o `Utilizador` recusa o nome ou o email (por exemplo, U+0000) | a mensagem do construtor, sem o nome do parâmetro |
| `POST utilizadores` | 400 | email que o Identity não aceita | O email é inválido. (sem ecoar o email) |
| `POST utilizadores` | 400 | palavra-passe recusada pelas regras (ver [Palavra-passe](#palavra-passe)) | as descrições do Identity, em português |
| `POST utilizadores` | 409 | email já existe (sem distinguir maiúsculas) | Já existe um utilizador com este email. |
| `PUT utilizadores/{id}` | 400 | nome nulo | Indique o nome. |
| `PUT utilizadores/{id}` | 400 | nome recusado pelo `Utilizador` | a mensagem do construtor, sem o nome do parâmetro |
| `PUT utilizadores/{id}` | 404 | o utilizador não existe | O utilizador não existe. |
| `PUT utilizadores/{id}` | 409 | desactivar ou tirar a marca ao último administrador activo | A instalação tem de ficar com pelo menos um administrador activo. |
| `PUT utilizadores/{id}` | 409 | `versao` diferente da actual | O utilizador foi alterado entretanto; leia-o de novo. |
| `PUT utilizadores/{id}/palavra-passe` | 400 | palavra-passe nula ou vazia | Indique a palavra-passe. |
| `PUT utilizadores/{id}/palavra-passe` | 400 | palavra-passe igual à actual | A palavra-passe nova tem de ser diferente da actual. |
| `PUT utilizadores/{id}/palavra-passe` | 400 | palavra-passe recusada pelas regras | as descrições do Identity, em português |
| `PUT utilizadores/{id}/palavra-passe` | 404 | o utilizador não existe | O utilizador não existe. |
| `PUT utilizadores/{id}/palavra-passe` | 409 | a versão mudou entretanto | O utilizador foi alterado entretanto; leia-o de novo. |

Um corpo que não se consegue ler responde como em [Erros](#erros).

**Empresa, perfil e acesso num só pedido.** `POST empresas` faz as três gravações numa transacção, dentro de `CreateExecutionStrategy().ExecuteAsync`: a estratégia repete a transacção inteira numa falha transitória. Em cada tentativa, a `Empresa` é construída e gravada com um contexto sem empresa activa, mesmo que o pedido traga `X-Empresa`. Depois, o perfil Administrador e o acesso de `administradorId` são gravados com um contexto dessa empresa, na mesma ligação e transacção, como o `Semeador`. Se o utilizador indicado não existir, a transacção desfaz-se e nada fica gravado.

- Se a base falhar com um erro que não é de concorrência, a transacção desfaz-se e o pedido relê a empresa fora da transacção. Se já existir uma com o mesmo número fiscal (outro pedido ganhou a corrida), responde 409; senão a excepção sobe e o pedido responde 500.
- **Tecto aceite:** se um commit falhar de forma transitória depois de a base ter gravado, a repetição encontra a empresa já criada e responde 409 a uma empresa que existe. Evita-se com uma verificação depois do commit, que esta fase não faz.

**Utilizador.** `POST utilizadores` cria o utilizador com a marca `mudarPalavraPasse` ligada: entra com a palavra-passe indicada e tem de a mudar antes de usar o resto (ver [Palavra-passe temporária](#palavra-passe-temporária)). Não tem transacção explícita: a única gravação já corre na estratégia do EF. Dois pedidos com o mesmo email em simultâneo: o que perde relê o email e responde 409.

`PUT utilizadores/{id}` exige `activo`, `administradorInstalacao` e `versao` no corpo: sem um deles, responde 400 como um corpo que não se consegue ler, em vez de assumir `false` ou 0. Usa a `versao` como controlo de concorrência, e a alteração corre numa transacção dentro da estratégia. Desactivar um utilizador termina as sessões no pedido seguinte (passo 1 do [tratamento do pedido](#tratamento-do-pedido)).

A palavra-passe não volta em nenhuma resposta nem nos logs.

## Recuperação de uma empresa

Quando um utilizador perde a palavra-passe ou fica bloqueado, o administrador da instalação redefine-a com `PUT /v1/seguranca/utilizadores/{id}/palavra-passe`, com a palavra-passe nova no campo `palavraPasse`. Quem tem `Utilizadores.RedefinirPalavraPasse` numa empresa redefine a de quem tem acesso a ela pela rota de acessos (ver [Acessos e redefinição](#acessos-e-redefinição)).

- A redefinição serve para qualquer conta, com ou sem empresa, administrador de empresa ou não, bloqueada ou não. É de propósito: é o caminho de recuperação.
- A palavra-passe tem de passar as regras de [Palavra-passe](#palavra-passe). Se não passar, responde 400 com as descrições do Identity, e nada muda.
- Uma palavra-passe igual à actual responde 400 «A palavra-passe nova tem de ser diferente da actual.», e nada muda: quem conhecia a antiga não pode continuar a entrar. A verificação não conta como tentativa falhada.
- Com sucesso, a palavra-passe nova fica com a marca `mudarPalavraPasse` ligada, a contagem de tentativas falhadas volta a zero e o bloqueio acaba. Ou seja, a conta fica desbloqueada.
- A gravação muda o carimbo de segurança e faz-se num só `SaveChanges`: as sessões do utilizador terminam, e os tokens anteriores respondem 401 no pedido seguinte.
- Se a versão do utilizador mudou entretanto, responde 409 «O utilizador foi alterado entretanto; leia-o de novo.», e nada muda.
- O utilizador entra com a palavra-passe temporária (`entrar` responde 200) e só usa as rotas de `eu` até a mudar. A palavra-passe antiga deixa de entrar.
- Com sucesso, o email confirmado recebe o aviso `palavra-passe-redefinida`, com o nome de quem redefiniu (ver [Avisos de segurança](#avisos-de-segurança)).
- **Auditoria.** Com sucesso, fica o evento `Seguranca.PalavraPasseRedefinida`, com o utilizador como afectado e o administrador como autor. A empresa fica nula, mesmo com `X-Empresa`. Uma recusa não deixa evento.
- A API não envia a palavra-passe temporária a ninguém. Quem a define comunica-a ao utilizador por outro canal.

## Empresa actual, permissões e perfis

Sete rotas, todas da empresa do cabeçalho `X-Empresa`. Sem o cabeçalho respondem 400, e sem acesso à empresa 403 (passos 3 e 5 do [tratamento do pedido](#tratamento-do-pedido)).

### Empresa actual

- `GET /v1/seguranca/empresas/actual` exige só `X-Empresa`: qualquer acesso à empresa serve. Resposta `200` com `RespostaEmpresa`.
- `PUT /v1/seguranca/empresas/actual` exige a permissão `Empresa.Alterar`. Pedido (`PedidoAlterarEmpresa`): `nome`, `fuso` e `versao`, a versão lida no `GET`. Muda só o nome e o fuso; o país e o número fiscal não mudam. Resposta `200` com `RespostaEmpresa`, com a `versao` nova.

| Estado | Quando | `detail` |
|---|---|---|
| 400 | `nome` ou `fuso` nulo | Indique o nome e o fuso. |
| 400 | nome ou fuso recusado pela `Empresa` | a mensagem da `Empresa`, sem o nome do parâmetro |
| 403 | sem a permissão `Empresa.Alterar` | O seu perfil nesta empresa não tem a permissão «Empresa.Alterar». |
| 409 | `versao` diferente da actual, ou a empresa mudou entre a leitura e a gravação | A empresa foi alterada entretanto; leia-a de novo. |

### Permissões

`GET /v1/seguranca/permissoes` exige só `X-Empresa`. Resposta `200` com a lista de `RespostaPermissao` (`codigo` e `descricao`), pela ordem do catálogo.

### Perfis

As quatro rotas de perfis exigem a permissão `Perfis.Gerir`. DTO (camelCase):

- `PedidoCriarPerfil`: `nome` e `permissoes`, a lista de códigos.
- `PedidoAlterarPerfil`: `nome`, `permissoes` e `versao`, a versão lida no `GET`.
- `RespostaPerfil`: `id`, `nome`, `administrador`, `permissoes` (códigos por ordem ordinal) e `versao`.

`versao` começa em 1 e sobe em cada alteração do perfil, também quando só mudam as permissões.

- `GET /v1/seguranca/perfis` devolve os perfis da empresa, por nome, também os que não cabem nas permissões de quem pede (a listagem não aplica o «sem escalada»). O perfil Administrador traz `administrador: true` e todos os códigos do catálogo, porque é o que o perfil permite; não tem linhas de permissões.
- `POST /v1/seguranca/perfis` cria o perfil e responde `201` com `RespostaPerfil`.
- `PUT /v1/seguranca/perfis/{id}` altera o nome e as permissões, com a `versao` lida, e responde `200` com `RespostaPerfil`. Substitui o conjunto de permissões inteiro.
- `DELETE /v1/seguranca/perfis/{id}` apaga o perfil e as suas permissões e responde `204`, sem corpo. Um perfil com acessos ou com convites pendentes não se apaga; os convites aceites e cancelados ficam sem perfil.

Um perfil de outra empresa responde 404, como um que não existe: a API não distingue os dois casos.

**Sem escalada.** Quem pede só cria, altera ou apaga um perfil se as permissões dele couberem nas permissões de quem pede. Para a alteração, confere-se o perfil antes e depois da mudança. A recusa é 403 «O perfil não cabe nas suas permissões.». Exemplo: um autor com `Perfis.Gerir` e `Empresa.Alterar` pode criar um perfil com as suas duas permissões, mas não com `Acessos.Gerir`. Também não acrescenta `Acessos.Gerir` a um perfil, e não altera um perfil que já a tem, mesmo que a retire na mesma alteração. Um perfil que cabe no autor pode ficar com menos permissões, por exemplo sem `Empresa.Alterar`.

**Ordem das recusas.** Cada pedido confere a ordem abaixo e para na primeira que se aplica. No `POST`, o código desconhecido é 400 antes do «não cabe», porque o catálogo valida-se ao construir o perfil.

- `PUT`: corpo (400) → existência (404) → Administrador (409) → não cabe antes (403) → `versao` (409) → dados (400) → não cabe depois (403) → nome repetido (409).
- `DELETE`: existência (404) → Administrador (409) → não cabe (403) → em uso, com acessos ou convites pendentes (409). Não tem corpo nem `versao`; se o perfil mudar entre a leitura e o apagamento, responde 409 «O perfil foi alterado entretanto; leia-o de novo.».
- `POST`: corpo (400) → dados (400) → não cabe (403) → nome repetido (409).

| Rota | Estado | Quando | `detail` |
|---|---|---|---|
| `GET perfis`, `POST perfis`, `PUT perfis/{id}`, `DELETE perfis/{id}` | 403 | sem `Perfis.Gerir` | O seu perfil nesta empresa não tem a permissão «Perfis.Gerir». |
| `POST perfis` | 400 | `nome` ou `permissoes` nulo | Indique o nome e as permissões. |
| `POST perfis`, `PUT perfis/{id}` | 400 | nome recusado pelo `Perfil` (vazio, com mais de 100 caracteres, com espaço no início ou no fim, com U+0000, ou «Administrador») | a mensagem do `Perfil`, sem o nome do parâmetro |
| `POST perfis`, `PUT perfis/{id}` | 400 | código fora do catálogo ou repetido | a mensagem do `Perfil` com o código enviado (por exemplo, «A permissão «X» não existe no catálogo.») |
| `POST perfis` | 403 | o perfil não cabe nas permissões do autor | O perfil não cabe nas suas permissões. |
| `POST perfis`, `PUT perfis/{id}` | 409 | nome já usado noutro perfil da empresa (a comparação segue a colação do SGBD) | Já existe um perfil com este nome nesta empresa. |
| `PUT perfis/{id}` | 400 | `nome` ou `permissoes` nulo | Indique o nome e as permissões. |
| `PUT perfis/{id}`, `DELETE perfis/{id}` | 404 | o perfil não existe ou é de outra empresa | O perfil não existe. |
| `PUT perfis/{id}`, `DELETE perfis/{id}` | 409 | o perfil é o Administrador | O perfil Administrador não se altera nem se apaga. |
| `PUT perfis/{id}`, `DELETE perfis/{id}` | 403 | o perfil não cabe nas permissões do autor; no `PUT`, também depois da mudança | O perfil não cabe nas suas permissões. |
| `PUT perfis/{id}` | 409 | `versao` diferente da actual, ou o perfil mudou entre a leitura e a gravação | O perfil foi alterado entretanto; leia-o de novo. |
| `DELETE perfis/{id}` | 409 | o perfil tem acessos | O perfil está em uso: mude ou retire os acessos que o usam antes de o apagar. |
| `DELETE perfis/{id}` | 409 | o perfil tem convites pendentes, também expirados | O perfil tem convites pendentes: cancele-os antes de o apagar. |
| `DELETE perfis/{id}` | 409 | o perfil mudou entre a leitura e o apagamento | O perfil foi alterado entretanto; leia-o de novo. |

Um corpo que não se consegue ler, ou sem `versao` no `PUT`, responde como em [Erros](#erros).

## Acessos e redefinição

Cinco rotas, todas da empresa do cabeçalho `X-Empresa`. As quatro de acessos exigem a permissão `Acessos.Gerir`; a redefinição exige `Utilizadores.RedefinirPalavraPasse`. Sem o cabeçalho respondem 400, e sem acesso à empresa 403 (passos 3 e 5 do [tratamento do pedido](#tratamento-do-pedido)).

### Acessos

- `GET /v1/seguranca/acessos` devolve os acessos da empresa, por nome do utilizador, com o perfil de cada um. Traz todos, também os que não cabem nas permissões de quem pede (como o `GET perfis`). Exige `Acessos.Gerir`: quem só tem `Utilizadores.RedefinirPalavraPasse` não lista os acessos, e é daqui que vem o `id` que a redefinição pede. Por isso um perfil «IT» tem as duas permissões.
- `POST /v1/seguranca/acessos` dá a um utilizador, pelo email, acesso à empresa com um perfil. Responde 201 com `RespostaAcesso`, sem `Location`. Com envio de email e conta com o email confirmado, envia o aviso `acesso-recebido` depois de gravar (ver [Convites](#convites)); com o limite do email esgotado, dá o acesso na mesma e só regista o aviso em falta, sem recusar.
- `PUT /v1/seguranca/acessos/{id}` muda o perfil do acesso, com a `versao` lida. Responde 200 com `RespostaAcesso`.
- `DELETE /v1/seguranca/acessos/{id}` retira o acesso. Responde 204, sem corpo.

DTO (camelCase):

- `PedidoDarAcesso`: `email` e `perfilId`.
- `PedidoMudarAcesso`: `perfilId` e `versao`, a versão do acesso lida na última resposta.
- `RespostaAcesso`: `id`, `utilizadorId`, `nome`, `email`, `perfilId`, `perfil`, `administrador` e `versao`, que sobe em cada mudança de perfil.

Um corpo sem `perfilId`, ou sem `versao` no `PUT`, responde 400 como em [Erros](#erros). O `DELETE` não tem corpo nem `versao`.

**Sem escalada.** Quem pede só dá, muda ou retira um acesso se o perfil couber nas permissões dele. Um perfil cabe no autor se o autor for Administrador, ou se o perfil não for o Administrador e todos os seus códigos estiverem nos do autor. A regra vale também para o acesso do próprio autor. Exemplo: um «IT» com `Acessos.Gerir` e `Utilizadores.RedefinirPalavraPasse`:

- não dá o perfil Administrador, não muda nenhum acesso para ele, e não muda nem retira o acesso de um Administrador (403);
- dá, muda e retira acessos com perfis que caibam no IT, por exemplo «Consulta», que não tem permissões;
- pode reduzir ou retirar o seu próprio acesso. Um Administrador só se retira se houver outro (409).

**Ordem das recusas.** Cada pedido confere por esta ordem e para na primeira que se aplica:

- `POST`: corpo (400) → email (400 ou 404) → autor sem acesso (403) → perfil (404) → não cabe (403) → já tem acesso (409).
- `PUT {id}`: corpo (400) → acesso (404) → perfil actual não cabe (403) → perfil novo (404) → perfil novo não cabe (403) → `versao` (409) → último Administrador (409).
- `DELETE {id}`: acesso (404) → não cabe (403) → último Administrador (409).

| Rota | Estado | Quando | `detail` |
|---|---|---|---|
| `GET` | 403 | sem `Acessos.Gerir` | O seu perfil nesta empresa não tem a permissão «Acessos.Gerir». |
| `POST` | 400 | `email` nulo | Indique o email e o perfil. |
| `POST` | 404 | o email não existe, ou não se pesquisa (ver [Entrar](#entrar)) | Não existe um utilizador com este email. |
| `POST` | 403 | o autor deixou de ter acesso à empresa entre o pedido e a gravação | Não tem acesso a esta empresa. |
| `POST`, `PUT {id}` | 404 | o perfil não existe nesta empresa, também se for de outra | O perfil não existe. |
| `POST`, `PUT {id}`, `DELETE {id}` | 403 | o perfil não cabe nas permissões do autor; no `PUT`, o actual e o novo | O perfil não cabe nas suas permissões. |
| `POST` | 409 | o utilizador já tem acesso à empresa; também quando outro pedido o dá na mesma altura (índice único, depois de reler) | O utilizador já tem acesso a esta empresa. |
| `PUT {id}`, `DELETE {id}` | 404 | o acesso não existe nesta empresa, também se for de outra | O acesso não existe. |
| `PUT {id}`, `DELETE {id}` | 409 | o acesso é o do último Administrador da empresa | A empresa tem de ficar com pelo menos um acesso com o perfil Administrador. |
| `PUT {id}` | 409 | `versao` diferente da actual, ou o acesso mudou entre a leitura e a gravação | O acesso foi alterado entretanto; leia-o de novo. |
| `DELETE {id}` | 409 | o acesso mudou entre a leitura e a gravação | O acesso foi alterado entretanto; leia-o de novo. |

O 404 do email revela, a quem tem `Acessos.Gerir`, se um utilizador existe; a resposta não ecoa o email. É uma decisão aceite, porque dar acesso pelo email é o que a rota faz.

### Redefinição da palavra-passe

`PUT /v1/seguranca/acessos/{id}/palavra-passe` define uma palavra-passe temporária para o utilizador desse acesso. O pedido é o de [Administrador da instalação](#administrador-da-instalação): `palavraPasse`. Com sucesso responde **204**, sem corpo: o acesso não muda, e a resposta do utilizador traria a `versao` global dele.

- **Todas as empresas do alvo.** Só redefine se, em cada empresa a que o utilizador tem acesso (não só na actual), o autor tiver acesso, for Administrador ou tiver `Utilizadores.RedefinirPalavraPasse`, e o perfil do alvo nessa empresa couber nas permissões do autor. Lê-se a base sem transacção: um acesso a outra empresa ganho durante o pedido não é visto (ver [Limites conhecidos](#limites-conhecidos)).
- **Não a própria conta.** O autor não redefine a sua própria palavra-passe por esta rota. Responde 403 a apontar para `POST /v1/seguranca/eu/palavra-passe`, que pede a palavra-passe actual; assim um token roubado não muda a conta.
- **Uma só recusa 403.** O alvo administrador da instalação, uma empresa em que o autor não pode redefinir e um perfil que não cabe recebem a mesma mensagem, que não diz porquê, para não revelar empresas que o autor não vê.
- **Antes da palavra-passe actual.** As recusas 403 vêm antes da comparação com a palavra-passe da conta: quem não pode redefinir não descobre se acertou na actual.
- Com sucesso valem as regras de [Recuperação de uma empresa](#recuperação-de-uma-empresa): a palavra-passe fica temporária, a conta fica desbloqueada e as sessões do utilizador terminam. O utilizador recebe o aviso `palavra-passe-redefinida` (ver [Avisos de segurança](#avisos-de-segurança)).
- **Auditoria.** Com sucesso, fica o evento `Seguranca.PalavraPasseRedefinida` na empresa do pedido, com o utilizador do acesso como afectado e o IT como autor. Uma recusa não deixa evento.

| Estado | Quando | `detail` |
|---|---|---|
| 400 | palavra-passe nula ou vazia | Indique a palavra-passe. |
| 404 | o acesso não existe nesta empresa, também se for de outra | O acesso não existe. |
| 403 | a conta é a do próprio autor | Para mudar a sua palavra-passe use POST /v1/seguranca/eu/palavra-passe. |
| 403 | o alvo é administrador da instalação; ou, numa empresa do alvo, o autor não tem acesso, não é Administrador nem tem `Utilizadores.RedefinirPalavraPasse`, ou o perfil do alvo não cabe | Não pode redefinir a palavra-passe deste utilizador. |
| 400 | palavra-passe igual à actual | A palavra-passe nova tem de ser diferente da actual. |
| 400 | palavra-passe recusada pelas regras (ver [Palavra-passe](#palavra-passe)) | as descrições do Identity, em português |
| 409 | a conta mudou entretanto (concorrência) | O utilizador foi alterado entretanto; leia-o de novo. |

## Convites

Quem tem `Acessos.Gerir` convida, pelo email, alguém a entrar na empresa com um perfil. Quem não tem conta, ou a tem com o email por confirmar, recebe um convite por email com um link, válido 7 dias. Quem já tem a conta com o email confirmado recebe o acesso logo, sem convite, e um aviso.

Quatro rotas com `X-Empresa` e a permissão `Acessos.Gerir`, e a aceitação do link, que é anónima:

| Método e rota | Faz | Sucesso |
|---|---|---|
| `POST /v1/seguranca/convites` | Convida, ou dá o acesso se a conta já tem o email confirmado | 201 `RespostaConvite`, ou 200 `RespostaAcesso` |
| `GET /v1/seguranca/convites` | Lista os convites da empresa, com o estado calculado | 200, lista de `RespostaConvite` |
| `DELETE /v1/seguranca/convites/{id}` | Cancela um convite pendente, também o expirado | 204, sem corpo |
| `POST /v1/seguranca/convites/{id}/reenviar` | Renova a validade do convite e envia o link de novo | 200 `RespostaConvite` |
| `POST /v1/seguranca/convites/aceitar` | Aceita o convite do link; anónima (ver [Aceitar](#convites)) | 200 com `AccessTokenResponse`, ou 200 sem corpo |

DTO (camelCase):

- `PedidoConvidar`: `email` e `perfilId`.
- `PedidoAceitarConvite`: `token`, `nome`, `palavraPasse` e `externo`; o `nome`, a `palavraPasse` e o `externo` só servem para uma conta nova (o `externo` valida-se também com conta existente), e a `palavraPasse` e o `externo` não se enviam juntos.
- `RespostaConvite`: `id`, `email`, `perfilId`, `perfil`, `estado`, `expiraEm`, `convidadoPorId`, `convidadoPor` e `versao`. O `perfilId` e o `perfil` vêm nulos nos convites aceites ou cancelados cujo perfil foi apagado.
- `estado`: `Pendente`, `Expirado` (pendente com a `expiraEm` já passada; calcula-se na leitura, a base guarda `Pendente`), `Aceite` ou `Cancelado`.

`GET` devolve todos os convites da empresa, também os expirados, aceites e cancelados, por `expiraEm` descendente e depois por `id`. Não tem filtros nem paginação.

**Convidar (`POST`).** Pedido (`application/json`):

```json
{
  "email": "<email>",
  "perfilId": "<guid>"
}
```

- Conta que não existe ou com o email por confirmar: 201 com o convite, e o link sai por email.
- Conta com o email confirmado e sem acesso à empresa: 200 com `RespostaAcesso`, sem convite. O acesso dá-se logo e a conta recebe o aviso `acesso-recebido`.
- Conta que já tem acesso à empresa: 409, confirmada ou não.
- Um convite pendente para o mesmo email é substituído: o anterior fica `Cancelado`, e o novo sai com outro link.
- O email entra em qualquer capitalização, como em [Email](#email).
- Sem escalada: o perfil tem de caber nas permissões do autor, como em [Acessos](#acessos-e-redefinição).
- **Ordem das recusas:** corpo (400) → email (400) → autor sem acesso (403) → perfil (404) → não cabe (403) → já tem acesso (409) → sem lugar no limite (429, só quando iria sair um convite novo).

| Estado | Quando | `detail` |
|---|---|---|
| 400 | `email` nulo | Indique o email e o perfil. |
| 400 | email inválido, por exemplo com espaços | a mensagem do `Utilizador`, sem o nome do parâmetro |
| 403 | o autor deixou de ter acesso à empresa entre o pedido e a gravação | Não tem acesso a esta empresa. |
| 403 | o perfil não cabe nas permissões do autor | O perfil não cabe nas suas permissões. |
| 404 | o perfil não existe nesta empresa, também se for de outra | O perfil não existe. |
| 409 | a conta já tem acesso à empresa | O utilizador já tem acesso a esta empresa. |
| 409 | o convite mudou entre a leitura e a gravação (concorrência) | O convite foi alterado entretanto; leia-o de novo. |
| 429 | iria sair um convite novo e o limite do email está esgotado; nada muda (com `Retry-After`) | Demasiados pedidos. Tente de novo mais tarde. |
| 503 | sem envio de email disponível | O envio de email não está disponível nesta instalação. |

- **O limite gasta-se antes da operação.** Um pedido que acaba em 403, 404 ou 409 também conta um lugar do limite do email (ver [Limites de pedidos](#limites-de-pedidos)).
- **Com conta confirmada, o limite não recusa.** O acesso dá-se na mesma, sem 429; só o aviso não sai, e fica o registo.

**Listar (`GET`).** Sem limite, sem envio e sem recusas além da permissão.

**Cancelar (`DELETE /{id}`).** Não envia nada e não gasta limite.

| Estado | Quando | `detail` |
|---|---|---|
| 204 | convite cancelado | — |
| 403 | o perfil não cabe nas permissões do autor | O perfil não cabe nas suas permissões. |
| 404 | o convite não existe nesta empresa, também se for de outra | O convite não existe. |
| 409 | o convite já está aceite ou cancelado | O convite não está pendente. |
| 409 | o convite mudou entre a leitura e a gravação | O convite foi alterado entretanto; leia-o de novo. |

**Reenviar (`POST /{id}/reenviar`).** Sem corpo. Só renova um convite pendente, também o expirado: a validade passa a ser a de sete dias a partir de agora, e o link sai de novo, com um token novo para o mesmo convite.

- **Ordem das recusas:** convite inexistente (404, não gasta limite) → limite do email (429, nada muda) → perfil não cabe (403) → não pendente (409).
- **O link anterior não é revogado.** O token novo e o antigo apontam para o mesmo convite; a aceitação (ver [Convites](#convites), secção «Aceitar») é que decide o que vale.

| Estado | Quando | `detail` |
|---|---|---|
| 404 | o convite não existe nesta empresa | O convite não existe. |
| 429 | o limite do email está esgotado; nada muda (com `Retry-After`) | Demasiados pedidos. Tente de novo mais tarde. |
| 403 | o perfil não cabe nas permissões do autor | O perfil não cabe nas suas permissões. |
| 409 | o convite já está aceite ou cancelado | O convite não está pendente. |
| 409 | o convite mudou entre a leitura e a gravação | O convite foi alterado entretanto; leia-o de novo. |
| 503 | sem envio de email disponível | O envio de email não está disponível nesta instalação. |

**Token e link.** O token é protegido pela Data Protection, com o propósito `Simansoft.SiGestao.Convite`, e vale até à `expiraEm` do convite no momento do envio. Leva o `Id` do convite, nunca o email. O link é `{Email:UrlCliente}/convites/aceitar?token={token}`, com o `Email:UrlCliente` sem barra final e o token codificado. A página que o link abre é do cliente: chama `POST /v1/seguranca/convites/aceitar` com o token.

**Aceitar (`POST /v1/seguranca/convites/aceitar`).** Anónima: quem tem o link ainda não tem sessão na empresa. A empresa é a do convite, que o token identifica; o `X-Empresa` é ignorado. A conta é a que tem o email do convite (sem distinguir maiúsculas).

Pedido (`application/json`), `PedidoAceitarConvite`:

```json
{
  "token": "<token do link>",
  "nome": "<nome, só para conta nova>",
  "palavraPasse": "<palavra-passe, só para conta nova; não se envia com externo>",
  "externo": {
    "fornecedor": "Microsoft",
    "token": "<ID token do fornecedor>",
    "nonce": "<nonce>"
  }
}
```

O bloco `externo` é opcional e tem os três campos de `PedidoAssociarLoginExterno` (ver [Logins externos](#logins-externos)): o `fornecedor` é Microsoft, Google, Apple ou Facebook, e o `token` e o `nonce` são os do fornecedor e do [nonce](#nonce-de-fornecedor-externo). Com ele, a conta nova não leva palavra-passe. A `palavraPasse` e o `externo` não se enviam juntos: os dois dão 400.

Com sucesso, há três casos:

- **Email sem conta, com `palavraPasse`:** cria-se a conta com o `nome` e a `palavraPasse` do pedido, com o email confirmado e sem palavra-passe temporária, e dá-se o acesso com o perfil do convite. Responde **200** com o `AccessTokenResponse` (o mesmo formato de `entrar`): a pessoa já entra.
- **Email sem conta, com `externo`:** cria-se a conta com o `nome` do pedido, com o email do convite confirmado e **sem palavra-passe**, associa-se-lhe o login do fornecedor, e dá-se o acesso com o perfil do convite. Responde **200** com o `AccessTokenResponse`, como no caso anterior, e a pessoa entra com o fornecedor. O `email` do token (se houver) fica no login, não na conta. Se o par do fornecedor e do identificador da conta externa já existe e foi removido, reactiva-se na mesma linha para esta conta nova (o `id` mantém-se, como em [Logins externos](#logins-externos)), e o dono anterior deixa de o ter (#156). Se o par está activo noutra conta, responde 409 (ver a tabela).
- **Email com conta confirmada:** dá-se o acesso com o perfil do convite. Responde **200 sem corpo e sem tokens**; o `nome`, a `palavraPasse` e o `externo` ignoram-se, e a pessoa entra com a conta que já tem. Quem recebe um 200 sem corpo distingue este caso pela falta de tokens. Com `externo`, o bloco valida-se antes (um bloco inválido dá 400, como na tabela), mas nenhum login se associa à conta. Para o associar, a pessoa entra com a conta e associa o fornecedor em `eu/logins-externos`, com sessão recente.

Em qualquer dos casos, o convite fica `Aceite`, e os outros convites pendentes desse email na empresa ficam `Cancelado`. **As contas existentes nunca são alteradas pela aceitação**: a palavra-passe, o nome, o `EmailConfirmado` e a `versao` ficam como estavam.

| Estado | Quando | `detail` |
|---|---|---|
| 400 | `token` nulo ou vazio | Indique o token. |
| 400 | token que não confere, de outra finalidade, com identificador ilegível, expirado pela Data Protection, ou de convite que já não existe | O link do convite é inválido ou expirou. |
| 400 | `palavraPasse` e `externo` no mesmo pedido | Indique a palavra-passe ou o fornecedor, não os dois. |
| 400 | `externo` sem fornecedor, token ou nonce; token acima de 16 KiB ou nonce acima de 1 KiB; fornecedor que não é Microsoft, Google, Apple nem Facebook; ou `ChaveAcesso` | Indique o fornecedor, o token e o nonce. |
| 400 | token ou nonce do `externo` não aceites (ver [Nonce de fornecedor externo](#nonce-de-fornecedor-externo)), ou um token clássico do Facebook que o Graph recusa; vale também com conta existente | O token do fornecedor não foi aceite. Peça um nonce novo e tente de novo. |
| 400 | conta nova sem `palavraPasse` e sem `externo`, ou sem `nome` | Indique o nome e a palavra-passe. |
| 400 | conta nova com `externo` e sem `nome` | Indique o nome. |
| 404 | fornecedor do `externo` desligado nesta instalação | Esta forma de entrar não está configurada nesta instalação. |
| 409 | o par do fornecedor já está associado a outra conta, activo; o convite fica `Pendente` e não se cria conta | Esta conta externa já está associada. |
| 400 | `nome` recusado pelo `Utilizador` (por exemplo, com U+0000) | a mensagem do `Utilizador`, sem o nome do parâmetro |
| 400 | palavra-passe recusada pelas regras (ver [Palavra-passe](#palavra-passe)) | as descrições do Identity, em português |
| 400 | corpo que não se consegue ler (ver [Erros](#erros)) | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| 409 | o convite não está pendente: cancelado, aceite, ou cancelado porque a conta ganhou acesso entretanto | O convite não está pendente. |
| 409 | a conta já tem acesso à empresa, com o convite ainda `Pendente` (raro: o acesso dado por outra via cancela os convites) | O utilizador já tem acesso a esta empresa. |
| 409 | o convite expirou com o token ainda válido (só na fronteira da `expiraEm`) | O convite expirou. |
| 409 | o perfil do convite foi apagado | O perfil do convite foi apagado. |
| 409 | a conta tem o email por confirmar; o convite fica `Pendente` | Esta conta tem o email por confirmar: entre, confirme o email (POST /v1/seguranca/eu/email/confirmar) e volte a abrir o link. |
| 409 | quem enviou o convite já não tem acesso à empresa, ou o perfil do convite já não cabe nas permissões dele (#106); o convite fica `Pendente` | Quem enviou o convite já não o pode dar. |
| 409 | o convite foi alterado entretanto (outro convite substituiu este, por exemplo) | O convite foi alterado entretanto; abra o link mais recente. |
| 409 | outra via criou a conta com este email, deu acesso à conta, ou associou o par do `externo`, enquanto a aceitação corria; o convite fica `Pendente` | A conta mudou entretanto; abra o link de novo. |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |
| 429 | mais de 10 pedidos por minuto do mesmo IP (com `Retry-After`) | Demasiados pedidos. Tente de novo mais tarde. |
| 503 | o fornecedor do `externo` não responde: metadados ou chaves inacessíveis (sem configuração em cache), ou o Graph do Facebook com rede, tempo esgotado, 5xx, 407, 429 ou um erro passageiro; o convite fica `Pendente` e o nonce não se gasta | O fornecedor não respondeu. Tente de novo dentro de momentos. |
| 503 | sem envio de email disponível | O envio de email não está disponível nesta instalação. |

- **Ordem das recusas:** token (400) → bloco `externo` (400 com palavra-passe junta ou campos inválidos; 404 com fornecedor desligado) → convite (400) → token do fornecedor (400) → conta nova sem nome ou palavra-passe (400) → regras do convite e da conta (409). Por isso, um convite já aceite com uma conta nova sem nome responde 400.
- **Nonce do `externo`.** O token e o nonce validam-se antes da transacção, e uma recusa anterior a essa validação não gasta o nonce. O nonce gasta-se uma vez; uma repetição interna da transacção reutiliza a identidade já validada, sem criar outra conta nem outro login.
- **Uma recusa desfaz tudo.** Se a aceitação recusa depois de criar a conta, a conta não fica criada. Cada tentativa começa com o contexto limpo, e uma corrida no email ou no acesso responde 409 depois de reler.
- **Tokens uma vez.** Os tokens emitem-se depois do commit, uma só vez, e só na resposta de conta nova.
- **Token expirado.** Um token que a Data Protection já não aceita responde 400, como o inválido. O 409 «O convite expirou.» só aparece quando a `expiraEm` passa antes do token.
- **Quem enviou o convite (#106).** Antes de dar o acesso, confere-se que quem convidou (`ConvidadoPorId`) ainda tem acesso à empresa e que o perfil do convite cabe nas permissões dele. Se não, a aceitação recusa-se com 409 e nada muda. Assim, quem perdeu o direito de dar um perfil não o dá por um convite antigo. A regra não confere se o convidante está activo.
- **Tecto aceite:** se o commit ficar gravado e a resposta se perder numa falha transitória, a repetição do pedido encontra o convite `Aceite` e responde 409 «O convite não está pendente.», sem tokens. A conta e o acesso existem, e a pessoa entra com `entrar`. Evita-se com uma verificação depois do commit, que esta fase não faz.
- **Limite.** O `publico` (10 por minuto, por IP), partilhado com `confirmar-email`, `recuperar` e `redefinir`.
- **Logs.** Não trazem o token, o email nem a palavra-passe.

**Aviso de acesso recebido.** Sai depois de gravar, pela fila, em `POST convites` (200) e em `POST acessos` (201), com o nome, a empresa e o perfil. Não traz link.

- Só sai com envio disponível e conta com o email confirmado. A conta por confirmar não recebe aviso, e o acesso dá-se na mesma.
- O limite gasta-se só quando o aviso é possível. Um `POST acessos` a conta por confirmar, ou sem envio, não gasta.
- Com o limite esgotado, o acesso dá-se igual, e fica um registo de aviso (`Warning`) com o tipo `acesso-recebido`, sem o email.

**Concorrência.**

- Cada tentativa da transacção começa com o contexto limpo, e só confirma se o resultado não for um erro: uma recusa não grava nada.
- O envio fica depois do commit, fora da repetição da transacção: uma repetição nunca manda o mesmo email duas vezes.
- Um `POST convites` e um `POST acessos` para o mesmo email em simultâneo não deixam a conta com acesso e convite pendente ao mesmo tempo.

**Logs.** Os logs não trazem o email, o token nem o link.

## Registo público

Quem não tem conta cria a conta, a empresa e o acesso em dois passos, sem um administrador. As rotas só existem com `Identidade:AutoRegisto=true` (ver [criar uma distro](criar-uma-distro.md#auto-registo)). Desligado, `registo` e `registo/concluir` respondem 404, vindo do encaminhamento, e não aparecem no OpenAPI. Quem entra com um fornecedor externo sem conta conclui pelo mesmo `registo/concluir`, sem palavra-passe (ver [Registar com um fornecedor](#registar-com-um-fornecedor)).

**Pedir o registo.** `POST /v1/seguranca/registo`, com `PedidoRegisto` no corpo (`application/json`):

```json
{
  "email": "<email>"
}
```

| Estado | Quando | `detail` |
|---|---|---|
| 202 | sempre, salvo as recusas abaixo, com ou sem conta para o email; sem corpo | — |
| 400 | `email` nulo ou vazio | Indique o email. |
| 400 | email que o normalizador do Identity não aceita, ou com `U+0000` | O email é inválido. |
| 429 | mais de 10 pedidos por minuto do mesmo IP (política `publico`), ou mais de 3 por hora para o mesmo email (ver [Limites de pedidos](#limites-de-pedidos)) | Demasiados pedidos. Tente de novo mais tarde. (com `Retry-After`) |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |
| 503 | sem envio de email disponível | O envio de email não está disponível nesta instalação. |

- **Sem conta**, sai um email com o link `{Email:UrlCliente}/registo/concluir?token={token}`, com o token codificado. O token vale **24 horas**, é protegido pela Data Protection com o propósito `Simansoft.SiGestao.Registo`, e leva o email **como foi escrito**, não normalizado. A unicidade continua a ser pelo email normalizado.
- **Com conta**, sai um aviso `conta-existente`: diz que a pessoa já tem conta e sugere recuperar a palavra-passe. Não traz link nem token. A resposta é a mesma 202.
- **Não enumera contas.** A resposta é igual para qualquer email que se pesquisa. O limite de 3 por hora conta antes de procurar a conta, também para emails sem conta, e usa a chave `email:{normalizado}` de `recuperar`: os pedidos dos dois somam-se.
- **Ao contrário de `recuperar`**, um email que não se pesquisa responde 400 e não gasta o limite.
- O `registo` passa pelo CAPTCHA, se a distro registou um, como o `recuperar`. O email sai pela fila, depois de a resposta ser decidida: a resposta não espera pelo envio.

**Concluir o registo.** `POST /v1/seguranca/registo/concluir`, com `PedidoConcluirRegisto` no corpo (`application/json`):

```json
{
  "token": "<token do link>",
  "nome": "<nome>",
  "palavraPasse": "<palavra-passe>",
  "nomeEmpresa": "<nome da empresa>",
  "pais": "MZ",
  "numeroFiscal": "<número fiscal>",
  "fuso": "Africa/Maputo"
}
```

Com sucesso, numa só transacção, criam-se a conta, a empresa, o perfil Administrador e o acesso. A conta fica com o email como o link o trouxe, com o email confirmado e sem palavra-passe temporária. Responde **200** com o `AccessTokenResponse` (o mesmo formato de `entrar`): a pessoa já entra. Não há `Location`.

| Estado | Quando | `detail` |
|---|---|---|
| 200 | token válido, dados aceites, limite não esgotado | — (`AccessTokenResponse`) |
| 400 | `token` nulo ou vazio | Indique o token. |
| 400 | token que não confere, expirado ou de outra finalidade, ou de registo com o fornecedor Facebook (que nunca se emite) | O link de registo é inválido ou expirou. |
| 400 | com o token do link do email: nome, palavra-passe, nome da empresa, país, número fiscal ou fuso em falta | Indique o nome, a palavra-passe e os dados da empresa (nome, país, número fiscal e fuso). |
| 400 | nome ou dados da empresa recusados pelo `Utilizador` ou pela `Empresa` | a mensagem do construtor, sem o nome do parâmetro |
| 400 | palavra-passe recusada pelas regras (ver [Palavra-passe](#palavra-passe)) | as descrições do Identity, em português |
| 400 | corpo que não se consegue ler (ver [Erros](#erros)) | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| 413 | corpo acima de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)) | O corpo do pedido é demasiado grande. |
| 404 | com o token do registo com um fornecedor, o fornecedor está desligado nesta instalação (ver [Registar com um fornecedor](#registar-com-um-fornecedor)) | Esta forma de entrar não está configurada nesta instalação. |
| 409 | já existe conta com este email (criada depois do link, ou numa corrida) | Já existe uma conta com este email: entre, ou recupere a palavra-passe. |
| 409 | já existe empresa com o mesmo número fiscal neste país (sem distinguir maiúsculas) | Já existe uma empresa com este número fiscal neste país. |
| 409 | com o token do registo com um fornecedor, o login desse fornecedor já existe (ver [Registar com um fornecedor](#registar-com-um-fornecedor)) | Esta conta externa já foi associada a uma conta. Entre de outra forma. |
| 429 | o IP já concluiu `Identidade:RegistosPorIpPorDia` registos nas últimas 24 horas (com `Retry-After`) | Demasiados pedidos. Tente de novo mais tarde. |

- **Ordem das recusas:** token (400) → dados (400) → limite do IP (429) → empresa (409) → conta (409 ou 400). Com o token do fornecedor, a palavra-passe recusa-se logo a seguir ao token, e o desligado responde 404 antes do limite (ver [Registar com um fornecedor](#registar-com-um-fornecedor)).
- **Dois tokens, um campo.** `token` aceita o do link do email, que exige `palavraPasse`, e o do registo com um fornecedor, que a recusa. A conclusão tenta o primeiro e depois o segundo.
- **Só os sucessos gastam o limite.** `Identidade:RegistosPorIpPorDia` (5 por omissão) conta os registos concluídos por IP, em janela deslizante de 24 horas. O lugar reserva-se antes de criar, para pedidos em paralelo não passarem o limite; numa recusa ou excepção, o lugar volta. Um 400 do token ou dos dados nem chega a reservar.
- **Uma conclusão por link.** Concluído o registo, o mesmo link responde 409 (a conta já existe). Antes da conclusão, o link pode repetir-se até expirar.
- **Tokens uma vez.** Os tokens emitem-se depois do commit, e só na resposta de sucesso. Uma recusa não cria nada.
- **Tecto aceite:** se o commit ficar gravado e a resposta se perder numa falha transitória, a repetição encontra a empresa criada e responde 409 «Já existe uma empresa com este número fiscal neste país.». A conta e a empresa existem, e a pessoa entra com `entrar`. Evita-se com uma verificação depois do commit, que esta fase não faz.
- **Logs.** Não trazem o token, o email nem a palavra-passe.

## Limites de pedidos

Os endpoints anónimos têm limites por IP, com janela fixa, em memória e por instância. Ao passar um limite, a resposta é **429** em `ProblemDetails` (`application/problem+json`), com o detalhe «Demasiados pedidos. Tente de novo mais tarde.» e o cabeçalho `Retry-After` em segundos inteiros, arredondado para cima.

| Limite | Onde | Quando conta | Limite |
|---|---|---|---|
| `autenticacao` | `entrar`, `renovar`, `chave-acesso/opcoes`, `chave-acesso`, `externo/nonce` e `externo`, com o mesmo contador | cada pedido | 60 por minuto, por IP |
| `metodos` | `GET autenticacao/metodos`, com contador próprio | cada pedido | 60 por minuto, por IP |
| registo de chaves de acesso (`TentarRegistoChaveAcesso`, chave `utilizador:{id:N}`) | `eu/chaves-acesso` (POST) | só os pedidos cujo estado se lê, antes de gastar o estado | 30 por hora, por utilizador, em janela deslizante |
| `publico` | `confirmar-email`, `recuperar`, `redefinir`, `convites/aceitar`, `registo` e `registo/concluir`, com o mesmo contador | cada pedido | 10 por minuto, por IP |
| `falhas-entrada` | `entrar`, `chave-acesso` e `externo` | só as entradas falhadas | 20 por hora, por IP, em janela deslizante |
| envio por utilizador (`TentarEnvioAutenticado`, chave `utilizador:{id:N}`) | `eu/email/confirmar` | cada pedido que chega ao envio | 3 por hora, por utilizador, em janela deslizante |
| envio por destinatário da empresa (`TentarEnvioAutenticado`, chave `{empresa:N}:{email}`) | `POST convites` e `reenviar` (com envio); `POST acessos` com conta confirmada e envio | antes da operação, também quando ela acaba em recusa (403, 404 ou 409); no `reenviar`, não conta o convite inexistente (404) | 3 por hora, por empresa e email, em janela deslizante |
| envio por email (`TentarEnvioPublico`, chave `email:{normalizado}`) | `recuperar` e `registo` | cada pedido com email que se pesquisa, antes da procura | 3 por hora, por email, em janela deslizante |
| registos concluídos (`RegistosConcluidos`, chave `ChaveIp`) | `registo/concluir` | só os que dão 200; reserva-se antes de criar e o lugar volta nas recusas e excepções | `Identidade:RegistosPorIpPorDia` (5 por omissão) por IP, em 24 horas, em janela deslizante |

- **Corpo.** Nos endpoints anónimos com corpo de `autenticacao`, `registo` e `convites/aceitar`, o corpo tem no máximo 65 536 bytes (64 KB), com `Content-Length` ou com `chunked`. Acima disso, responde 413 em `ProblemDetails`, com a mensagem de [Erros](#erros). O limite aplica-se no servidor (ver [Limites conhecidos](#limites-conhecidos)); as rotas autenticadas mantêm o limite do servidor.
- **Chave IP.** É o IP da ligação: em IPv4, o endereço; em IPv6, o prefixo /64, porque um cliente costuma ter um /64 inteiro; um IPv4 mapeado em IPv6 conta como IPv4. Um pedido sem IP (por exemplo, no `TestServer`) partilha uma partição única.
- **Atrás de um proxy**, o IP da ligação é o do proxy e todos os clientes contam juntos. Ver [criar uma distro](criar-uma-distro.md#proxy-e-limites-de-pedidos).
- **`falhas-entrada`.** Antes de verificar a palavra-passe, `entrar` reserva um lugar; a entrada com chave reserva-o antes de ler o estado e a asserção, e a entrada com fornecedor externo antes de validar o token. Com 20 falhas na última hora, o pedido responde 429 sem verificar nada, mesmo com a palavra-passe certa. Uma entrada com sucesso não conta. Pedidos em paralelo não passam do limite: a reserva é feita antes da verificação. Uma excepção ou um cancelamento durante a verificação devolve o lugar. Um pedido sem email ou sem palavra-passe, na entrada com chave sem credencial ou estado, e na entrada com fornecedor com campos em falta ou fornecedor desconhecido, responde 400 antes da reserva; o fornecedor desligado responde 404 também antes dela.
- **Fornecedor em falha.** Um 503 de fornecedor externo não conta para `falhas-entrada` e não gasta o nonce. Enquanto a falha durar, fica só o limite `autenticacao` (60 pedidos por minuto e por IP) na entrada e no `externo`, e o `publico` (10 por minuto e por IP) no convite. Os avisos de 503 seguem o mesmo tecto, salvo na associação em `eu/logins-externos`, que não tem limite de pedidos.
- **Política `publico`.** Está registada (10 por minuto, por IP) para os endpoints anónimos que não são de entrada; usam-na `confirmar-email`, `recuperar`, `redefinir`, `convites/aceitar`, `registo` e `registo/concluir`, com um só contador por IP. A política `autenticacao` está em `entrar`, `renovar`, nas duas rotas de chave de acesso, no nonce e na entrada com fornecedor externo (por endpoint, não no grupo `/v1/seguranca/autenticacao`): uma rota que a distro acrescente a esse grupo não leva o limite `autenticacao`. A política `metodos` está só em `GET metodos`, com o seu próprio contador.
- **Limitadores por email.** O `LimitesPedidos` tem dois limitadores por email, de 3 por hora em janela deslizante (`TentarEnvioPublico` e `TentarEnvioAutenticado`, com a espera até o envio mais antigo sair da hora). `eu/email/confirmar` usa `TentarEnvioAutenticado` com a chave `utilizador:{id:N}`. Os convites (`POST` e `reenviar`) e `POST acessos` usam o mesmo limitador com a chave `{empresa:N}:{email}`, que os três partilham: três envios por hora para o mesmo email numa empresa, venham de onde vierem. `TentarEnvioPublico` usa-o `recuperar` e `registo`, com a chave `email:{normalizado}`; os pedidos dos dois somam-se. Um limite esgotado responde 429 com `Retry-After` nos convites e no `reenviar`, e não recusa nada no `POST acessos` (ver [Convites](#convites)).
- **CAPTCHA.** Uma distro pode registar um `IFiltroCaptcha` (um `IEndpointFilter`). `entrar` passa por ele antes do corpo, portanto antes da reserva, e `recuperar` passa por ele antes do corpo; a entrada com chave de acesso e a entrada com fornecedor externo não passam por ele. Sem filtro registado, não corre nada.
- **Limites por instância.** Os contadores estão em memória: perdem-se num reinício e não se somam entre instâncias.

## Erros

Os erros que os endpoints devolvem são `ProblemDetails` (RFC 9457), com `Content-Type` `application/problem+json`, `status` e `detail` com a mensagem em português. As mensagens nunca trazem email, palavra-passe, token nem hash.

**Não autenticado.** Um pedido sem token, com token inválido ou expirado, a um endpoint que exige autenticação, responde 401 «É preciso entrar para usar este recurso.». Um token válido de uma sessão terminada (passo 1 do tratamento do pedido) responde 401 «A sessão terminou. Entre de novo.». Todo o 401 leva `WWW-Authenticate: Bearer`, sem `error=`, para não dizer se o token expirou, foi revogado ou nunca existiu. Um endpoint que ponha o seu próprio desafio mantém-no.

**Sem envio de email.** Um endpoint com `.ExigeEnvioEmail()` responde 503 «O envio de email não está disponível nesta instalação.» em `ProblemDetails`, quando a instalação não tem envio disponível. O endpoint não chega a correr.

**Sem permissão.** A autorização responde 403 «Não tem permissão para este pedido.» quando uma política recusa. As exigências de empresa, permissão e marca não passam por ela: têm as mensagens da tabela do [tratamento do pedido](#tratamento-do-pedido).

**Corpo que não se consegue ler.** Recusado antes de chegar ao endpoint, em todas as rotas, em `ProblemDetails`. A resposta nunca ecoa o pedido: não traz o corpo nem a mensagem da excepção, e o middleware não escreve logs.

| Pedido | Estado | `detail` |
|---|---|---|
| corpo `null` ou vazio, JSON malformado, um campo com o tipo errado ou um campo obrigatório em falta | 400 | O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros. |
| `Content-Type` que não é `application/json` | 415 | O corpo do pedido tem de ser application/json. |
| 413, de qualquer rota: nas anónimas com corpo, o limite de 65 536 bytes (ver [Limites de pedidos](#limites-de-pedidos)); nas outras, o do servidor | 413 | O corpo do pedido é demasiado grande. |
| outro estado do leitor, como 408 | o mesmo estado | O pedido não se consegue ler. |

Os parâmetros de rota e de query mal formados, na distro, dão o mesmo 400.

Os erros do Identity (`IdentityResult`) chegam ao cliente pela descrição, em português (`DescritorErrosIdentity`), separadas por espaço se houver mais de uma. Os de email (`DuplicateEmail`, `DuplicateUserName`, `InvalidEmail`, `InvalidUserName`) não se devolvem, porque trazem o email: `POST utilizadores` responde com as suas próprias mensagens (409 ou 400). O `Code` só escolhe o estado.

## Palavra-passe

- Tem **pelo menos 12 caracteres**.
- **Sem regras de composição**: não se exige maiúscula, minúscula, algarismo nem símbolo.
- A regra vale sempre que o `UserManager` define a palavra-passe: na criação de utilizadores, na redefinição pelo administrador da instalação, na redefinição pela rota de acessos, na recuperação pelo link (`redefinir`) e na mudança e na definição em `eu/palavra-passe`. Com 11 caracteres, cada uma responde 400 e não grava nada.

## Email

O email é o nome de utilizador. Guarda-se como foi indicado e pesquisa-se em maiúsculas invariantes, por isso a entrada não depende da capitalização. A configuração do Identity não restringe os caracteres do nome de utilizador.

## DTO e JSON

- Os pedidos são DTO em `Simansoft.SiGestao.Api.Contracts` com o prefixo `Pedido` (por exemplo, `PedidoEntrar`, `PedidoCriarEmpresa` e `PedidoAlterarPerfil`).
- As respostas próprias têm o prefixo `Resposta`: por exemplo `RespostaEu` (com as empresas em `RespostaEuEmpresa`), `RespostaUtilizador` e `RespostaPerfil`.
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
  - nas operações com corpo, 400 e 415, também sem autorização (como `entrar`), e 413 nas que têm o limite do corpo das rotas anónimas;
  - o 400 junta só as causas que se aplicam: o `X-Empresa` em falta ou inválido, se o endpoint exige empresa ou permissão; o `X-Empresa` inválido quando enviado, nas outras rotas que não são anónimas; e o corpo ilegível ou com campos em falta, se a operação tem corpo;
  - e as que o endpoint declara, como o 409 de `eu/palavra-passe`, com a sua própria descrição (`[ProducesResponseType<ProblemDetails>(409, Description = ...)]` no método, porque o `ProducesProblem` não aceita descrição);
- um endpoint com `.ExigeEnvioEmail()` leva também o 503, em `ProblemDetails`;
- um endpoint com limite de pedidos (`entrar`, `renovar`, `metodos`, `chave-acesso/opcoes`, `chave-acesso`, `externo/nonce`, `externo`, `confirmar-email`, `recuperar`, `redefinir`, `registo` e `registo/concluir`), ou que declare um 429 (como `eu/email/confirmar` e `eu/chaves-acesso`, pelos limites por utilizador), leva o 429 em `ProblemDetails`, com o cabeçalho `Retry-After` (inteiro);
- a descrição dos DTO, tirada dos comentários XML do `Api.Contracts`.

As descrições das respostas são em português. Os estados com texto genérico no transformador (200, 201, 204, 400, 401, 403, 404, 409, 415, 422 e 500) trocam a frase inglesa do estado, ou uma descrição vazia, por esse texto; os outros estados ficam com o que o endpoint declara. Cada operação tem de estar documentada: o teste `OpenApiTests` da Comunidade falha com uma operação sem resumo, descrição, etiqueta ou resposta (ver [testes](testes.md#documentação-openapi)).

## Versionamento

Todas as rotas estão em `/v1`. Acrescentar endpoints ou campos opcionais não muda a versão. Uma mudança incompatível cria a `/v2`, e a `/v1` mantém-se pelo menos 12 meses, marcada como obsoleta (ADR 0029).

## Ainda não existe

Estes pontos chegam em fases seguintes, como está no [plano da identidade](../planos/2026-12-10-identidade.md):

- **Fora deste sub-projecto:** o `Api.Client`, previsto para a Fase 3 (ADR 0029).
- **Mudar o email.** Fica para depois (ver `docs/planos/2026-12-16-auto-registo.md`).

## Limites conhecidos

- **Só se validam sessões do esquema bearer do siGestão.** Um endpoint com exigências (`ExigeEmpresa`, `ExigePermissao`, `ExigeAdministradorInstalacao`) não pode ter uma política com outro esquema de autenticação. Senão, cada pedido a esse endpoint lança `InvalidOperationException` (erro 500), antes de ler a base: o pedido podia chegar ao endpoint com a identidade de um esquema e as permissões validadas de outro. Sem outro esquema, um pedido sem token responde 401. O esquema de autenticação por omissão da aplicação tem de ser o bearer do siGestão (o `AddSiGestao` regista-o assim): senão, cada pedido a um endpoint que não seja anónimo, com ou sem exigências, ou a uma rota que não existe, lança `InvalidOperationException`. Um pedido com token a uma rota que não existe passa pelas mesmas verificações de um endpoint sem exigências (utilizador, carimbo, palavra-passe temporária, `X-Empresa`) antes do 404. Um endpoint da distro sem exigências e com uma política de outro esquema não passa pelas verificações do siGestão (utilizador activo, carimbo, palavra-passe temporária): fica à responsabilidade da distro.
- **O OpenAPI trata qualquer política como exigindo autenticação.** Uma rota com política (por exemplo, `RequireAuthorization(p => p.RequireAssertion(_ => true))`) fica documentada com o `Bearer` obrigatório, mesmo que a política aceite pedidos sem token: não se sabe, em geral, o que uma asserção aceita. Uma distro com uma política assim usa `AllowAnonymous()` ou documenta a operação ela própria.
- **Desactivação durante um pedido.** Um utilizador desactivado depois do passo 1 do tratamento do pedido acaba esse pedido. O pedido seguinte já é recusado.
- **Bloqueio com pedidos em paralelo.** A contagem de falhas grava-se com a `Versao`. Se vários pedidos com a palavra-passe errada para a mesma conta correrem em simultâneo, só um conta; os outros recebem a mensagem genérica sem contar. Quem envie lotes em paralelo consegue mais de 5 tentativas antes do bloqueio. O mesmo vale para as falhas da palavra-passe actual em `eu/palavra-passe` e em `DELETE eu/palavra-passe`. Um incremento atómico fica para decisão, com os limites por IP da fase 3b.
- **Entrada com chave em simultâneo.** Duas entradas com a mesma chave ao mesmo tempo: a que grava primeiro ganha, e a outra responde 401 pelo contador ou pela versão da chave. Com contador zero (chave sincronizada que nunca o usou), uma entrada legítima pode cair assim; repete-se. O mesmo estado usado duas vezes ao mesmo tempo, na mesma instância, só passa uma vez.
- **Limite do corpo depende do servidor.** Os 65 536 bytes aplicam-se pelo Kestrel (`IHttpMaxRequestBodySizeFeature`). Noutro servidor que não o tenha, o limite não actua.
- **Limites de pedidos em memória.** Os contadores de [Limites de pedidos](#limites-de-pedidos) valem por instância e perdem-se num reinício.
- **A renovação não anula o token de renovação anterior.** Ver [Renovar](#renovar).
- **Redefinição sem transacção.** `PUT /v1/seguranca/acessos/{id}/palavra-passe` lê os acessos de todas as empresas do alvo e do autor sem transacção. Um acesso a outra empresa ganho durante o pedido não é visto nesse pedido; o seguinte já o vê. Risco aceite.
- **O store grava pelo contexto do pedido.** `CreateAsync` e `UpdateAsync` chamam o `SaveChangesAsync` do contexto partilhado. Por isso recusam com `InvalidOperationException`, sem gravar nada, se o contexto tiver outras alterações pendentes (outra entidade `Added`, `Modified` ou `Deleted`). Se o `CreateAsync` falhar na gravação, larga o utilizador do contexto e a excepção da base sobe. Duas criações com o mesmo email em simultâneo não se traduzem em `DuplicateEmail` no store: o `POST utilizadores` traduz a corrida em 409 pela releitura do email.

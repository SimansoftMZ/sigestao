# siGestão — Identidade e acessos (Fase 1, sub-projecto 3): desenho

- **Estado:** aprovada pelo responsável em 2026-11-30; rotas revistas no mesmo dia pela especificação do sub-projecto 3b (ADR 0022); resposta do `entrar` durante o bloqueio revista pelo responsável em 2026-12-13 (secção 6)
- **Data:** 2026-11-30
- **Âmbito:** sub-projecto 3 da Fase 1 ([divisão](2026-11-30-plataforma-design.md)), no repositório `sigestao`
- **Depende de:** sub-projecto 1, «Dados e distro»

## 1. Objectivo

Dar ao siGestão utilizadores, autenticação e permissões por empresa, e a primeira API HTTP. A empresa actual (ADR 0015) passa a vir do utilizador autenticado e do cabeçalho do pedido, em vez de ser definida em código. Fecha também a pendência do sub-projecto 1: quem pode criar, alterar e apagar uma `Empresa`.

## 2. Âmbito

### Dentro

- Utilizadores e autenticação com palavra-passe: entrar, renovar a sessão, mudar a palavra-passe.
- Perfis editáveis por empresa, permissões declaradas pelos módulos e acessos por empresa.
- Administrador da instalação e redefinição de palavras-passe.
- Regras de escrita na `Empresa`.
- Primeira API HTTP, versionada em `/v1`, com OpenAPI documentado.
- Projectos `Simansoft.SiGestao.Api` e `Simansoft.SiGestao.Api.Contracts`.
- Comando `criar-administrador` e utilizadores no cenário `Demonstracao`.
- Migração `Identidade` na distro Comunidade.
- ADR 0019 e 0020, glossário e `ROADMAP.md`.

### Fora

- **Sub-projecto 3b, Auto-registo:** registo público ligado por configuração, convites, recuperação da palavra-passe por email, envio de emails e limites por IP.
- **Sub-projecto 3c, Passkeys e fornecedores externos:** Microsoft/Entra, Google, Apple e Facebook. Esta especificação reserva o espaço (secção 11).
- 2FA.
- Endpoints de séries e de negócio (Fase 2).
- Pacote `Simansoft.SiGestao.Api.Client` e CORS (Fase 3).
- Terminar sessões sem mudar a palavra-passe.

## 3. Decisões

| ID | Tema | Decisão | ADR |
|---|---|---|---|
| I1 | Autenticação | ASP.NET Core Identity com um store próprio sobre a entidade `Utilizador`. Não se herda o `IdentityDbContext` nem se usam as tabelas `AspNet*` ou o pacote `Microsoft.AspNetCore.Identity.EntityFrameworkCore`. | 0019 |
| I2 | Utilizador | Global: não pertence a nenhuma empresa. Um `Acesso` liga um utilizador a uma empresa com um perfil; há no máximo um acesso por utilizador e empresa. | 0019 |
| I3 | Empresa do pedido | O cliente indica-a no cabeçalho `X-Empresa`. O servidor verifica o acesso em cada pedido e define a `EmpresaActual` uma vez. | 0019 |
| I4 | Permissões | Cada módulo declara as suas em código e regista-as num `CatalogoPermissoes`. Cada empresa tem perfis editáveis; o perfil Administrador nasce com a empresa, tem todas as permissões e não se altera. Ninguém concede o que não tem: perfis, acessos e redefinições só tocam em perfis cujas permissões o autor tem. | 0019 |
| I5 | Termos | Utilizador, Perfil, Acesso e Permissão, que substituem «Conta» e «Grupo de contas» do V1. | — |
| I6 | Administrador da instalação | Marca no utilizador. Cria empresas e utilizadores e redefine qualquer palavra-passe. A marca não dá acesso directo aos dados de nenhuma empresa, mas a redefinição permite-lhe chegar a qualquer conta: é, de propósito, o caminho de recuperação de uma empresa sem Administrador com acesso (secção 14). O primeiro cria-se com o comando `criar-administrador`. | 0019 |
| I7 | Escrita na `Empresa` | Uma empresa nova grava-se sem empresa activa; uma alterada só com ela própria activa, e só mudam o `Nome` e o `Fuso`; nenhuma se apaga. | 0019 |
| I8 | Tokens | Tokens bearer do ASP.NET Core, opacos e protegidos pela Data Protection: acesso de 1 hora, renovação de 14 dias. O host decide onde guarda as chaves. | 0019 |
| I9 | Palavra-passe | Pelo menos 12 caracteres, sem regras de composição. 5 falhas seguidas bloqueiam a conta 15 minutos. É opcional (preparação para o 3c). Quando outra pessoa a define, é temporária. | 0019 |
| I10 | Redefinição | Permissão `Utilizadores.RedefinirPalavraPasse`, exigida em todas as empresas a que o utilizador tem acesso, e o perfil do utilizador em cada uma tem de caber no autor. Nunca sobre um administrador da instalação. | 0019 |
| I11 | Revogação | Cada pedido autenticado lê o utilizador: inactivo ou com o carimbo de segurança mudado dá 401 no pedido seguinte. | 0019 |
| I12 | Projectos | `Simansoft.SiGestao.Api` (servidor, biblioteca), `Simansoft.SiGestao.Api.Contracts` (DTO) e, na Fase 3, `Simansoft.SiGestao.Api.Client` (cliente HTTP). | 0020 |
| I13 | Versionamento | Rotas debaixo de `/v1`, por módulo (`/v1/seguranca/…`, ADR 0022). Uma mudança incompatível cria a `/v2`; a anterior mantém-se pelo menos 12 meses, marcada como obsoleta. | 0020 e 0022 |
| I14 | Documentação | Todos os endpoints têm resumo, descrição, etiqueta e respostas no OpenAPI, em português; um teste falha se faltar algum. | 0020 |
| I15 | Divisão | O auto-registo é o sub-projecto 3b; as passkeys e os fornecedores externos são o 3c. | — |
| I16 | Associação de logins externos (3c) | Um login externo associa-se sozinho ao utilizador com o mesmo email só quando o fornecedor garante o email; nos outros casos, o utilizador associa-o depois de entrar. | 0019 |

## 4. Projectos e pacotes

Nomes segundo o ADR 0013, registados no ADR 0020.

| Projecto | Tipo | Pacote | Conteúdo |
|---|---|---|---|
| `src/Simansoft.SiGestao.Api.Contracts` | Biblioteca, `IsAotCompatible=true`, `[assembly: CLSCompliant(true)]`, sem dependências | Sim | DTO em records, com comentários XML, e o `SiGestaoJsonContext` (source generator, camelCase) |
| `src/Simansoft.SiGestao.Api` | Biblioteca, `IsAotCompatible=true`, `EnableRequestDelegateGenerator=true` | Sim | `UtilizadorStore`, autenticação, middleware do pedido, autorização, endpoints `/v1`, OpenAPI, `AddSiGestao()` e `MapSiGestao()`. Depende do `Core`, do `Api.Contracts`, do framework `Microsoft.AspNetCore.App` (que traz o Identity e os tokens bearer) e do `Microsoft.AspNetCore.OpenApi` (MIT) |
| `src/Simansoft.SiGestao.Core` (existe) | — | Sim | `Utilizador`, `Perfil`, `PerfilPermissao`, `Acesso`, `Permissao`, `CatalogoPermissoes`, `GestorAcessos` e as regras de escrita na `Empresa`. Não depende do Identity nem do ASP.NET Core |
| `src/Simansoft.SiGestao.Comunidade` (existe) | — | Não | Chama `AddSiGestao()`, `MapSiGestao()` e `MapOpenApi()`; comando `criar-administrador`; migração `Identidade` nos dois projectos de migrações |
| `tests/Simansoft.SiGestao.Api.Contracts.Tests` | Testes | — | Secção 10 |
| `tests/Simansoft.SiGestao.Api.Tests` | Testes | — | Secção 10 |

- O `Simansoft.SiGestao.Api` é uma biblioteca. Os executáveis são os hosts das distros.
- O `Api.Contracts` tem os DTO da API HTTP. Não são os contratos entre módulos do ADR 0005.
- Sem o gerador de delegates, `MapGet` e `MapPost` com delegates dão IL2026 e IL3050 numa biblioteca compatível com AOT; com ele, não dão avisos (secção 15).
- Dependências de teste novas: `Microsoft.AspNetCore.TestHost` e `Microsoft.AspNetCore.Mvc.Testing`, ambas MIT. Versões em `Directory.Packages.props`.

## 5. Modelo de dados

### `Utilizador : Entidade`

Tabela `Utilizador`. Não é entidade de empresa.

| Coluna | Tipo | Regra |
|---|---|---|
| `Nome` | `string(200)` | Obrigatório |
| `Email` | `string(256)` | Obrigatório; serve de nome de utilizador |
| `EmailNormalizado` | `string(256)` | `Email` em maiúsculas invariantes, como o normalizador por omissão do Identity. Índice único `IX_Utilizador_EmailNormalizado` |
| `HashPalavraPasse` | `string(500)`, nulo | Nulo quando o utilizador não tem palavra-passe |
| `CarimboSeguranca` | `string(100)` | Valor aleatório que muda quando mudam as credenciais, o estado activo ou a marca de administrador da instalação |
| `TentativasFalhadas` | `int` | Falhas seguidas |
| `BloqueadoAte` | `DateTime?` | UTC |
| `Activo` | `bool` | Um utilizador inactivo não entra |
| `AdministradorInstalacao` | `bool` | I6 |
| `MudarPalavraPasse` | `bool` | Palavra-passe temporária (secção 6) |

### `Perfil : EntidadeDeEmpresa`

Tabela `Perfil`: `Nome` (`string(100)`) e `Administrador` (`bool`).

- Índice único `(EmpresaId, Nome)`: `IX_Perfil_EmpresaId_Nome`.
- O perfil Administrador cria-se com a empresa, chama-se «Administrador» e é o único com `Administrador = true`. Tem todas as permissões do catálogo, incluindo as de módulos acrescentados mais tarde, sem linhas em `PerfilPermissao`. Não se altera nem se apaga.

### `PerfilPermissao : EntidadeDeEmpresa`

Tabela `PerfilPermissao`: `PerfilId` e `Permissao` (`string(100)`).

- Índice único `(PerfilId, Permissao)`: `IX_PerfilPermissao_PerfilPerm`.
- Referência de empresa para `Perfil` (ADR 0025): `FK_PerfilPermissao_Perfil`, com eliminação em cascata (as permissões vão com o perfil).

### `Acesso : EntidadeDeEmpresa`

Tabela `Acesso`: `UtilizadorId` e `PerfilId`.

- Índice único `(EmpresaId, UtilizadorId)`: `IX_Acesso_Empresa_Utilizador`.
- Chave estrangeira para `Utilizador`: `FK_Acesso_Utilizador`, sem cascata.
- Referência de empresa para `Perfil` (ADR 0025): `FK_Acesso_Perfil`, sem cascata. Um perfil em uso não se apaga.

Os nomes dados à mão cabem nos 30 caracteres do ADR 0004; os nomes por omissão teriam até 37. Os restantes identificadores cabem com o nome por omissão.

### Permissões

- `Permissao` é um record com `Codigo` e `Descricao`. O código tem a forma `Area.Accao` (segmentos de letras, em PascalCase, até 100 caracteres), por exemplo `Empresa.Alterar`.
- Cada módulo declara as suas permissões em código e regista-as no arranque (`services.AddPermissoes(...)`). O `CatalogoPermissoes` junta-as; um código repetido dá excepção no arranque.
- Um perfil só aceita códigos do catálogo.
- A base declara:

| Código | Permite |
|---|---|
| `Empresa.Alterar` | Alterar o nome e o fuso da empresa |
| `Perfis.Gerir` | Criar, alterar e apagar perfis |
| `Acessos.Gerir` | Dar, alterar e retirar acessos |
| `Utilizadores.RedefinirPalavraPasse` | Redefinir a palavra-passe de um utilizador (secção 8) |

### Sem escalada de privilégios

Ninguém concede o que não tem. Um perfil **cabe** no autor quando todas as permissões desse perfil são permissões que o autor tem na mesma empresa. O perfil Administrador tem todas as permissões, por isso só cabe num Administrador, e um Administrador tem lugar para qualquer perfil.

- **Perfis** (`Perfis.Gerir`): criar, alterar ou apagar um perfil exige que ele caiba no autor, antes e depois da alteração. Quem gere perfis não acrescenta, ao seu nem a outro, uma permissão que não tem.
- **Acessos** (`Acessos.Gerir`): dar, mudar ou retirar um acesso exige que caibam no autor o perfil que o acesso tinha e o que passa a ter. Por isso, só um Administrador dá, muda ou retira o perfil Administrador, também ao próprio acesso.
- **Redefinição** (`Utilizadores.RedefinirPalavraPasse`): exige que, em cada empresa a que o utilizador tem acesso, o perfil dele caiba no autor (secção 8). Por isso, só um Administrador redefine a palavra-passe de um Administrador.

O que não cumpre responde 403. Assim, `Perfis.Gerir`, `Acessos.Gerir` e `Utilizadores.RedefinirPalavraPasse` não equivalem a Administrador: o perfil «IT» do cenário (secção 10) gere os acessos e as palavras-passe de quem tem perfis que lhe cabem, e não toca nos Administradores.

### Último administrador

- **Da empresa:** cada empresa tem sempre pelo menos um acesso com o perfil Administrador. O `GestorAcessos` (no `Core`) altera e retira acessos. Antes de contar os administradores, bloqueia a linha do perfil Administrador da empresa com um `ExecuteUpdate` que soma 1 à `Versao`, dentro da transacção, como o numerador faz com a série (ADR 0018). Assim, dois administradores que se retirem um ao outro em simultâneo não deixam a empresa sem nenhum: o segundo espera e recebe a recusa.
- **Da instalação:** desactivar ou retirar a marca ao último administrador da instalação activo é recusado. Antes de contar, a operação bloqueia as linhas dos administradores da instalação activos com um `ExecuteUpdate`.

### Escrita na `Empresa`

O `SaveChanges` do `SiGestaoDbContext` passa a aplicar à `Empresa`:

- uma `Empresa` nova com empresa activa dá excepção;
- uma `Empresa` alterada cujo `Id` não seja o da empresa activa dá excepção;
- uma `Empresa` alterada só pode mudar o `Nome` e o `Fuso`; outra propriedade alterada dá excepção;
- uma `Empresa` eliminada dá excepção.

Fecha a pendência do ADR 0015 e da secção 8 da especificação da plataforma. A criação pela API é só do administrador da instalação (secção 8); o semeador e os testes continuam a criar empresas sem empresa activa.

## 6. Autenticação

### Identity

- `AddIdentityCore<Utilizador>()`, com `SignInManager`, o normalizador por omissão e o `UtilizadorStore`.
- O `UtilizadorStore` (no `Api`) trabalha sobre o `SiGestaoDbContext` e implementa os interfaces de utilizador, palavra-passe, email, bloqueio e carimbo de segurança.
- Um utilizador inactivo não entra: `SignIn.RequireConfirmedAccount` ligado, com um `IUserConfirmation<Utilizador>` que devolve o `Activo`.
- As mensagens de erro do Identity saem em português, por um `IdentityErrorDescriber` próprio.
- **Palavra-passe:** pelo menos 12 caracteres; sem exigência de algarismos, maiúsculas, minúsculas ou símbolos (recomendação do NIST SP 800-63B).
- **Bloqueio:** 5 falhas seguidas bloqueiam a conta durante 15 minutos, também para utilizadores novos.

### Tokens

- Esquema bearer do ASP.NET Core (`AddBearerToken` com `IdentityConstants.BearerScheme`): tokens opacos, protegidos pela Data Protection. O token de acesso dura 1 hora e o de renovação 14 dias.
- A resposta com os tokens é o `AccessTokenResponse` do ASP.NET Core (`tokenType`, `accessToken`, `expiresIn`, `refreshToken`).
- **Chaves da Data Protection:** o host decide onde as guarda. A Comunidade guarda-as na pasta indicada em `ProteccaoDados:Pasta`, ou no local por omissão do ASP.NET Core se a chave não existir. Distros com várias instâncias partilham a pasta, ou outro repositório de chaves.
- **Ponto único de emissão:** todas as formas de entrar, as desta especificação e as do 3c, terminam no `SignInManager` com o esquema bearer. Os tokens, o carimbo, o bloqueio e o tratamento de cada pedido (secção 7) não dependem da forma de entrar.

### Endpoints de autenticação

Os únicos sem autenticação. Não se usa o `MapIdentityApi`, que abriria um `/register` público.

- `POST /v1/seguranca/autenticacao/entrar` (email e palavra-passe): devolve os tokens. Uma falha responde 401 com a mesma mensagem para palavra-passe errada, utilizador inexistente, inactivo, sem palavra-passe ou com a conta bloqueada. Durante o bloqueio, o endpoint não confere a palavra-passe e responde o mesmo, esteja ela certa ou errada; a mensagem diz que a conta pode estar bloqueada, para o utilizador legítimo saber que tem de esperar. A versão de 2026-11-30 mostrava uma mensagem de bloqueio só com a palavra-passe certa, conferida sem contar como falha; a revisão do pull request da fase 5 mostrou que isso dava a quem bloqueasse a conta tentativas ilimitadas com confirmação, e o responsável mudou-a em 2026-12-13.
- `POST /v1/seguranca/autenticacao/renovar` (token de renovação): devolve tokens novos. Recusa (401) um token expirado, um utilizador inactivo ou um carimbo diferente.

### Palavra-passe do próprio

- `POST /v1/seguranca/eu/palavra-passe` (actual e nova): muda a palavra-passe, desliga o `MudarPalavraPasse`, muda o carimbo (o que termina as outras sessões) e devolve tokens novos para a sessão actual.

### Palavra-passe temporária

- O `MudarPalavraPasse` liga-se quando outra pessoa define a palavra-passe: na criação do utilizador pelo administrador da instalação e em qualquer redefinição. O comando `criar-administrador` e o semeador não o ligam.
- Com ele ligado, o utilizador entra, mas o middleware (secção 7) só deixa passar `GET /v1/seguranca/eu` e `POST /v1/seguranca/eu/palavra-passe`; os outros pedidos respondem 403, e a mensagem diz que tem de mudar a palavra-passe.

### Segredos

- Palavras-passe e tokens nunca se escrevem em logs, mensagens de erro ou argumentos de linha de comando.
- Os tokens só são seguros sobre HTTPS; o guia de distros exige-o em produção.

## 7. Tratamento de cada pedido

Pela ordem do pipeline: autenticação, middleware do siGestão, autorização, endpoint.

**Middleware** (no máximo duas queries por pedido, ambas sem tracking):

1. **Utilizador.** Para um pedido autenticado, lê o utilizador pelo `Id` do token. Responde 401 se não existir, se estiver inactivo ou se o carimbo for diferente do que o token traz. Desactivar um utilizador ou mudar-lhe a palavra-passe tem efeito no pedido seguinte, sem esperar que o token expire. Se `MudarPalavraPasse` estiver ligado, aplica a regra da secção 6.
2. **Empresa.** Se o pedido trouxer `X-Empresa`:
   - um valor que não seja um `Guid` responde 400;
   - lê o acesso desse utilizador a essa empresa, com o perfil e as permissões, ignorando o filtro «Empresa» com `AsNoTracking` (ADR 0015);
   - sem acesso, responde 403, sem dizer se a empresa existe;
   - com acesso, define a `EmpresaActual` uma vez e guarda no `AcessoActual` (âmbito por pedido) se o perfil é Administrador e as permissões.

Pedidos sem autenticação ignoram o `X-Empresa`.

**Autorização** (metadados dos endpoints):

| Metadado | Regra |
|---|---|
| (por omissão) | Exige autenticação |
| `.AllowAnonymous()` | Só os dois endpoints de autenticação |
| `.ExigeEmpresa()` | Sem `X-Empresa`, responde 400, e a mensagem diz qual cabeçalho falta |
| `.ExigePermissao("Codigo")` | Exige empresa, e o perfil tem de ser Administrador ou ter a permissão; caso contrário, 403 |
| `.ExigeAdministradorInstalacao()` | O utilizador tem de ter a marca; caso contrário, 403 |

**Erros:** `ProblemDetails` (RFC 9457), com mensagens em português que não incluem dados de outra empresa nem segredos.

| Situação | Estado |
|---|---|
| Pedido inválido, `X-Empresa` inválido ou em falta | 400 |
| Sem autenticação, credenciais erradas, carimbo mudado | 401 |
| Sem acesso, sem permissão, palavra-passe temporária por mudar | 403 |
| Recurso inexistente na empresa actual | 404 |
| Conflito de `Versao`, último administrador, perfil em uso, nome repetido | 409 |

## 8. API `/v1`

Minimal API no `Simansoft.SiGestao.Api`, num grupo de rotas `/v1`, com os DTO do `Api.Contracts`. A distro chama `app.MapSiGestao()`. As rotas seguem `/v1/{modulo}/{recurso}` (ADR 0022); as da plataforma ficam no módulo `seguranca`. Revistas pela especificação do sub-projecto 3b, antes de haver implementação.

| Rota | Exige | O que faz |
|---|---|---|
| `POST /v1/seguranca/autenticacao/entrar` | — | Secção 6 |
| `POST /v1/seguranca/autenticacao/renovar` | — | Secção 6 |
| `GET /v1/seguranca/eu` | Autenticação | `Id`, nome, email, marca de administrador da instalação, `MudarPalavraPasse` e as empresas a que tem acesso, com o nome do perfil e se é Administrador |
| `POST /v1/seguranca/eu/palavra-passe` | Autenticação | Secção 6 |
| `GET /v1/seguranca/empresas` | Administrador da instalação | Lista todas as empresas |
| `POST /v1/seguranca/empresas` | Administrador da instalação | Cria uma empresa (ver abaixo) |
| `GET /v1/seguranca/utilizadores` | Administrador da instalação | Lista os utilizadores |
| `POST /v1/seguranca/utilizadores` | Administrador da instalação | Cria um utilizador com nome, email, palavra-passe temporária e, opcionalmente, a marca de administrador da instalação |
| `PUT /v1/seguranca/utilizadores/{id}` | Administrador da instalação | Altera o nome, o estado activo e a marca, com a `versao` |
| `PUT /v1/seguranca/utilizadores/{id}/palavra-passe` | Administrador da instalação | Define uma palavra-passe temporária para qualquer utilizador, incluindo o Administrador de uma empresa; é o caminho de recuperação (I6) |
| `GET /v1/seguranca/empresas/actual` | Empresa | Dados da empresa actual |
| `PUT /v1/seguranca/empresas/actual` | `Empresa.Alterar` | Altera o nome e o fuso, com a `versao` |
| `GET /v1/seguranca/permissoes` | Empresa | O catálogo: código e descrição |
| `GET /v1/seguranca/perfis` | `Perfis.Gerir` | Perfis com as suas permissões |
| `POST /v1/seguranca/perfis` | `Perfis.Gerir` | Cria um perfil com nome e permissões |
| `PUT /v1/seguranca/perfis/{id}` | `Perfis.Gerir` | Altera nome e permissões, com a `versao`. O Administrador recusa (409) |
| `DELETE /v1/seguranca/perfis/{id}` | `Perfis.Gerir` | Apaga. O Administrador e um perfil em uso recusam (409) |
| `GET /v1/seguranca/acessos` | `Acessos.Gerir` | Utilizadores com acesso à empresa, com o perfil |
| `POST /v1/seguranca/acessos` | `Acessos.Gerir` | Dá acesso a um utilizador existente, pelo email, com um perfil. Email desconhecido: 404 |
| `PUT /v1/seguranca/acessos/{id}` | `Acessos.Gerir` | Muda o perfil, com a `versao`. O último Administrador recusa (409) |
| `DELETE /v1/seguranca/acessos/{id}` | `Acessos.Gerir` | Retira o acesso. O último Administrador recusa (409) |
| `PUT /v1/seguranca/acessos/{id}/palavra-passe` | `Utilizadores.RedefinirPalavraPasse` | Define uma palavra-passe temporária para o utilizador desse acesso (ver abaixo) |

- Os `PUT` levam a `versao`; um conflito responde 409.
- Os endpoints de perfis, de acessos e de redefinição seguem a regra «Sem escalada de privilégios» (secção 5): um perfil que não caiba no autor responde 403.
- Só o administrador da instalação cria utilizadores. Um administrador de empresa dá acesso a utilizadores que já existem.

### Criar uma empresa

`POST /v1/seguranca/empresas` recebe o nome, o país, o número fiscal, o fuso e o `Id` do utilizador que será o primeiro administrador. Numa só transacção:

1. grava a `Empresa` num contexto sem empresa activa;
2. grava o perfil Administrador e o acesso desse utilizador num contexto com a empresa nova activa, na mesma ligação e transacção (`Database.UseTransaction`), como o semeador (ADR 0015).

### Redefinir a palavra-passe

`PUT /v1/seguranca/acessos/{id}/palavra-passe` só redefine se:

- o autor tiver, em todas as empresas a que o utilizador tem acesso, o perfil Administrador ou a permissão `Utilizadores.RedefinirPalavraPasse`;
- em cada uma dessas empresas, o perfil do utilizador couber no autor (secção 5);
- o utilizador não for administrador da instalação.

A verificação lê todos os acessos do utilizador e do autor, ignorando o filtro «Empresa» com `AsNoTracking`. Caso contrário, responde 403. Um administrador da empresa A não pode, assim, tomar a conta de quem também trabalha na empresa B, e quem não é Administrador não toma a conta de um Administrador. A palavra-passe fica temporária e o carimbo muda, por isso as sessões do utilizador terminam no pedido seguinte.

## 9. OpenAPI, versionamento, documentação e comando

### OpenAPI

- `AddOpenApi("v1")` no `Api`; a Comunidade chama `MapOpenApi()`, que serve `/openapi/v1.json`.
- O documento descreve o esquema bearer, o parâmetro `X-Empresa` nas operações com `.ExigeEmpresa()` ou `.ExigePermissao(...)`, e as respostas `ProblemDetails`.
- Os comentários XML dos DTO do `Api.Contracts` passam para o documento.

### Versionamento (I13)

- Todas as rotas da API estão debaixo de `/v1`.
- Acrescentar endpoints ou campos opcionais não muda a versão. Uma mudança incompatível cria a `/v2` e o documento `/openapi/v2.json`; a `/v1` mantém-se pelo menos 12 meses, marcada como obsoleta no OpenAPI.

### Documentação obrigatória (I14)

- Cada endpoint declara, em português, resumo (`WithSummary`), descrição (`WithDescription`), etiqueta (`WithTags`) e todas as respostas (`Produces`, `ProducesProblem`).
- O `Comunidade.Tests` lê o `/openapi/v1.json` e falha se alguma operação não tiver resumo, descrição, etiqueta ou as respostas de erro que pode dar.

### JSON

- Só por source generator: o `SiGestaoJsonContext` do `Api.Contracts` entra em `ConfigureHttpJsonOptions`. Propriedades em camelCase.

### Comando `criar-administrador`

- `criar-administrador --email <email> --nome <nome>`, no executável da Comunidade, ao lado de `migrar` e `semear`.
- Lê a palavra-passe da entrada padrão, sem eco quando é um terminal; nunca a aceita como argumento.
- Valida-a com as regras da secção 6 e cria o utilizador com `AdministradorInstalacao = true` e `MudarPalavraPasse = false`.
- Recusa se houver migrações pendentes ou se já existir um administrador da instalação activo; os seguintes criam-se pela API.
- Em erro, o código de saída é diferente de zero.

## 10. Dados fictícios, distro e testes

### Dados fictícios (cenário `Demonstracao`)

- **Utilizadores**, com emails no domínio reservado `exemplo.test` e nomes gerados pela semente:
  - um administrador da instalação;
  - em cada uma das três empresas fixas, um utilizador com o perfil Administrador e um operador com o perfil «Consulta»;
  - um contabilista com acesso às três empresas fixas, com o perfil «Consulta»;
  - em cada uma das vinte empresas geradas, um utilizador com o perfil Administrador.
- **Perfis:** em todas as empresas, o Administrador. Nas três fixas, também «IT» (`Acessos.Gerir` e `Utilizadores.RedefinirPalavraPasse`) e «Consulta» (sem permissões).
- **Palavra-passe:** o `semear` lê-a da entrada padrão, como o `criar-administrador`, e aplica-a a todos os utilizadores do cenário, sem `MudarPalavraPasse`. Nenhuma palavra-passe fica no código.
- **Hash:** o `Semeador` recebe do host uma função que calcula o hash (`string` para `string`), tirada do `PasswordHasher<Utilizador>` do Identity. O `SampleData` continua a depender só do `Core` (D16).
- O `GeradorDadosFicticios` passa a gerar nomes de pessoas moçambicanos plausíveis, com a mesma semente.

### Distro Comunidade

- Migração `Identidade`, em cada provedor: tabelas `Utilizador`, `Perfil`, `PerfilPermissao` e `Acesso`.
- Ainda não há bases em produção; as de demonstração recriam-se com `migrar` e `semear`.

### Testes

| Projecto | Tipo | O que prova |
|---|---|---|
| `Core.Tests` | Unitários | Validação do código de permissão; catálogo recusa códigos repetidos; normalização do email |
| `Core.Tests` | Integração, nos dois SGBD | Regras de escrita na `Empresa` (nova com empresa activa, alterada noutra empresa, `Pais` ou `NumeroFiscal` alterados, eliminada). Último Administrador da empresa, incluindo duas remoções em simultâneo, em que uma recebe a recusa. Último administrador da instalação. Perfil em uso não se apaga. Índices únicos |
| `Api.Tests` | Integração, nos dois SGBD, com `TestServer` | Entrar com sucesso e com falha; 5 falhas bloqueiam, e durante o bloqueio a resposta é a mesma com a palavra-passe certa ou errada. Renovar. Carimbo mudado e utilizador inactivo dão 401 no pedido seguinte. Mudar a palavra-passe devolve tokens novos e termina as outras sessões. Palavra-passe temporária só deixa passar as duas rotas. `X-Empresa` inválido (400), em falta (400) e sem acesso (403). Permissões (403 e 200) e perfil Administrador com todas. Sem escalada: quem tem `Perfis.Gerir` não acrescenta a um perfil, nem ao seu, uma permissão que não tem; quem tem `Acessos.Gerir` não dá nem retira o perfil Administrador, nem a si próprio; o «IT» não redefine a palavra-passe de um Administrador, e um Administrador redefine-a. O administrador da instalação redefine a palavra-passe do Administrador de uma empresa (recuperação), e as sessões deste terminam no pedido seguinte. Redefinição: entre empresas sem permissão em todas (403), administrador da instalação (403) e caso válido. Criação de empresa com perfil e acesso. `GET /v1/seguranca/eu`. Os logs capturados não contêm palavras-passe nem tokens |
| `Api.Contracts.Tests` | Unitários | Ida e volta em JSON de cada DTO pelo `SiGestaoJsonContext` |
| `Comunidade.Tests` | Integração, nos dois SGBD | A migração `Identidade` aplica-se; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações. `criar-administrador` lê da entrada padrão e recusa um segundo administrador. `semear` grava os utilizadores e perfis do cenário, e o administrador de demonstração entra. O OpenAPI tem o esquema bearer, o `X-Empresa` e todas as operações documentadas. As rotas da API estão debaixo de `/v1` |

## 11. Extensões previstas

Esta especificação deixa o espaço; os sub-projectos 3b e 3c especificam-nas.

### 3b — Auto-registo

- Registo público ligado por configuração: quem se regista cria uma empresa e fica Administrador dela.
- Convites, recuperação da palavra-passe por email, confirmação de email, envio de emails e limites por IP.

### 3c — Passkeys e fornecedores externos

- O `UtilizadorStore` passa a implementar `IUserPasskeyStore<Utilizador>` (tabela de chaves de acesso) e `IUserLoginStore<Utilizador>` (tabela `LoginExterno`: utilizador, fornecedor e identificador no fornecedor). O Identity do .NET 11 já tem estes interfaces e os métodos de entrada correspondentes (secção 15).
- Um utilizador pode ter vários fornecedores associados ao mesmo tempo, além da palavra-passe e das passkeys. O par fornecedor e identificador no fornecedor é único.
- Os fornecedores entram por troca de token: o cliente faz o login no fornecedor e envia o ID token a `POST /v1/seguranca/autenticacao/externo`. A API valida-o pelos metadados OIDC (Microsoft/Entra, Google, Apple) ou por validação própria (Facebook) e emite os tokens do siGestão pelo ponto único (secção 6).
- **Associação automática (I16):** na primeira entrada com um fornecedor, se o email coincidir com o de um utilizador, o login associa-se sozinho quando o fornecedor garante o email: Google e Apple com `email_verified`, Entra com `xms_edov`. Nos outros casos (Facebook, Entra sem `xms_edov`), o utilizador associa o fornecedor depois de entrar de outra forma. Sem utilizador com esse email, cria-se um se o auto-registo do 3b estiver ligado; caso contrário, a entrada é recusada. Nas entradas seguintes, o utilizador encontra-se pelo par fornecedor e identificador, não pelo email.
- A palavra-passe opcional (`HashPalavraPasse` nulo) já está no modelo deste sub-projecto.

## 12. Documentação

**Neste pull request:** esta especificação; ADR 0019 (identidade e acessos) e 0020 (API HTTP); glossário com os termos novos; `ROADMAP.md` com os sub-projectos 3, 3b e 3c.

**Na implementação** (etapa do `documentador`):

- `docs/guias/api.md` (novo): autenticação, `X-Empresa`, erros, versionamento e palavra-passe temporária;
- `docs/guias/convencoes.md`: metadados de autorização e documentação obrigatória dos endpoints;
- `docs/guias/criar-uma-distro.md`: `AddSiGestao()`, `MapSiGestao()`, `MapOpenApi()`, `ProteccaoDados:Pasta`, `criar-administrador` e HTTPS;
- `docs/guias/testes.md`: testes da API com `TestServer`;
- `docs/arquitectura/visao-geral.md`: projectos `Api`, `Api.Contracts` e `Api.Client` no diagrama.

## 13. Critérios de aceitação

1. `dotnet build` passa com avisos como erros, sem supressões de avisos `IL2xxx` ou `IL3xxx`; o `Api` compila os endpoints com o gerador de delegates.
2. `Api` e `Api.Contracts` têm `IsAotCompatible=true` e são empacotáveis; o `Api.Contracts` não tem dependências e é CLS-compliant; o `Core` não depende do Identity nem do ASP.NET Core; o `Api.Client` não existe ainda.
3. Existem testes, verdes nos dois SGBD, para cada linha de `Api.Tests` e de `Core.Tests` (integração) da secção 10.
4. Todas as rotas da API estão debaixo de `/v1`. O `/openapi/v1.json` da Comunidade tem o esquema bearer, o `X-Empresa` nas operações que o exigem, e todas as operações com resumo, descrição, etiqueta e respostas documentadas.
5. A migração `Identidade` aplica-se em PostgreSQL 19 e em SQL Server 2025; `HasPendingModelChanges()` é falso e o `VerificadorModelo` não encontra violações.
6. Numa base vazia, `migrar`, `criar-administrador` (palavra-passe pela entrada padrão) e um `POST /v1/seguranca/autenticacao/entrar` com essas credenciais devolvem tokens; um segundo `criar-administrador` é recusado. Noutra base vazia, `semear --cenario Demonstracao` grava os utilizadores e perfis da secção 10.
7. Nenhuma palavra-passe nem token aparece nos logs capturados pelos testes, e nenhum comando aceita a palavra-passe como argumento.
8. `dotnet format --verify-no-changes` passa.
9. Os ADR 0019 e 0020 estão aceites; o glossário tem os termos novos; os guias da secção 12 estão actualizados.
10. Nenhuma definição do repositório no GitHub foi alterada e nenhum pacote foi publicado.

## 14. Riscos

| Risco | Mitigação |
|---|---|
| As chaves da Data Protection perdem-se (contentor sem volume): todos os tokens deixam de valer | Os utilizadores voltam a entrar; o guia de distros pede uma pasta persistente e partilhada entre instâncias |
| As chaves numa pasta ficam sem cifra: quem a ler pode forjar tokens | O guia pede permissões restritas na pasta; a cifra das chaves em repouso fica para a distro |
| Um atacante bloqueia uma conta de propósito com falhas | Aceite: o bloqueio dura 15 minutos; os limites por IP chegam no 3b |
| Ataque distribuído de palavras-passe antes do 3b | O bloqueio por conta trava-o por conta; palavras-passe de 12 caracteres |
| Um token de renovação roubado vale 14 dias | Mudar a palavra-passe muda o carimbo e invalida-o; HTTPS obrigatório |
| O Identity muda os interfaces de store numa versão nova | Os testes do `UtilizadorStore` falham; revê-se em cada actualização do .NET |
| O gerador de comentários XML do OpenAPI não foi provado em AOT | Os testes confirmam o documento; se der avisos, as descrições ficam só nos metadados dos endpoints |
| Duas queries por pedido autenticado | Leituras por chave primária e por índice único; mede-se na Fase 2 com tráfego real |
| `POST /v1/seguranca/acessos` diz se um email existe | Só para quem tem `Acessos.Gerir`; aceite |
| O utilizador ganha acesso a outra empresa durante uma redefinição | Janela mínima; aceite |
| Uma distro serve a API sem HTTPS | O guia de distros exige HTTPS em produção |
| O administrador da instalação pode entrar em qualquer conta, redefinindo-lhe a palavra-passe, e chegar assim aos dados de qualquer empresa | Intencional: é o caminho de recuperação de uma empresa cujo Administrador perdeu a palavra-passe, até haver recuperação por email (3b). A redefinição termina as sessões do dono, que deixa de conseguir entrar e dá por isso. A Auditoria (sub-projecto 4) regista cada redefinição. A marca só se dá a quem já administra a instalação e, por isso, a base de dados |

## 15. Evidência

Provas descartáveis de 2026-11-30, Windows 11 ARM64, SDK 11.0.100, .NET 11.0.0:

**AOT numa biblioteca com `IsAotCompatible=true`** (avisos como avisos, para os ver todos):

| Construção | Resultado |
|---|---|
| `AddIdentityApiEndpoints<T>().AddEntityFrameworkStores<C>()` e `MapIdentityApi<T>()` | Sem avisos |
| `new PasswordHasher<T>().HashPassword(...)` | Sem avisos |
| `AddAuthentication().AddJwtBearer()` e `AddAuthentication().AddBearerToken()` | Sem avisos |
| `AddOpenApi()` | Sem avisos |
| `MapGet` e `MapPost` com delegates | IL2026 e IL3050 em cada um |
| Os mesmos, com `EnableRequestDelegateGenerator=true` | Sem avisos |

O `Microsoft.AspNetCore.Identity` e o `Microsoft.AspNetCore.Authentication.JwtBearer` estão marcados como `IsTrimmable`; o `Microsoft.AspNetCore.Identity.EntityFrameworkCore` não está, e esta especificação não o usa.

**Identity do .NET 11** (framework partilhado 11.0.0): o `Microsoft.Extensions.Identity.Core` tem `IUserPasskeyStore` e `IUserLoginStore`; o `Microsoft.AspNetCore.Identity` tem `MakePasskeyCreationOptionsAsync`, `PasskeySignInAsync` e `ExternalLoginSignInAsync`.

**V1** (`siGestaoV1`): contas globais (`TbContas`) ligadas às instituições (`TbContasInstituicoes`), com grupos por instituição (`TbGruposContas`, `TbContasInstituicoesGrupos`) e acessos por grupo (`TbGruposContasAcessos`). É o modelo que esta especificação retoma, com os termos Utilizador, Perfil e Acesso.

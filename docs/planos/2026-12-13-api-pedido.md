# Fase 6 da identidade — `api-pedido`

Fase 6 de `docs/planos/2026-12-10-identidade.md`. Contrato: secções 6 («Palavra-passe do próprio», «Palavra-passe temporária», «Segredos»), 7 (todo o tratamento do pedido, a autorização e a tabela de erros), 8 (`GET eu` e `POST eu/palavra-passe`) e 10 (testes do `Api.Tests`) de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0015 (empresa actual, leitura entre empresas), 0019, 0028 e 0029 (três chamadas; esta fase cria o `UseSiGestao()`). Decisões do índice: 1 (todas as linhas de `Sgbds.Todos` contam), 2 (`UseSiGestao()`), 3 (a autenticação por omissão vale para o grupo `/v1`). Interpretação 7 (endpoints de prova mapeados pelo teste). A dúvida 4 da fase 5 (uma base por SGBD para o `Api.Tests`) mantém-se. JSON inválido: decisão do responsável de 2026-12-13 (plano da fase 5, «Adiado para a fase 6»).

**Conferido no código.** O `AddSiGestao` não chama `AddAuthorization()` e o `MapSiGestao` não exige autenticação no grupo. O `HostApi` não chama `UseAuthentication`/`UseAuthorization`; o `WebApplication` acrescenta-os sozinho, e deixa de o fazer quando o `UseSiGestao()` os chama (marca `__AuthenticationMiddlewareSet`). O `UseRouting` implícito do `WebApplication` corre antes de qualquer middleware da distro, por isso o endpoint e os metadados já são conhecidos no `UseSiGestao()`. O token bearer leva o `Id` (`ClaimTypes.NameIdentifier`) e o carimbo (`IdentityOptions.ClaimsIdentity.SecurityStampClaimType`), postos pela fábrica de principals do Identity. O `Utilizador.MudarPalavraPasse` é `private set`. O `Perfil.Permissoes` é uma navegação `internal`, visível ao `Api` pelo `InternalsVisibleTo`; o `Acesso` não tem navegação para o `Perfil`. O `IsolamentoInterceptor` aceita uma query com `IgnoreQueryFilters(["Empresa"])` se o `AsNoTracking` estiver na cadeia exterior. O `EmpresaActual.Definir` lança excepção na segunda chamada e com `Guid.Empty`. Os testes da fase 5 já mudam a base com `ExecuteUpdate` (por exemplo, `Activo`), o que serve também para o `MudarPalavraPasse` sem o expor. **Sem migração e sem mudança no modelo.**

**Conferido com uma sonda** (teste descartável, 2026-12-13, com `ThrowOnBadRequest` ligado à mão e desfeito a seguir): no `entrar` e no `renovar`, os corpos `null`, vazio, malformado (`{`) e com um tipo errado fazem o código gerado lançar `BadHttpRequestException` com estado 400. Um corpo com `Content-Type: text/plain` **não** lança: o código gerado responde 415 sem corpo.

## Objectivo

Tratar cada pedido como diz a secção 7: o `UseSiGestao()` põe por ordem a recusa do corpo ilegível, a autenticação, o middleware do pedido (utilizador, palavra-passe temporária, `X-Empresa`, `EmpresaActual`, `AcessoActual`, exigências dos metadados) e a autorização. Entregar também `GET /v1/seguranca/eu` e `POST /v1/seguranca/eu/palavra-passe`, e recusar o JSON inválido em `ProblemDetails` com `detail` em português, em todas as rotas.
**Fora:** OpenAPI e documentação dos endpoints (fase 7); endpoints com `.ExigePermissao` e `.ExigeAdministradorInstalacao` reais (fases 8 a 10); `AutorId` da Auditoria (sub-projecto 4); rotação do token de renovação; `title` dos `ProblemDetails` em português (fica o do RFC, como na fase 5); cache do utilizador entre pedidos; CORS (Fase 3).

## Critérios de aceitação

1. `dotnet build` passa; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGenericType|UseMiddleware<|JsonSerializer\.(Serialize|Deserialize)\(" src/Simansoft.SiGestao.Api src/Simansoft.SiGestao.Api.Contracts` saem vazios. Um aviso `IL2xxx`/`IL3xxx` pára a fase (regra da dúvida 5 da fase 5).
2. `rg "\.(Activo|AdministradorInstalacao|PerfilId)\s*=[^=>]|new Acesso\(|CriarAdministrador\(" src/Simansoft.SiGestao.Api` sai vazio; `rg "MudarPalavraPasse\s*=[^=>]" src/Simansoft.SiGestao.Api` dá uma linha, em `Seguranca/EuEndpoints.cs`.
3. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/Simansoft.SiGestao.Comunidade* src/Simansoft.SiGestao.SampleData` só mostra `Core/Identidade/Utilizador.cs`, e o diff desse ficheiro é só o setter do `MudarPalavraPasse`; `ModeloTests.HasPendingModelChanges_ModeloDaComunidade_Falso` continua verde.
4. `Directory.Packages.props` não muda (nenhum pacote novo).
5. Os testes de «Testes a escrever» passam em todas as linhas do CI (check «Compilar e testar»); os de integração têm o trait `Sgbd`; os unitários correm também em `windows-latest` e `macos-26-intel`.
6. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; os testes da fase 5 passam sem mudanças (só a infra-estrutura `HostApi` muda).

## Desenho

**`Utilizador.cs`:** `MudarPalavraPasse` passa de `private set` a `internal set` (só o `EuEndpoints` o escreve; critério 2).

**`Api.Contracts`** (raiz, como na fase 5), com comentários XML: `PedidoMudarPalavraPasse(string PalavraPasseActual, string PalavraPasseNova)`; `RespostaEu(Guid Id, string Nome, string Email, bool AdministradorInstalacao, bool MudarPalavraPasse, IReadOnlyList<RespostaEuEmpresa> Empresas)`; `RespostaEuEmpresa(Guid Id, string Nome, string Perfil, bool Administrador)` (nome da empresa e do perfil). O `SiGestaoJsonContext` ganha `[JsonSerializable]` de `PedidoMudarPalavraPasse` e de `RespostaEu`.

**`Api`:**

- **`AcessoActual`** (público, `sealed`, raiz do namespace `Simansoft.SiGestao.Api`, âmbito por pedido): `bool Administrador`, `IReadOnlySet<string> Permissoes` (vazio sem empresa), `bool Tem(string codigo)` (`Administrador` ou o código está nas permissões, ordinal) e `internal void Definir(bool administrador, IEnumerable<string> permissoes)`, que só aceita uma chamada.
- **`ExigenciasExtensions`** (público, estático, raiz; `[CLSCompliant(false)]`): `ExigeEmpresa<TBuilder>()`, `ExigePermissao<TBuilder>(string codigo)` e `ExigeAdministradorInstalacao<TBuilder>()`, com `TBuilder : IEndpointConventionBuilder` (servem para endpoints e grupos). Cada uma acrescenta um `ExigenciaPedido` aos metadados **e chama `RequireAuthorization()`** (dúvida 1). O `ExigePermissao` valida o código com a forma da `Permissao` e lança `ArgumentException` ao mapear; não confere o catálogo.
- **`Seguranca/ExigenciaPedido`** (`internal sealed record`): `bool Empresa`, `string? Permissao`, `bool AdministradorInstalacao`, `bool PermitePalavraPasseTemporaria`. As exigências do endpoint e dos grupos somam-se (`GetOrderedMetadata`).
- **`SiGestaoExtensions`:**
  - `AddSiGestao` acrescenta `AddAuthorization()`, `AddScoped<AcessoActual>()`, `AddSingleton<IAuthorizationMiddlewareResultHandler, ResultadoAutorizacao>()` e `PostConfigure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true)` (o `PostConfigure` ganha ao valor que o ambiente dá).
  - novo `[CLSCompliant(false)] IApplicationBuilder UseSiGestao(this IApplicationBuilder)`: `Use(PedidoMiddleware.RecusarCorpoIlegivelAsync)`, `UseAuthentication()`, `Use(PedidoMiddleware.TratarAsync)`, `UseAuthorization()`; guarda a marca `SiGestao:UseSiGestao` em `Properties`.
  - `MapSiGestao` lança `InvalidOperationException` («Chame UseSiGestao() antes de MapSiGestao().») se `rotas` for um `IApplicationBuilder` sem a marca (dúvida 7); depois `v1.RequireAuthorization()` (autenticação por omissão no grupo, dúvida 3 do índice), `MapAutenticacao()` (já `AllowAnonymous`, que ganha) e `MapEu()`.
- **`Seguranca/PedidoMiddleware`** (`internal static`; delegates estáticos, sem `UseMiddleware<T>`):
  - **`RecusarCorpoIlegivelAsync`**: `try { await seguinte(ctx); } catch (BadHttpRequestException e) when (!ctx.Response.HasStarted)` → `TypedResults.Problem(detail, e.StatusCode)`, com qualquer estado «O pedido não se consegue ler: confirme o corpo JSON (campos e tipos) e os parâmetros.». Depois do `seguinte`, se a resposta for 415 e ainda não tiver começado, escreve o `ProblemDetails` 415 «O corpo do pedido tem de ser application/json.» (o 415 não passa por excepção; ver a sonda acima). Não escreve log nem usa a mensagem da excepção, por isso nada do pedido volta na resposta.
  - **`TratarAsync`**, por esta ordem:
    1. endpoint com `IAllowAnonymous`, ou `User` não autenticado → `seguinte` sem ler nada; o `X-Empresa` é ignorado e a `EmpresaActual` fica nula (dúvida 2);
    2. **query 1**: `Set<Utilizador>().AsNoTracking().Where(Id).Select(new { Activo, CarimboSeguranca, MudarPalavraPasse, AdministradorInstalacao }).FirstOrDefaultAsync()`; inexistente, inactivo, `Id` ou carimbo do token ausentes ou carimbo diferente → 401 «A sessão terminou. Entre de novo.» (a constante do `AutenticacaoEndpoints` passa a `internal`);
    3. `MudarPalavraPasse` ligado e sem `PermitePalavraPasseTemporaria` no endpoint → 403 «Tem de mudar a palavra-passe antes de continuar.» (dúvida 3);
    4. com `X-Empresa`: mais de um valor, vazio ou que não seja um `Guid` → 400 «O cabeçalho X-Empresa tem de ter um só identificador de empresa (GUID).»; **query 2**: `Set<Acesso>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]).AsNoTracking()` do utilizador nessa empresa, junto com o `Perfil` por `(EmpresaId, PerfilId)` e as linhas de `PerfilPermissao` com junção à esquerda, devolvidas planas (`Administrador`, `Permissao?`), um só comando; sem linhas → 403 «Não tem acesso a esta empresa.» (igual para uma empresa que não existe ou para `Guid.Empty`); com linhas → `EmpresaActual.Definir(id)` (a única chamada no pedido) e `AcessoActual.Definir(...)`;
    5. exigências: `AdministradorInstalacao` sem a marca → 403 «Só um administrador da instalação pode fazer este pedido.»; `Empresa` ou `Permissao` sem `X-Empresa` → 400 «Indique a empresa no cabeçalho X-Empresa.»; `Permissao` com `!AcessoActual.Tem(codigo)` → 403 «O seu perfil nesta empresa não tem a permissão «{codigo}».»;
    6. `seguinte`.
    Um pedido autenticado faz uma query sem `X-Empresa` e duas com ele; um endpoint que não existe também passa pelos passos 2 a 4.
- **`Seguranca/ResultadoAutorizacao`** (`internal sealed`, `IAuthorizationMiddlewareResultHandler`): `Challenged` → 401 «É preciso entrar para usar este recurso.»; `Forbidden` → 403 «Não tem permissão para este pedido.»; sucesso → `seguinte` (dúvida 5).
- **`Seguranca/EuEndpoints`** (`internal static`): `MapEu(RouteGroupBuilder v1)` mapeia o grupo `/seguranca/eu`, com `ExigenciaPedido { PermitePalavraPasseTemporaria = true }` nos metadados do grupo:
  - **`GET /`** → `RespostaEu`: o utilizador pelo `Id` do token (`AsNoTracking`) e as empresas por `Set<Acesso>().IgnoreQueryFilters([…]).AsNoTracking()` com junção ao `Perfil` e à `Empresa`, ordenadas pelo nome da empresa e pelo `Id`.
  - **`POST /palavra-passe`** (`PedidoMudarPalavraPasse`): campos nulos ou vazios → 400 «Indique a palavra-passe actual e a nova.»; `GetUserAsync(User)` (com tracking); `IsLockedOutAsync` → 400 «A conta está temporariamente bloqueada por excesso de tentativas falhadas. Tente de novo mais tarde.»; `!CheckPasswordAsync(actual)` → `AccessFailedAsync` e 400 «A palavra-passe actual está errada.» (dúvida 4); senão `utilizador.MudarPalavraPasse = false` e `ChangePasswordAsync(utilizador, actual, nova)`, que valida a nova, grava o hash, **muda o carimbo** e grava tudo num só `SaveChanges`. Falha com `ConcurrencyFailure` → 409 «A conta foi alterada entretanto. Tente de novo.»; outra falha → 400 com as descrições do `DescritorErrosIdentity` separadas por espaço. Sucesso → `TypedResults.SignIn(await CreateUserPrincipalAsync(utilizador), authenticationScheme: BearerScheme)`: o handler bearer escreve o `AccessTokenResponse` com o carimbo novo. **As outras sessões terminam** porque todos os tokens anteriores (de acesso e de renovação, também os desta sessão) levam o carimbo antigo e o passo 2 do middleware (ou o `renovar`) os recusa no pedido seguinte. A palavra-passe actual confere-se duas vezes (o `CheckPasswordAsync` e o `ChangePasswordAsync`): mais um hash por mudança, em troca de não gravar o `MudarPalavraPasse` antes de saber que a actual está certa.

## Testes a escrever

**Infra-estrutura** (`tests/Simansoft.SiGestao.Api.Tests`, testador):
- `HostApi`: o pipeline passa a `UseSiGestao()`, `MapSiGestao()` e os endpoints de prova (interpretação 7): no grupo devolvido, `GET /v1/teste/autenticado` (sem metadados), `GET /v1/teste/empresa` (`.ExigeEmpresa()`, devolve a `EmpresaActual.Id`), `GET /v1/teste/permissao` (`.ExigePermissao("Teste.Ler")`) e `GET /v1/teste/instalacao` (`.ExigeAdministradorInstalacao()`); fora do grupo, `GET /teste-fora` (`.ExigeEmpresa()`). Regista `AddPermissoes(new Permissao("Teste.Ler", …))` e um `ContadorComandos` nas opções do contexto. Auxiliares novos: `CriarUtilizadorAsync(palavraPasse?, administradorInstalacao = false)`; `ObterTokensAsync(utilizador)`; `PedidoAsync(metodo, rota, tokenAcesso?, empresa?, corpo?)`; `CriarEmpresaAsync(administradorId)` (empresa `PT` com número fiscal aleatório de 20 caracteres, gravada sem empresa activa, e o perfil Administrador e o acesso pelo `GestorAcessos.CriarPerfilAdministradorAsync` numa transacção); `DarAcessoAsync(empresaId, autorId, utilizadorId, params string[] permissoes)` (perfil novo pelo construtor público e `GestorAcessos.DarAcessoAsync`); `LigarMudarPalavraPasseAsync(id)` (`ExecuteUpdate`).
- `ContadorComandos : DbCommandInterceptor`: conta os comandos (leitor, escalar e sem resultado, síncronos e assíncronos) com `Interlocked`; `Total` e `Zerar()`.

Integração, `Theory` sobre `Sgbds.Todos` ou `Sgbds.Com(...)`; nas recusas confere-se o estado, `application/problem+json` e o `detail` exacto (`HostApi.ConferirProblemaAsync`).

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Seguranca/PedidoTests.cs` | `Pedido_UtilizadorInvalidado_Responde401NoPedidoSeguinte` | `Com(CarimboMudado, Desactivado, Inexistente)`: `GET eu` 200; depois `UpdateSecurityStampAsync` / `ExecuteUpdate` do `Activo` sem mexer no carimbo / `ExecuteDelete`; o mesmo token → 401 «A sessão terminou. Entre de novo.» |
| idem | `Pedido_SemSessao_Responde401EmProblemDetails` | `Com(SemToken, TokenInvalido, TokenExpirado)` (relógio + 1 h + 1 s) em `/v1/teste/autenticado` → 401 «É preciso entrar para usar este recurso.» |
| idem | `Pedido_PalavraPasseTemporaria_SoPassamAsRotasDoEu` | flag ligada, com acesso a uma empresa: `GET eu` 200; `/v1/teste/autenticado` e `/v1/teste/empresa` (com `X-Empresa`) → 403 «Tem de mudar a palavra-passe antes de continuar.» |
| idem | `XEmpresa_ValorInvalido_Responde400` | `Com(NaoGuid, DoisValores)` → 400, mensagem do cabeçalho inválido |
| idem | `XEmpresa_EmFalta_Responde400` | `Com(ExigeEmpresa, ExigePermissao)` sem cabeçalho → 400 «Indique a empresa no cabeçalho X-Empresa.» |
| idem | `XEmpresa_SemAcesso_Responde403ComAMesmaMensagem` | `Com(OutraEmpresa, Inexistente, GuidVazio)` → 403 «Não tem acesso a esta empresa.» |
| idem | `XEmpresa_ComAcesso_DefineEmpresaActual` | `/v1/teste/empresa` → 200 e o corpo é o `Id` enviado |
| idem | `XEmpresa_PedidoAnonimo_Ignorado` | `entrar` com `X-Empresa: lixo` → 200; `/v1/teste/autenticado` sem token e com `X-Empresa: lixo` → 401, não 400 |
| idem | `ExigePermissao_PorPerfil_RespondeConformeAPermissao` | `Com(SemPermissao, ComPermissao, Administrador)` → 403 com a mensagem da permissão / 200 / 200 (o Administrador não tem linhas de `Teste.Ler`) |
| idem | `ExigeAdministradorInstalacao_PorMarca_Responde403Ou200` | `Com(SemMarca, ComMarca)` → 403 «Só um administrador da instalação…» / 200 |
| idem | `Pedido_PorCaso_FazAsQueriesEsperadasAntesDoEndpoint` | `Com(Anonimo, SemEmpresa, ComEmpresa)`, `Zerar()` antes do pedido → 0 (401) / 1 / 2 comandos |
| idem | `Exigencia_ForaDoGrupoV1_ExigeAutenticacao` | `/teste-fora` sem token → 401 |
| `Seguranca/EuTests.cs` | `ObterEuAsync_PorUtilizador_DevolveDadosEEmpresas` | `Com(SemAcessos, ComAcessos)`: id, nome, email, marca e flag; lista vazia / duas empresas, uma Administrador e outra com perfil próprio, pela ordem do nome |
| idem | `MudarPalavraPasseAsync_Valida_DevolveTokensNovosETerminaOutrasSessoes` | flag ligada, sessões A e B; mudar com A → 200 com tokens novos; com eles `GET eu` mostra a flag desligada e `/v1/teste/autenticado` dá 200; acesso de A e de B → 401; renovação de B → 401; `entrar` com a nova → 200 e com a antiga → 401 |
| idem | `MudarPalavraPasseAsync_ActualErrada_Responde400ENaoMuda` | 400 «A palavra-passe actual está errada.»; hash, carimbo e flag iguais; `TentativasFalhadas` 1 |
| idem | `MudarPalavraPasseAsync_CincoActuaisErradas_BloqueiaSemConferir` | 5 erradas → `BloqueadoAte` preenchido; a sexta, com a certa → 400 com a mensagem de bloqueio, hash igual |
| idem | `MudarPalavraPasseAsync_PedidoInvalido_Responde400EmPortugues` | `Com(NovaCom11Caracteres, CampoVazio)` → 400 com a descrição de `PasswordTooShort` do descritor / «Indique a palavra-passe actual e a nova.» |
| `Seguranca/JsonInvalidoTests.cs` | `Pedido_CorpoIlegivel_Responde400EmProblemDetails` | `Com` de `(Entrar, Renovar) × (Nulo, Vazio, Malformado, TipoErrado)`, cada corpo com um marcador secreto quando o permite → 400, `detail` português, sem `errors`; nem a resposta nem os logs capturados contêm o marcador |
| idem | `Pedido_TipoDeConteudoNaoJson_Responde415EmProblemDetails` | `entrar` com `text/plain` → 415 «O corpo do pedido tem de ser application/json.» |

Unitários, sem SGBD (`SiGestaoExtensionsTests.cs`): `ExigePermissao_CodigoInvalido_LancaArgumentException` (`Theory`: `""`, `"semponto"`, `"a.B"`) e `MapSiGestao_SemUseSiGestao_LancaInvalidOperationException`. `Api.Contracts.Tests`: `IdaEVolta_PedidoMudarPalavraPasse_MantemValoresEmCamelCase` e `IdaEVolta_RespostaEu_MantemValoresEmCamelCase` (a lista compara-se elemento a elemento: a igualdade do record compara a referência).

**Contagem:** integração, 19 métodos e 41 casos por SGBD (82 no total): `PedidoTests` 12 e 25, `EuTests` 5 e 7, `JsonInvalidoTests` 2 e 9. Unitários: 2 no `Api.Tests`, 2 no `Api.Contracts.Tests`. **Membros novos** de produção: os do desenho. Nos testes: `ContadorComandos`, os enums dos casos e os auxiliares do `HostApi`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Identidade/Utilizador.cs`: setter do `MudarPalavraPasse` `private` → `internal`.
- `src/Simansoft.SiGestao.Api.Contracts/`: `PedidoMudarPalavraPasse.cs`, `RespostaEu.cs`, `RespostaEuEmpresa.cs` (novos); `SiGestaoJsonContext.cs` (dois `[JsonSerializable]`).
- `src/Simansoft.SiGestao.Api/`: `SiGestaoExtensions.cs` (registos, `UseSiGestao`, `MapSiGestao`); `AcessoActual.cs` e `ExigenciasExtensions.cs` (novos); `Seguranca/ExigenciaPedido.cs`, `Seguranca/PedidoMiddleware.cs`, `Seguranca/ResultadoAutorizacao.cs` e `Seguranca/EuEndpoints.cs` (novos); `Seguranca/AutenticacaoEndpoints.cs` (mensagem da sessão terminada `internal`).
- Testes (testador): `HostApi.cs`, `SiGestaoExtensionsTests.cs`, `ContadorComandos.cs`, `Seguranca/PedidoTests.cs`, `Seguranca/EuTests.cs`, `Seguranca/JsonInvalidoTests.cs`; `Api.Contracts.Tests/SiGestaoJsonContextTests.cs`.
- Documentação (documentador): ver «Etapas condicionais».

## Riscos

- **AOT:** `RequireAuthorization`, `AddAuthorization`, `IAuthorizationMiddlewareResultHandler`, `GetOrderedMetadata` e `TypedResults.SignIn` num endpoint autenticado são do framework e anotados; não foram provados com o gerador de delegates. Os endpoints de prova vivem nos testes, que correm em JIT; os de produção (`eu`) passam pelo gerador no build.
- **`ThrowOnBadRequest` com o gerador de delegates:** conferido com a sonda para os quatro corpos de 400; o 415 trata-se à parte, pelo estado da resposta. Se uma versão futura do framework deixar de lançar, os testes `Pedido_CorpoIlegivel_*` falham.
- **Regressão:** o `ThrowOnBadRequest` vale também para os endpoints da distro (é o que se quer: todas as rotas). Os endpoints anónimos não passam pelo middleware, por isso os testes da fase 5 não mudam. O `ResultadoAutorizacao` substitui o tratador por omissão; uma distro que registe o seu depois do `AddSiGestao` perde as respostas em `ProblemDetails`.
- **Ordem errada no pipeline:** um `UseRouting` explícito depois do `UseSiGestao` deixaria o middleware sem endpoint. Todos os endpoints com exigências levam `RequireAuthorization()`, e o `EndpointMiddleware` do ASP.NET Core recusa com excepção um endpoint com metadados de autorização que o `UseAuthorization` não viu; a guarda do `MapSiGestao` apanha o esquecimento do `UseSiGestao`.
- **Portabilidade:** só LINQ (junção, junção à esquerda, `IgnoreQueryFilters` com nome, comparação de `Guid`); leituras pela chave primária do `Utilizador` e pelo índice `IX_Acesso_Empresa_Utilizador`.
- **Concorrência:** um utilizador desactivado entre a query 1 e o fim do pedido acaba esse pedido (a secção 7 fala no pedido seguinte). As falhas da palavra-passe actual têm o limite da fase 5 com pedidos em paralelo. Duas mudanças da palavra-passe em simultâneo: uma dá `ConcurrencyFailure` (409).
- **Segurança:** o 403 do `X-Empresa` é o mesmo, com a mesma query, para uma empresa sem acesso e para uma que não existe. Nenhuma mensagem leva email, palavra-passe, token ou conteúdo do corpo; o middleware não escreve logs. Com um token de acesso roubado, a palavra-passe actual não se adivinha sem limite: cada erro conta para o bloqueio (dúvida 4).
- **Desempenho:** duas queries por pedido autenticado com empresa, sem cache, como a especificação manda.

## Limites conhecidos da fase 5

- **A renovação não anula o token de renovação anterior:** fica. Esta fase acrescenta a forma de terminar todas as sessões, a mudança da palavra-passe pelo próprio.
- **Nenhum endpoint aceitava o token de acesso; um token de utilizador inactivo ou com carimbo mudado só era recusado no `renovar`:** fecha-se aqui (passo 2 do middleware).
- **O store grava o contexto do pedido:** fica para a fase 8. O `POST eu/palavra-passe` grava pelo store, mas o contexto não tem mais nada pendente: o middleware e o `GET eu` só lêem sem tracking.
- **Bloqueio com pedidos em paralelo:** fica, e passa a valer também para as falhas da palavra-passe actual.
- **Instância não seguida com outra no contexto:** fica; o `GetUserAsync` devolve a instância seguida, por isso esta fase não chega a esse caminho.
- **Email com `U+0000` aceite pelo construtor do `Utilizador`:** fica; esta fase não cria utilizadores.

## Etapas condicionais

- **Revisão de dados: não.** O modelo, o `SiGestaoDbContext` e as migrações ficam iguais (critério 3); a única mudança no `Core` é a visibilidade de um setter, como na fase 5. As leituras entre empresas são `AsNoTracking` e o `IsolamentoInterceptor` recusa-as de outra forma.
- **Documentação: sim.** `docs/guias/api.md`: `UseSiGestao()` e a ordem do pipeline; autenticação por omissão no `/v1`; `X-Empresa` (400, 403, ignorado em pedidos anónimos); `EmpresaActual` e `AcessoActual`; os três metadados e o `RequireAuthorization` que trazem; `GET eu` e `POST eu/palavra-passe`; palavra-passe temporária; 401 em `ProblemDetails`; JSON inválido (substitui a secção «limite desta fase»); limites actualizados. `docs/guias/convencoes.md`: como um endpoint declara as suas exigências e lê o `AcessoActual`; só o middleware define a `EmpresaActual` num pedido HTTP. `docs/guias/testes.md`: os endpoints de prova do `HostApi` e o `ContadorComandos`. ADR: nenhum; o `UseSiGestao()` segue o ADR 0029 (autenticação, middleware, autorização), e a recusa do corpo ilegível fica antes dos três sem mudar essa ordem. `CHANGELOG.md`: não (só tipos e membros novos).

## Dúvidas, decididas

Aprovadas pelo responsável em 2026-12-13, todas com a recomendação.

1. **Onde fica a autenticação por omissão.** **Recomendação:** `RequireAuthorization()` no grupo `/v1`, como a dúvida 3 do índice decidiu (o OpenAPI da fase 7 fica de fora), e cada exigência chama também `RequireAuthorization()`, para valer num endpoint fora do grupo e para a ordem errada do pipeline dar excepção. Alternativa: `FallbackPolicy` global; obriga a marcar `AllowAnonymous` em tudo o que a distro quer público, incluindo o `/openapi/v1.json`.
2. **O middleware e os endpoints anónimos.** Um cliente que, depois de mudar a palavra-passe, continue a mandar o token antigo ao `entrar` ficaria preso num 401. **Recomendação:** nos endpoints com `AllowAnonymous` o middleware não faz nada, como num pedido anónimo; o `renovar` continua a recusar pelo seu lado. Também é o que a Auditoria espera (`AutorId` nulo nos endpoints anónimos). Alternativa: validar sempre que haja token.
3. **Alcance da palavra-passe temporária.** **Recomendação:** o 403 vale para qualquer pedido autenticado (rotas da distro e rotas que não existem incluídas), salvo as duas do `eu`, marcadas por metadados e não pelo caminho, e os endpoints anónimos (por isso o `renovar` funciona). Alternativa: só no grupo `/v1`.
4. **Palavra-passe actual errada no `POST eu/palavra-passe`.** A tabela da secção 7 põe «credenciais erradas» no 401, mas um 401 faria o cliente largar uma sessão válida. E o `ChangePasswordAsync` não conta falhas: com um token de acesso roubado, a palavra-passe actual adivinhava-se sem limite, e depois a conta ficava tomada. **Recomendação:** 400, com cada erro contado pelo `AccessFailedAsync` e, com a conta bloqueada, recusa sem conferir; o bloqueio é o mesmo do `entrar`. Alternativa: só o `ChangePasswordAsync`, mais curto e sem limite.
5. **401 sem token.** O esquema bearer responde 401 sem corpo, e a secção 7 quer os erros em `ProblemDetails`; a fase 7 vai documentar o 401 como `ProblemDetails`. **Recomendação:** o `ResultadoAutorizacao` (um tipo, poucas linhas). Alternativa: deixar o 401 sem corpo e documentá-lo assim.
6. **Forma da recusa do JSON inválido.** **Recomendação:** `ThrowOnBadRequest` ligado no `AddSiGestao` e a captura da `BadHttpRequestException` no `UseSiGestao()` (conferido com a sonda), mais o 415 pelo estado da resposta, com duas mensagens fixas, sem usar o texto da excepção, que pode trazer partes do corpo; cobre também os parâmetros de rota e de query mal formados da distro. O `title` fica o do RFC, como em todas as respostas da fase 5. Alternativa: `CustomizeProblemDetails`, que não apanha o corpo nulo ou vazio sem também ligar o `UseStatusCodePages`.
7. **Guarda contra o esquecimento do `UseSiGestao()`.** Sem ele, o `WebApplication` põe sozinho a autenticação e a autorização: os endpoints exigiriam autenticação, mas nenhuma exigência de empresa, permissão ou marca seria conferida, sem aviso. **Recomendação:** o `MapSiGestao()` lança excepção se o `UseSiGestao()` não tiver sido chamado antes (quando recebe o `WebApplication`). Alternativa: só a documentação.
8. **Tamanho.** São 9 ficheiros de produção, 7 de testes e 82 casos de integração; menor do que a fase 5. **Recomendação:** não dividir. Se o responsável preferir, a fronteira é entre 6a (`UseSiGestao`, middleware, exigências, `AcessoActual`, JSON inválido, `PedidoTests` e `JsonInvalidoTests`) e 6b (`eu`, `Utilizador.cs`, DTO, `EuTests`); a 6b reutiliza o `HostApi` da 6a.

## Acertos da revisão

### Primeiro regresso ao código (2026-12-13)

- **`X-Empresa` presente e vazio** (revisor, N3 por verificar): a presença decide-se por `Headers.ContainsKey`, para um cabeçalho vazio dar o 400 do plano mesmo que chegue sem valores. Teste: caso `Vazio` em `XEmpresa_ValorInvalido_Responde400`.
- **Recusas do Kestrel que não são 400** (revisor, N1 de baixa gravidade): um 413 ou um 408 mantém o estado, mas leva «O pedido não se consegue ler.» em vez da mensagem do JSON. Sem teste: o `TestServer` não aplica o limite do corpo.
- **Glossário:** entrou «Acesso actual».
- **Desvio aceite:** `AddRouting()` no `AddSiGestao`, porque a autorização precisa do `EndpointDataSource` num contentor validado ao construir; é `TryAdd` e o `WebApplication` já o tem.
- **Para decisão do responsável:** o 401 não leva `WWW-Authenticate: Bearer` (registado para a fase 7 no índice e no guia).
- **Verificação local incompleta:** o motor do Docker deixou de responder depois do código; os testes de integração desta fase foram verificados só no CI.

### Correcção de um teste pelo CI (2026-12-13)

- **`XEmpresa_ValorInvalido_Responde400`, caso `Vazio`:** no primeiro CI (commit `73d3890`) só este caso falhou (200 em vez de 400); os outros testes de integração passaram. O `HttpClient` não envia um cabeçalho de valor vazio, por isso o pedido chegava sem `X-Empresa`. O caso passa a pôr o cabeçalho directamente no `HttpContext` do `TestServer`. O código de produção não mudou.

### Segundo regresso ao código (2026-12-13), pela revisão do Copilot

1. **A palavra-passe nova igual à actual desligava a marca da palavra-passe temporária** sem a substituir. O `POST eu/palavra-passe` recusa-a, depois de conferir a actual: 400 «A palavra-passe nova tem de ser diferente da actual.»; nada muda (hash, carimbo e marca iguais).
2. **O `CheckPasswordAsync` grava quando o hash precisa de ser refeito** (`SuccessRehashNeeded`): muda o hash e o carimbo antes de a nova ser validada, e uma nova recusada terminava as sessões sem devolver tokens. A actual passa a conferir-se pelo `IPasswordHasher<Utilizador>.VerifyHashedPassword`, sem gravar; o `ChangePasswordAsync` grava o hash novo de qualquer forma.
3. **Uma mudança bem-sucedida não repunha `TentativasFalhadas`.** O contador volta a zero na mesma gravação da mudança (pelo store, em memória, antes do `ChangePasswordAsync`).
4. **O `MapSiGestao()` sobre um grupo de rotas não detectava a falta do `UseSiGestao()`.** A guarda passa a ler a marca nas `Properties` do `IApplicationBuilder` que qualquer `IEndpointRouteBuilder` cria (`CreateApplicationBuilder()`), que partilham as do `WebApplication`.
5. **Uma política com outro esquema de autenticação contornava as exigências:** o middleware via o pedido como anónimo e não conferia nada, e o `UseAuthorization()` autenticava depois pelo outro esquema. Num endpoint que não é anónimo e tem exigências (`ExigenciaPedido`), um pedido que o esquema bearer não autenticou responde logo 401 «É preciso entrar para usar este recurso.». O siGestão só valida sessões do seu esquema bearer; um endpoint da distro sem exigências e com política de outro esquema fica à responsabilidade da distro (registado no guia).

### Terceiro regresso ao código (2026-12-13), autorizado pelo responsável

- **Identidades misturadas com outro esquema** (revisão do Copilot ao commit `77871b9`): num endpoint com exigências do siGestão e uma política que aceite outro esquema de autenticação, um pedido com o token bearer do utilizador A e a credencial de outro esquema do utilizador B passava o middleware como A (sessão, empresa e permissões de A) e a autorização trocava depois o `ctx.User` por B. O endpoint corria com a identidade de B e as permissões de A. O `AGENTS.md` manda parar ao terceiro regresso; o responsável autorizou-o («Sim, corrige já»).
- **Código:** num endpoint com pelo menos uma `ExigenciaPedido`, o middleware combina a política do endpoint (`AuthorizationPolicy.CombineAsync` com o `IAuthorizationPolicyProvider`, os `IAuthorizeData` e as `AuthorizationPolicy` dos metadados) e, se ela nomear algum esquema que não seja o `IdentityConstants.BearerScheme`, lança `InvalidOperationException` («O endpoint … tem exigências do siGestão e uma política com outro esquema de autenticação; só o esquema bearer do siGestão é aceite.»). É um erro de configuração da distro: falha em todos os pedidos a esse endpoint (500), antes de ler a base. Substitui, para esses endpoints, o 401 do segundo regresso (item 5), que continua a valer para os endpoints com exigências e sem outro esquema.
- **Testes:** `Exigencia_OutroEsquemaDeAutenticacao_Responde401` passa a `Exigencia_PoliticaComOutroEsquema_LancaInvalidOperationException`, com os casos `SoOutroEsquema`, `BearerEOutroEsquema` (as duas credenciais, de utilizadores diferentes) e `SoBearer`; em todos o pedido lança a excepção (o `TestServer` propaga-a). Um teste novo confirma que um endpoint com exigências e sem outro esquema continua a responder 401 a um pedido sem token.

### Quarto regresso ao código (2026-12-14), autorizado pelo responsável

Pela revisão do Copilot ao commit `b4ec7ec`. O responsável autorizou-o («Sim, corrige já»). Os dois casos, como o do terceiro regresso, são erros de configuração da distro e falham com `InvalidOperationException` (erro 500) em cada pedido a um endpoint com exigências (`ExigenciaPedido`), antes de ler a base:

- **Exigências num endpoint anónimo:** um endpoint com `ExigenciaPedido` e `IAllowAnonymous` (por exemplo, herdado de um grupo com `AllowAnonymous()`) saltava o middleware e a autorização. Mensagem: «O endpoint {nome} tem exigências do siGestão e está marcado como anónimo.». O ramo dos anónimos passa a vir depois desta verificação; os endpoints anónimos sem exigências (`entrar`, `renovar`) ficam como estão.
- **Outro esquema por omissão:** se o esquema de autenticação por omissão (`IAuthenticationSchemeProvider.GetDefaultAuthenticateSchemeAsync()`) não for o `IdentityConstants.BearerScheme`, o `ctx.User` pode vir de outro esquema e a política só com o bearer autentica outro utilizador. Mensagem: «O endpoint {nome} tem exigências do siGestão e o esquema de autenticação por omissão não é o bearer do siGestão.».
- **Testes:** `Exigencia_EndpointAnonimo_LancaInvalidOperationException` (endpoint de prova com `AllowAnonymous()` e `ExigePermissao`) e `Exigencia_OutroEsquemaPorOmissao_LancaInvalidOperationException` (anfitrião com outro esquema por omissão). Os testes de `entrar` e `renovar` confirmam que os anónimos sem exigências continuam a funcionar.

### Quinto regresso ao código (2026-12-14), autorizado pelo responsável

Pela revisão do Copilot ao commit `faa6d9b`, autorizado pelo responsável («Sim, corrige já»). O middleware e o `GET eu` liam o identificador do utilizador sempre em `ClaimTypes.NameIdentifier`. Com `IdentityOptions.ClaimsIdentity.UserIdClaimType` configurado com outro tipo, os tokens emitidos são válidos mas todos os pedidos autenticados respondiam 401. Os dois passam a ler o tipo configurado, como o carimbo já fazia. Teste: `ObterEuAsync_ComOutroTipoDeClaimDoIdentificador_Responde200`.

### Sexto regresso ao código (2026-12-14), autorizado pelo responsável

Pela revisão do Copilot ao commit `1b2cfa6`, autorizado pelo responsável, que prefere corrigir já a adiar («Adiar a correcção de um problema, complica alterações futuras.»).

- **Exigências sem `UseSiGestao()`:** as exigências eram só metadados que o middleware lê. Uma distro que mapeie `.ExigePermissao(...)` sem chamar `UseSiGestao()` recebia a autenticação e a autorização implícitas do `WebApplication`, e qualquer utilizador autenticado chegava ao endpoint. As exigências passam a juntar à política do endpoint o requisito `PedidoTratado`, que é o seu próprio handler (o `PassThroughAuthorizationHandler` do ASP.NET Core corre-o, sem registo) e só passa quando o middleware marcou o pedido em `HttpContext.Items`, depois de conferir todas as exigências. Sem o middleware, a autorização recusa (403).
- **Outro esquema por omissão em endpoints sem exigências:** a guarda do esquema por omissão (quarto regresso) passa a valer para todos os endpoints que não são anónimos, e não só para os que têm exigências: o `UseSiGestao()` só valida sessões do bearer do siGestão, e uma política que nomeie o bearer só o autenticaria depois do middleware. O siGestão passa a exigir que o seu bearer seja o esquema de autenticação por omissão da aplicação. Os pedidos sem endpoint (404) não são afectados. A mensagem passa a «O endpoint {nome} passa pelo siGestão e o esquema de autenticação por omissão não é o bearer do siGestão.».
- **Testes:** `Exigencias_SemUseSiGestao_Responde403` (unitário, sem base, com o esquema de teste por omissão) e `SemExigencias_OutroEsquemaPorOmissao_LancaInvalidOperationException` (`/v1/teste/autenticado`).

### Sétimo regresso ao código (2026-12-14), autorizado pelo responsável

Pela revisão do Copilot ao commit `0337ff0`, autorizado pelo responsável («Sim, corrige já»).

- **Exigências anónimas sem o middleware:** sem `UseSiGestao()`, uma rota com exigências que herde `AllowAnonymous()` ficava aberta, porque a autorização salta as rotas anónimas e a guarda estava no middleware. A guarda passa para a montagem da rota: as exigências juntam uma convenção `Finally` que lança `InvalidOperationException` («O endpoint {nome} tem exigências do siGestão e está marcado como anónimo.») quando os metadados finais têm `IAllowAnonymous`. A guarda do middleware (quarto regresso) sai, porque nenhuma rota assim chega a existir; o endpoint de prova `/v1/teste/anonimo-com-exigencia` sai do anfitrião de testes e o teste passa a unitário.
- **Política por omissão anulada:** a política explícita do sexto regresso fazia o `AuthorizationPolicy.CombineAsync` deixar de juntar a `DefaultPolicy`. O requisito `PedidoTratado` passa a vir da `ExigenciaPedido`, que implementa `IAuthorizationRequirementData`, e as exigências voltam a acrescentar só `RequireAuthorization()`, que usa a política por omissão.
- **Rotas inexistentes:** sem endpoint, o middleware deixava passar o pedido sem as verificações comuns. Passa a tratá-lo como um endpoint sem exigências: com token, confere o utilizador, o carimbo, a palavra-passe temporária e o `X-Empresa`; sem token, segue para o 404.
- **Testes:** `Exigencias_AnonimasSemUseSiGestao_LancaInvalidOperationException` (unitário, grupo com `AllowAnonymous()`), `Exigencia_PoliticaPorOmissaoPersonalizada_Responde403` (a `DefaultPolicy` exige uma claim que o token não tem) e `RotaInexistente_PalavraPasseTemporaria_Responde403` e `RotaInexistente_ComToken_Responde404`.

### Oitavo regresso ao código (2026-12-14), autorizado pelo responsável

Pela revisão do Copilot ao commit `1fdbce8`, autorizado pelo responsável («Sim, corrige já»). É uma regressão do sétimo regresso: a guarda das exigências anónimas passou para a convenção `Finally` do `Exigir`, mas o grupo `eu` juntava a `ExigenciaPedido` directamente com `WithMetadata` e ficava sem ela. Com `MapGroup("").AllowAnonymous().MapSiGestao()`, o `GET eu` respondia a um token revogado ou de um utilizador inactivo.

- **Código:** o grupo `eu` passa a declarar a exigência pelo `Exigir` (que fica `internal`), com a guarda de montagem e o `RequireAuthorization()` das outras exigências. Nenhum outro sítio cria uma `ExigenciaPedido` fora do `Exigir`.
- **Teste:** `MapSiGestao_GrupoAnonimo_LancaInvalidOperationException` (unitário, sem base): o `MapSiGestao()` real dentro de um grupo com `AllowAnonymous()` lança ao construir os endpoints, com a mensagem «está marcado como anónimo».

### Nono regresso ao código (2026-12-14), autorizado pelo responsável

Pela revisão do Copilot ao commit `75a81cc`, autorizado pelo responsável («Sim, corrige já»). O `RequireAuthorization()` do grupo `/v1` só exige autenticação pela política por omissão, e o ASP.NET Core deixa de a juntar quando o endpoint tem uma política explícita. Um endpoint da distro no `/v1`, sem exigências e com uma política explícita que não exija utilizador (por exemplo `RequireAuthorization(p => p.RequireAssertion(_ => true))`), aceitava pedidos sem token.

- **Código:** o grupo `/v1` junta um metadado que implementa `IAuthorizationRequirementData` e devolve o `DenyAnonymousAuthorizationRequirement`. Soma-se a qualquer política do endpoint sem anular a política por omissão. Os endpoints anónimos (`entrar`, `renovar`) não são afectados, porque a autorização salta-os.
- **Teste:** `MapSiGestao_PoliticaExplicitaSemToken_Responde401` (unitário, sem base): um endpoint da distro no `/v1` com uma política explícita permissiva responde 401 a um pedido sem token.

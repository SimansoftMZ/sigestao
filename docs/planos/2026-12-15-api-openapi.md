# Fase 7 da identidade — `api-openapi`

Fase 7 de `docs/planos/2026-12-10-identidade.md`. Contrato: secções 6 («Chaves da Data Protection»), 9 (OpenAPI, versionamento, documentação obrigatória) e 10 (testes do `Comunidade.Tests`) de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0022 (etiquetas «Módulo — Recurso»), 0026 (licenças), 0028 e 0029 (três chamadas, `/openapi/v1.json`, documentação obrigatória). Decisões do índice: 1 (todas as linhas do CI contam), 2 (`AddSiGestao<TContexto>()`), 3 (o documento é público na Comunidade). **Conferido no código:** os quatro endpoints devolvem `IResult` sem `Produces`, por isso o OpenAPI não lhes conhece as respostas; o `AccessTokenResponse` não está em nenhum `JsonSerializerContext`; o `Comandos.ExecutarAsync` constrói e arranca o host no mesmo método e não chama `AddSiGestao`; todos os 401 da API passam pelo `PedidoMiddleware.RecusarAsync`, pelo `ResultadoAutorizacao` ou pelo `Recusar` dos endpoints, e nenhum põe `WWW-Authenticate`. **Sem migração e sem mudança no modelo.**

## Objectivo

Servir o documento OpenAPI `v1` com o esquema bearer, o `X-Empresa`, as respostas `ProblemDetails`, os comentários XML dos DTO e as etiquetas, provado por um teste que falha com um endpoint sem documentação; e ligar a API na Comunidade, com as chaves da Data Protection em `ProteccaoDados:Pasta`. O mesmo pull request faz três acertos de documentação pedidos pelo responsável.
**Fora:** endpoints novos (fases 8 a 10); `criar-administrador` (fase 11); índice na tabela `Utilizador`; bloqueio com pedidos em paralelo; rotação do token de renovação; cifra das chaves em repouso; HTTPS no código da Comunidade (só no guia); `Api.Client` e CORS (Fase 3).

## Critérios de aceitação

1. `dotnet build` passa; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGenericType|JsonSerializer\.(Serialize|Deserialize)\(" src/Simansoft.SiGestao.Api src/Simansoft.SiGestao.Api.Contracts` saem vazios. Um aviso `IL2xxx`/`IL3xxx` pára a fase e volta ao responsável.
2. `Directory.Packages.props` só ganha `Microsoft.AspNetCore.OpenApi` 11.0.0; `dotnet list src/Simansoft.SiGestao.Api package --include-transitive` só mostra de novo esse e o `Microsoft.OpenApi`, ambos MIT (licença conferida no nuget.org e escrita na descrição do pull request).
3. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/Simansoft.SiGestao.Comunidade.Data src/Simansoft.SiGestao.Comunidade.Migrations.* src/Simansoft.SiGestao.SampleData` sai vazio.
4. Os testes da tabela passam em todas as linhas do CI; os de integração têm o trait `Sgbd`; os sem base passam também localmente, com o Docker parado (filtrando o trait `Sgbd`).
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; `ComandosTests`, `SemearTests` e os testes do `Api.Tests` das fases 5 e 6 passam sem mudanças, salvo os acrescentos da tabela.
6. Acertos: `rg "A API ainda não existe" docs/guias/convencoes.md` sai vazio; `rg "pull/84" CHANGELOG.md` dá uma linha; `rg "U\+0000" docs/planos/2026-12-10-identidade.md` encontra a secção da fase 8.

## Desenho

- **`Api`:** `AddSiGestao` chama `AddOpenApi("v1", DocumentacaoOpenApi.Configurar)` e insere `ApiJsonContext` (novo, `internal`, `[JsonSerializable(typeof(AccessTokenResponse))]`) na cadeia do JSON. `DocumentacaoOpenApi` (novo, `internal static`, transformadores por delegate, sem activação por tipo): no documento, título «siGestão», versão `v1` e esquema `Bearer` (`http`, `bearer`, tokens opacos do `entrar`); em cada operação, lê os metadados do endpoint — sem `IAllowAnonymous`: requisito `Bearer` e `ProblemDetails` 400, 401 e 403 (o `X-Empresa` é conferido em qualquer pedido autenticado); com `ExigenciaPedido` de empresa ou permissão: parâmetro `X-Empresa` obrigatório, `format: uuid`, com descrição; com corpo: 400 e 415. Só acrescenta respostas que o endpoint não declarou, sempre com descrição em português (dúvida 2).
- **Endpoints:** `WithTags("Segurança — Autenticação")` e `WithTags("Segurança — Eu")` nos grupos; `WithSummary`, `WithDescription`, `Produces<AccessTokenResponse>`/`Produces<RespostaEu>` e `ProducesProblem` próprios (`entrar`/`renovar` 401; `eu/palavra-passe` 409) em cada um.
- **XML:** o `Api.csproj` passa o XML do `Api.Contracts` ao gerador de comentários do `Microsoft.AspNetCore.OpenApi` como `AdditionalFiles` (o mecanismo da Microsoft para assemblies referidos).
- **`WWW-Authenticate` (dúvida 1):** `RecusarCorpoIlegivelAsync`, o primeiro do `UseSiGestao()`, regista um `OnStarting` que põe `WWW-Authenticate: Bearer` em qualquer 401 sem o cabeçalho.
- **Comunidade:** `RegistarServicos` acrescenta `AddSiGestao<ComunidadeDbContext>()`. Novo `public static WebApplication ConstruirHost(WebApplicationBuilder construtor, string sgbd, string cadeiaLigacao)`: `RegistarServicos`; `AddDataProtection().SetApplicationName("Simansoft.SiGestao.Comunidade")` e, com `ProteccaoDados:Pasta` preenchida, `PersistKeysToFileSystem` (dúvida 3); `Build`; `UseSiGestao()`; `MapSiGestao()`; `MapOpenApi().AllowAnonymous()` (dúvida 4). O `ExecutarAsync` passa a usá-lo; `migrar` e `semear` não mudam. O `.csproj` refere o `Api`.

## Testes a escrever

Testador. **Infra-estrutura:** `Comunidade.Tests/HostComunidade.cs` (novo): `CriarAsync(configuracao?, mapearExtra?, ContentRootPath?)` constrói com `WebApplication.CreateBuilder`, `UseTestServer()` e `Comandos.ConstruirHost(…, Sgbd.PostgreSql, "Host=ficticio;Database=x")` (não liga à base) e arranca; `LerDocumentoAsync()`. `VerificarDocumentacao(JsonDocument) → IReadOnlyList<string>` (falhas): cada operação com `summary`, `description`, uma etiqueta `^\p{Lu}.+ — \p{Lu}.+$`, uma resposta 2xx, e as respostas das regras do desenho; cada 4xx com `application/problem+json`; cada resposta com descrição diferente da frase inglesa do estado (`ReasonPhrases`). `.csproj`: `Microsoft.AspNetCore.TestHost` e `JsonSerializerIsReflectionEnabledByDefault=false` (dúvida 5).

| Ficheiro | Nome | Base | Entrada → resultado esperado |
|---|---|---|---|
| `Comunidade.Tests/OpenApiTests.cs` | `Documento_EsquemaBearer_SoNasOperacoesAutenticadas` | Não | `securitySchemes.Bearer` `http`/`bearer`; `security` nas duas do `eu`, ausente em `entrar` e `renovar` |
| idem | `Documento_XEmpresa_SoNasOperacoesQueExigemEmpresa` | Não | extra `/v1/teste/empresa` (`.ExigeEmpresa()`) e `/v1/teste/permissao` (`.ExigePermissao("Empresa.Alterar")`), documentados → `X-Empresa` `in: header`, obrigatório, `uuid`; ausente nas quatro reais |
| idem | `Documento_TodasAsOperacoes_DocumentadasComAsRespostasQuePodemDar` | Não | `VerificarDocumentacao` vazio; estados exactos: `entrar` e `renovar` {200, 400, 401, 415}, `GET eu` {200, 400, 401, 403}, `POST eu/palavra-passe` {200, 400, 401, 403, 409, 415} |
| idem | `Documento_EndpointSemDocumentacao_VerificacaoFalha` | Não | extra `MapGet("/v1/teste/sem-documentacao")` sem metadados → falhas com o caminho (resumo, descrição, etiqueta) |
| idem | `Documento_Dto_TemDescricoesDosComentariosXml` | Não | `PedidoEntrar.email` «Email do utilizador.»; `RespostaEu` com a descrição do `<summary>` |
| idem | `Rotas_DaApi_DebaixoDeV1PorModulo` | Não | cada `RouteEndpoint` salvo `/openapi/{documentName}.json`, e cada caminho do documento, casa com `^/v1/[a-z]+/`; hoje todos `/v1/seguranca/` |
| `Comunidade.Tests/ComandosTests.cs` | `ConstruirHost_ValidacaoDeAmbitos_ResolveServicosDoApi` | Não | `ValidateScopes` e `ValidateOnBuild` → constrói; no âmbito, `SiGestaoDbContext` é o `ComunidadeDbContext`; `UserManager<Utilizador>` e `AcessoActual` resolvem |
| idem | `ProteccaoDados_PorPasta_TokenValeNoOutroHostSoComAMesmaPasta` | Não | `Theory` (`MesmaPasta`, `PastasDiferentes`), dois hosts com `ContentRootPath` diferentes: o `BearerTokenProtector` de A protege um bilhete; o de B desprotege-o / devolve nulo; a pasta tem o ficheiro da chave |
| idem | `HostComunidade_UtilizadorGravadoDepoisDeMigrar_EntraEObtemEu` | Sim | `Sgbds.Todos`: `migrar`, `UserManager.CreateAsync` pelos serviços do host, `entrar` → 200 com tokens; `GET eu` com o token → 200 com o email |
| `Api.Tests/SiGestaoExtensionsTests.cs` | `Resposta401_SemToken_LevaWwwAuthenticateBearer` | Não | host como o de `MapSiGestao_PoliticaExplicitaSemToken_Responde401` → 401 com `WWW-Authenticate: Bearer` |
| `Api.Tests/Seguranca/PedidoTests.cs` | `Resposta401_PorCaso_LevaWwwAuthenticateBearer` | Sim | `Com(SessaoTerminada, EntrarErrado, RenovarInvalido)` → 401, `ProblemDetails` e `WWW-Authenticate: Bearer` |

Os dois de `WWW-Authenticate` só entram se o responsável aprovar a dúvida 1. **Contagem:** 9 métodos sem base (10 casos); 2 com base (4 casos por SGBD, 8 no total).

## Ficheiros a tocar

- `Directory.Packages.props`: `Microsoft.AspNetCore.OpenApi` 11.0.0.
- `src/Simansoft.SiGestao.Api/`: `.csproj` (pacote; XML do `Api.Contracts` em `AdditionalFiles`); `SiGestaoExtensions.cs` (`AddOpenApi`, `ApiJsonContext`); `DocumentacaoOpenApi.cs` e `ApiJsonContext.cs` (novos); `Seguranca/AutenticacaoEndpoints.cs` e `Seguranca/EuEndpoints.cs` (etiquetas, resumos, respostas); `Seguranca/PedidoMiddleware.cs` (`WWW-Authenticate`).
- `src/Simansoft.SiGestao.Comunidade/`: `Comandos.cs` (`AddSiGestao`, `ConstruirHost`, Data Protection); `.csproj` (referência ao `Api`).
- Testes (testador): os da tabela, `HostComunidade.cs` e o `.csproj` do `Comunidade.Tests`.
- Acertos (documentador): **índice**, secção da fase 8, «Herdado das fases 5 e 6»: (a) o construtor do `Utilizador` aceita um email com U+0000 e a gravação falha no PostgreSQL — a fase 8 recusa-o (construtor ou endpoint) com 400, com teste; (b) o `UtilizadorStore` grava o contexto do pedido (`CreateAsync`/`UpdateAsync` chamam o `SaveChangesAsync` partilhado), como o `api.md` já diz. **`CHANGELOG.md`**, «Por publicar»: `MapSiGestao()` (`Simansoft.SiGestao.Api`, [#84](https://github.com/SimansoftMZ/sigestao/pull/84)) lança `InvalidOperationException` sem `UseSiGestao()` antes e exige autenticação em todo o `/v1`, também nos endpoints da distro, que eram anónimos desde o #83; adaptar: `app.UseSiGestao()` antes de `app.MapSiGestao()` e `AllowAnonymous()` nos endpoints que devam ficar públicos. **`convencoes.md`**, linha 113: «A API já existe, mas nenhum endpoint chama ainda o `GestorAcessos`; os das fases 8 e 10 traduzem as excepções assim».

## Riscos

- **AOT:** o gerador de comentários XML não foi provado (secção 14 da especificação); se der aviso, pára e, com o responsável, as descrições ficam só nos metadados e o teste dos DTO muda. Sem `ApiJsonContext`, o esquema do `AccessTokenResponse` falha com a reflexão desligada; o `.csproj` dos testes prova-o.
- **Regressão:** `migrar` e `semear` passam a construir o pipeline (sem o correr); os testes existentes cobrem. O executável sem argumentos passa a servir a API em HTTP: o HTTPS é da distro e do guia. O `AddOpenApi("v1")` no `AddSiGestao` colide com um `AddOpenApi("v1")` da distro (nada publicado).
- **Segurança:** o documento público lista as rotas (decisão 3 do índice); a pasta das chaves fica sem cifra e quem a lê forja tokens (guia: permissões restritas). O `WWW-Authenticate` não leva `error=`, para não dizer se o token expirou ou foi revogado.
- **Concorrência:** dois hosts que arrancam com a pasta vazia podem criar duas chaves; ambas valem. **Portabilidade:** sem SQL nem modelo novo; o teste de integração corre nos dois SGBD.
- **Verificação local:** o Docker está parado; os testes com base só se verificam no CI, como na fase 6.

## Etapas condicionais

- **Revisão de dados: não.** Nem modelo, nem migrações, nem `DbContext` (critério 3).
- **Documentação: sim.** `criar-uma-distro.md` (três chamadas com `AddSiGestao<TContexto>()`, `MapOpenApi()` e como o proteger, `ProteccaoDados:Pasta`, nome da aplicação, HTTPS obrigatório; o host sem argumentos serve a API); `convencoes.md` (documentação obrigatória, etiquetas «Módulo — Recurso», respostas do pipeline postas pelo transformador; linha 113); `api.md` (secção OpenAPI; `WWW-Authenticate`; tirar a fase 7 de «Ainda não existe» e o limite do 401); `testes.md` (`HostComunidade` e `VerificarDocumentacao`); índice e `CHANGELOG.md` (acertos). ADR: nenhum (o 0029 já decide o OpenAPI e a documentação obrigatória).

## Dúvidas para o responsável

1. **401 com `WWW-Authenticate: Bearer`?** **Recomendação: sim**, em todos os 401 (pipeline, `entrar`, `renovar`, endpoints da distro), pelo `OnStarting` do primeiro middleware: o RFC 9110 (15.5.2) exige-o e o RFC 6750 diz o valor; uma linha e um teste. Sem `error=`. Alternativa: manter sem, e documentar o desvio.
2. **Respostas do pipeline no OpenAPI.** **Recomendação:** o transformador põe-nas a partir dos metadados de cada endpoint (400/401/403 do pedido autenticado, `X-Empresa`, 400/415 do corpo); o endpoint declara só as suas. Não contraria o ADR 0029: a declaração continua nos metadados do endpoint. Alternativa: cada endpoint repete os `ProducesProblem` (22 endpoints, fácil de esquecer; o teste apanharia).
3. **Nome da aplicação na Data Protection.** **Recomendação:** fixo, `Simansoft.SiGestao.Comunidade`; por omissão é a pasta do conteúdo, e duas instâncias noutras pastas recusariam os tokens uma da outra mesmo com a mesma pasta de chaves.
4. **`MapOpenApi().AllowAnonymous()`.** **Recomendação: sim**, para um token velho ou a palavra-passe temporária não darem 401/403 no documento, que a decisão 3 do índice já faz público.
5. **Reflexão JSON desligada no `Comunidade.Tests`**, como no `Api.Tests`. **Recomendação: sim**, para o documento provar que todos os esquemas vêm de source generators.
6. **Tamanho.** O plano passa das 60 linhas, sobretudo pela tabela e pelos acertos, que são só documentação; são 7 ficheiros de produção e 11 testes. **Recomendação:** não dividir. Se o responsável preferir, 7a = Comunidade ligada (`ConstruirHost`, Data Protection, `WWW-Authenticate`, testes do `ComandosTests` e do `Api.Tests`, acertos) e 7b = OpenAPI (pacote, transformador, documentação dos endpoints, `OpenApiTests`); a 7b reutiliza o `ConstruirHost` da 7a.

## Primeiro regresso ao código (achados N1 da revisão)

1. **Resposta `default`.** O transformador faz `int.Parse` a cada chave de `operacao.Responses`; um endpoint com resposta sem estado (chave `default`) lança `FormatException` e o `/openapi/v1.json` dá 500. Teste: um endpoint extra com `.ProducesDefault()` (ou equivalente) num host de teste; o documento gera-se e responde 200. Código: ignorar as chaves não numéricas.
2. **`MapOpenApi().AllowAnonymous()` sem teste.** Testes: o documento responde 200 com `Authorization: Bearer lixo` (sem base).
3. **`WWW-Authenticate` já posto.** Teste: um 401 cujo endpoint põe o seu próprio `WWW-Authenticate` mantém-no (o `OnStarting` não o sobrescreve).

## Segundo regresso ao código (revisão do Copilot ao pull request 85)

Autorizado pelo responsável («Sim, corrige os sete»). É o último regresso dentro do limite.

1. **Rota pública fora do grupo.** Um `app.MapGet` sem metadados de autorização não leva o requisito Bearer nem as respostas 400/401/403. Uma rota conta como protegida quando não é anónima e tem `IAuthorizeData` ou `IAuthorizationRequirementData` nos metadados, ou quando há `FallbackPolicy`. Teste: endpoint extra sem autorização, no documento sem `security` nem 401/403; com `FallbackPolicy`, com eles.
2. **`X-Empresa` duplicado.** Se a operação já tem o cabeçalho (nome comparado sem distinguir maiúsculas), reutiliza-se e fica obrigatório. Teste: endpoint com `ExigeEmpresa()` e `[FromHeader(Name = "X-Empresa")]`; um só parâmetro, obrigatório.
3. **Descrição do 400.** Uma descrição única, composta: o `X-Empresa` em falta ou inválido só se o endpoint o exige; o corpo ilegível ou com campos em falta só se há corpo. Teste: `POST /v1/seguranca/eu/palavra-passe` não menciona `X-Empresa` e menciona o corpo.
4. **Descrições genéricas.** Estados sem texto próprio (400, 403, 404, 409, 415, 422, 500, entre outros) ganham um texto genérico em português, só quando a descrição é a frase inglesa ou está vazia; o texto do 409 deixa de falar só da conta. Teste: endpoint da distro com `ProducesProblem(404)`; o documento passa no `VerificarDocumentacao`.
5. **Nome da aplicação configurável.** `ProteccaoDados:Aplicacao`, com `Simansoft.SiGestao.Comunidade` por omissão. Teste: dois hosts com a mesma pasta e nomes diferentes não aceitam os tokens um do outro.
6. **Teste da sessão terminada.** O caso `SessaoTerminada` passa a emitir um token válido, mudar o carimbo com `UpdateSecurityStampAsync` e reutilizar o token antigo (SGBD).
7. **Teste do documento público.** Um bilhete protegido pelo host, com validade futura e sem os identificadores da sessão: o documento responde 200 (sem base). Falha sem o `AllowAnonymous()`.

Documentação: `criar-uma-distro.md` e `api.md` (`ProteccaoDados:Aplicacao`).

## Terceiro regresso ao código (N1 da revisão do segundo regresso)

Autorizado pelo responsável («Sim, corrige já»), acima do limite de dois.

1. **409 da palavra-passe.** O texto genérico do 409 apagou a causa real de `POST /v1/seguranca/eu/palavra-passe`. O endpoint declara a sua própria descrição do 409 («A conta foi alterada entretanto; tente de novo.»), que o transformador mantém por não ser a frase inglesa. Teste: a descrição do 409 dessa operação fala da conta; o 409 sem texto próprio continua genérico.
2. **400 das rotas protegidas.** O pipeline responde 400 a um `X-Empresa` repetido, vazio ou sem GUID em qualquer pedido autenticado (`api.md`). Numa rota protegida que não exige empresa, o 400 menciona o `X-Empresa` inválido quando enviado, sem dizer «em falta»; nas que exigem empresa, mantém «em falta ou inválido». Teste: o 400 de `POST /v1/seguranca/eu/palavra-passe` e o de `GET /v1/seguranca/eu` mencionam o `X-Empresa` sem «em falta»; o teste que exigia a ausência do `X-Empresa` passa a exigir a ausência de «em falta». Uma rota pública continua sem 400 do pipeline.

Documentação: `api.md` (o 400 das rotas protegidas).

## Quarto regresso ao código (segunda revisão do Copilot ao pull request 85)

Autorizado pelo responsável («Sim, corrige os quatro»). Tudo em `DocumentacaoOpenApi.cs`, com a lógica do `PedidoMiddleware`.

1. **Políticas concretas.** Uma rota conta como protegida também com metadados `AuthorizationPolicy` (por exemplo, `RequireAuthorization(p => p.RequireAuthenticatedUser())`). Teste: rota fora do grupo com essa sobrecarga, sem `FallbackPolicy`; o documento tem `security` e 400/401/403.
2. **Esquema da política efectiva.** A política combina-se como no middleware (`AuthorizationPolicy.CombineAsync` com `IAuthorizeData` e `AuthorizationPolicy`; sem metadados, a `FallbackPolicy`). Se a política nomeia esquemas e nenhum é o bearer do siGestão, a operação não leva o requisito `Bearer` (a distro documenta o seu esquema); mantém 401 e 403. Teste: rota com uma política só de outro esquema; sem `Bearer` no `security`.
3. **Query não é cabeçalho.** Só se reutiliza um parâmetro `X-Empresa` com `In == Header`; uma query com o mesmo nome fica como está e o cabeçalho obrigatório acrescenta-se. O mesmo no `VerificarDocumentacao` do `HostComunidade`. Teste: `ExigeEmpresa()` com `[FromQuery(Name = "X-Empresa")]`; a query não fica obrigatória e há um cabeçalho `X-Empresa` obrigatório.
4. **Recusas condicionais.** Uma rota que não é anónima nem tem autorização passa pelo middleware quando traz um bearer válido. Documenta-se a autenticação como opcional (`security` com um requisito vazio e o `Bearer`) e as respostas 400 (com o `X-Empresa` inválido quando enviado), 401 e 403. Teste: a rota pública fora do grupo passa a ter isto; uma rota com `AllowAnonymous()` continua sem `security` nem respostas do pipeline.

Documentação: `api.md` (secção OpenAPI).

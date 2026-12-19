# Fase 2 das passkeys e fornecedores externos — `sessao-recente`

Fase 2 de `docs/planos/2026-12-18-passkeys-externos.md` (dúvidas 2 e 6). Contrato: secções 4 e 8 («Sessão recente») de `docs/especificacoes/2026-11-30-passkeys-externos-design.md`; ADR 0003, 0019 e 0023. **Conferido no código:** todas as emissões (`PasswordSignInAsync` do `entrar`, `CreateUserPrincipalAsync` do `renovar`, `eu/palavra-passe`, `convites/aceitar` e `registo/concluir`) passam pelo `IUserClaimsPrincipalFactory<Utilizador>` do `SignInManager`; o `OpcoesIdentidade.Ler` lê à mão e o `MapSiGestao` resolve-o no arranque, pelo que uma excepção nele impede o host de arrancar; as exigências vivem em `ExigenciaPedido`, conferidas pelo `PedidoMiddleware`; o `ExigeEnvioEmail` é o modelo de metadado com filtro que serve também rotas anónimas.

## Objectivo

Ler e validar a configuração das formas de entrar, expô-la em `GET /v1/seguranca/autenticacao/metodos` e deixar às fases seguintes os metadados `.ExigeFormaEntrada(forma)` (404) e `.ExigeSessaoRecente()` (403). Pôr `momento_entrada` em todos os tokens, sem que o `renovar` o refresque.
**Fora:** qualquer endpoint que use os metadados (fases 3, 5 e 8); modelo, migrações e `Core`; `ExigeSessaoRecente`/`ExigeFormaEntrada` públicos para as distros (ficam `internal`; abrem-se quando uma distro os pedir).

## Critérios de aceitação

1. `dotnet build` sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* Directory.Packages.props` vazio.
3. Os testes da tabela passam (os de base em todas as linhas de `Sgbds.Todos`); os existentes passam sem mudanças além do `HostApi`, do `LimitesIpTests.ConstruirAsync` e do `Ler_SemChaves_DesligadoE5`.
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **`OpcoesIdentidade`** ganha `ChavesAcesso` (`OpcoesChavesAcesso(string Dominio, IReadOnlyList<string> Origens)`), `Google` e `Apple` (`OpcoesClientIds(IReadOnlyList<string> ClientIds)`), `Microsoft` (`OpcoesMicrosoft(string ClientId, IReadOnlyList<Guid> Inquilinos)`) e `Facebook` (`OpcoesFacebook(string AppId, string AppSecret)`, `ToString` sem o segredo), todos nulos quando desligados, e `bool Activa(FormaEntrada)`. Listas por `GetSection(…).GetChildren()`, sem binder. Inválido → `InvalidOperationException` com a chave: `Dominio` que não seja nome DNS em minúsculas; `Origens` sem `Dominio`, vazia com `Dominio`, ou com uma origem que não seja `https://host[:porta]` canónica (igual ao `GetLeftPart(Authority)`) com o host igual ao `Dominio` ou subdomínio dele, nem `android:apk-key-hash:` seguido de base64url; lista escrita como valor único ou com elemento vazio; `Microsoft:ClientId` ou um inquilino que não seja GUID; `Inquilinos` sem `ClientId`; `AppId` não numérico; só um de `AppId`/`AppSecret`.
- **`FormaEntrada`** (`internal enum`, `Api/Seguranca/`): `ChaveAcesso`, `Microsoft`, `Google`, `Apple`, `Facebook`. O nome do fornecedor na resposta é o do enum.
- **`GET autenticacao/metodos`** (grupo anónimo, `RequireRateLimiting(Autenticacao)`, 200/429): `RespostaMetodosAutenticacao(bool PalavraPasse, bool Passkeys, IReadOnlyList<RespostaFornecedorExterno> Fornecedores)`, `RespostaFornecedorExterno(string Fornecedor, IReadOnlyList<string> ClientIds)`; `PalavraPasse` sempre `true`; fornecedores activos pela ordem do enum; Microsoft `[ClientId]`, Facebook `[AppId]`.
- **`FabricaPrincipaisUtilizador : UserClaimsPrincipalFactory<Utilizador>`** (`Api/Seguranca/`, com `TimeProvider`): `GenerateClaimsAsync` junta `momento_entrada` (`const MomentoEntrada`) em segundos Unix UTC (`ClaimValueTypes.Integer64`, cultura invariante); `static void CopiarMomento(ClaimsPrincipal origem, ClaimsPrincipal destino)` retira a do destino e põe a da origem, se a houver. Registo à mão no `AddSiGestao`, ao lado do `UtilizadorStore`. O `renovar` chama `CopiarMomento(bilhete.Principal, novo)` antes do `SignIn`; as outras emissões ficam com o momento actual (mudar a palavra-passe prova a actual, e registo e convite são entradas).
- **`.ExigeSessaoRecente()`** (`ExigenciasExtensions`, `internal`): `Exigir(new ExigenciaPedido { SessaoRecente = true })`. No `PedidoMiddleware`, logo depois da palavra-passe temporária: sem afirmação legível ou com `agora − momento > 10 min` → 403 «Entre de novo para continuar.».
- **`.ExigeFormaEntrada(forma)`** (`internal`): metadado `ExigenciaFormaEntrada(FormaEntrada)` e filtro como o `ExigeEnvioEmail`; `!OpcoesIdentidade.Activa(forma)` → 404 «Esta forma de entrar não está configurada nesta instalação.». Não exige autenticação.
- **`DocumentacaoOpenApi`:** com `SessaoRecente`, a descrição do 403 acrescenta «ou sem sessão recente (entrou há mais de 10 minutos)»; com `ExigenciaFormaEntrada`, `PorAsync` 404 com a mensagem acima.

## Testes a escrever

Testador. `HostApi` mapeia `/v1/teste/sessao-recente` (`.ExigeSessaoRecente()`) e `/v1/teste/forma-entrada` (`.AllowAnonymous().ExigeFormaEntrada(FormaEntrada.ChaveAcesso)`); `LimitesIpTests.ConstruirAsync` mapeia os mesmos e ganha `configuracao`. Configuração de prova com todas as chaves válidas e `AppSecret` = `segredo-de-teste-nunca-sai`.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Seguranca/OpcoesIdentidadeTests.cs` | `Ler_SemChaves_DesligadoE5` (ajustado) | sem chaves → formas nulas, `Activa` falso para todas, menos o que já conferia |
| idem | `Ler_ConfiguracaoCompleta_LeTodasAsFormas` | prova → valores lidos, `Activa` verdadeiro para as cinco |
| idem | `Ler_FormaEntradaInvalida_LancaInvalidOperationException` | `(chave, valor)` para cada regra do desenho → excepção com a chave |
| idem | `ToString_ComFacebook_NaoTemOSegredo` | prova → `ToString()` sem o segredo |
| `SiGestaoExtensionsTests.cs` | `MapSiGestao_FormaEntradaInvalida_LancaInvalidOperationException` | `Identidade:Passkeys:Origens:0` sem `Dominio` → `MapSiGestao` lança |
| `Seguranca/MetodosTests.cs` | `Metodos_SemConfiguracao_SoPalavraPasse` | nos SGBD → 200, `palavraPasse` `true`, `passkeys` `false`, `fornecedores` vazio |
| idem | `Metodos_ComConfiguracao_DevolveClientIdsSemSegredo` | prova → as quatro entradas com os client ID; corpo e logs sem o segredo |
| `Seguranca/SessaoRecenteTests.cs` | `SessaoRecente_Aos9Minutos_Passa` / `SessaoRecente_Aos11Minutos_Responde403` | `entrar`, `Relogio` +9 → 200; +11 → 403 com a mensagem |
| idem | `Renovar_NaoRefrescaOMomento` | `entrar`, +5, `renovar`, +6 → o token novo dá 403 |
| idem | `Renovar_AntesDosDezMinutos_TokenNovoPassa` | `entrar`, +5, `renovar` → o token novo dá 200 |
| idem | `SessaoRecente_TokenSemAfirmacao_Responde403` | `(sgbd, Acesso\|Renovacao)`: bilhete protegido pelo `BearerTokenOptions` sem `momento_entrada` → 403; a renovação dá um token que também dá 403 |
| idem | `FormaEntrada_SemConfiguracao_Responde404` / `FormaEntrada_ComConfiguracao_Passa` | sem `Dominio` → 404 com a mensagem; com prova → 200 |
| `Limites/LimitesIpTests.cs` (sem base) | `Autenticacao_61PedidosNoMinuto_Responde429ComRetryAfter` | nova linha `metodos`: 60 `renovar` do IP e depois `metodos` → 429 |
| idem | `Documento_SessaoRecenteEFormaEntrada_Documentam403E404` / `Documento_Metodos_Documenta` | 403 com «sessão recente»; 404 com a mensagem; `metodos` 200 e 429, sem `security` |
| `Comunidade.Tests/OpenApiTests.cs` | `Documento_TodasAsOperacoes_…` | junta `metodos` com `[200, 429]` |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_RespostaMetodosAutenticacao_MantemValoresEmCamelCase` | todos os campos |

**Membros novos:** os tipos e membros do desenho, `ExigenciaPedido.SessaoRecente`, `ExigenciaFormaEntrada`, `RespostaMetodosAutenticacao`, `RespostaFornecedorExterno`.

## Ficheiros a tocar

- `Api/Seguranca/OpcoesIdentidade.cs` (opções, validação, `Activa`); `FormaEntrada.cs`, `FabricaPrincipaisUtilizador.cs` e `ExigenciaFormaEntrada.cs` (novos).
- `Api/Seguranca/AutenticacaoEndpoints.cs` (`metodos`; `CopiarMomento` no `renovar`); `ExigenciaPedido.cs` (`SessaoRecente`); `PedidoMiddleware.cs` (403).
- `Api/ExigenciasExtensions.cs` (dois metadados); `Api/SiGestaoExtensions.cs` (registo da fábrica); `Api/DocumentacaoOpenApi.cs` (403 e 404).
- `Api.Contracts/RespostaMetodosAutenticacao.cs`, `RespostaFornecedorExterno.cs` (novos) e `SiGestaoJsonContext.cs`.
- Testes (testador): os da tabela, `HostApi.cs`, `LimitesIpTests.ConstruirAsync`.

## Riscos

- **Regressão:** a fábrica entra em todas as emissões; os testes de `entrar`, `renovar`, convites e registo guardam-no. O 403 novo só corre com `SessaoRecente`.
- **Colisões com as fases paralelas:** nenhum ficheiro de código partilhado (1: `Core`, migrações, `Core.Tests`, `Comunidade.Tests/ComandosTests.cs`; 4 e 7: `Testing`). A fase 1 pode criar constantes dos fornecedores no `Core`; a fase 8 junta-as ao `FormaEntrada`. Guias: a 2 toca `api.md` e `criar-uma-distro.md`, a 1 `convencoes.md`, a 4 e a 7 `testes.md`.
- **Segurança:** a afirmação vai dentro do token protegido pela Data Protection e não se forja; sem ela, 403. `AppSecret` fora da resposta, dos logs e do `ToString`. **AOT:** fábrica derivada fora da evidência; com aviso, pára e volta ao responsável. **SGBD:** sem SQL nem modelo. **Concorrência:** opções imutáveis, singleton.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações (critério 2).
- **Documentação: sim.** `api.md`: `metodos`, `momento_entrada`, sessão recente (403 «Entre de novo para continuar.», `renovar` não refresca) e o 404 das formas não configuradas. `criar-uma-distro.md`: as chaves da secção 4, as regras de validação e o `AppSecret` fora da configuração versionada.

# Fase 5 do auto-registo — `confirmacao-email`

Fase 5 de `docs/planos/2026-12-16-auto-registo.md`. Contrato: secções 5 («Tokens»), 6 («Confirmação de email»), 7 e 8 (`publico`, `envio-email-autenticado`) de `docs/especificacoes/2026-11-30-auto-registo-design.md`; ADR 0021, 0003 e 0026; dúvida 3 e interpretações 2, 4, 5 e 6 do índice. **Conferido no código:** o `UtilizadorStore` já lê e grava o `EmailConfirmado` e implementa `IUserSecurityStampStore`, por isso o token do Identity fica ligado ao carimbo; ligar o `EmailConfirmado` muda o carimbo (fase 1); o `AddAuthentication` já regista a Data Protection; o `DataProtectorTokenProvider` lê o relógio do sistema, não o `TimeProvider`; o grupo `/seguranca/autenticacao` tem `RequireRateLimiting(Autenticacao)` no grupo; o `LimitesPedidos.TentarEnvioAutenticado` e o `Recusar` existem; o `HostApi` não configura envio de email.

## Objectivo

Deixar quem tem o email por confirmar pedir um link (`POST /v1/seguranca/eu/email/confirmar`) e confirmá-lo com ele (`POST /v1/seguranca/autenticacao/confirmar-email`), com tokens do Identity registados sem reflexão. Regista também o fornecedor de recuperação (1 hora) que a fase 6 usa.
**Fora:** recuperação e avisos (fase 6); mudar o email; páginas web do link; outros modelos de email.

## Critérios de aceitação

1. `dotnet build` passa sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` e `rg "AddDefaultTokenProviders|AddTokenProvider|MakeGenericType|System.Reflection" src/Simansoft.SiGestao.Api` saem vazios. Com um aviso IL, a fase pára e volta ao responsável (dúvida 3).
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* Directory.Packages.props` sai vazio (sem modelo, migrações nem pacotes).
3. Os testes da tabela passam (os de base de dados no CI); os existentes passam sem mudanças, além do `HostApi`.
4. O `OpenApiTests` da Comunidade continua verde com as duas rotas novas.
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **`Seguranca/FornecedoresTokens.cs`** (interno): `OpcoesTokenConfirmacaoEmail` e `OpcoesTokenRecuperacao : DataProtectionTokenProviderOptions`; `FornecedorTokenConfirmacaoEmail(IDataProtectionProvider, IOptions<OpcoesTokenConfirmacaoEmail>, ILogger<DataProtectorTokenProvider<Utilizador>>) : DataProtectorTokenProvider<Utilizador>` e o par da recuperação; constantes `ConfirmacaoEmail = "ConfirmacaoEmail"` e `Recuperacao = "Recuperacao"` (nome do fornecedor e `Name` das opções, que separa os propósitos da Data Protection).
- **`AddSiGestao`:** no `AddIdentityCore`, `o.Tokens.ProviderMap[nome] = new TokenProviderDescriptor(typeof(Fornecedor…))` para os dois, `EmailConfirmationTokenProvider` e `PasswordResetTokenProvider` apontados para eles; `TryAddTransient` dos dois fornecedores; `Configure<Opcoes…>` com `Name` e `TokenLifespan` de 24 h e 1 h.
- **`Email/ModelosEmail.cs`** (interno, estático; as fases 6 a 9 juntam-lhe métodos): `MensagemEmail ConfirmacaoEmail(string destinatario, string nome, string link)`, tipo `confirmacao-email`, assunto «Confirme o seu email», texto e HTML em português; o nome e o link passam por `CodificacaoHtml.Codificar` no HTML. `string Link(OpcoesEmail, string caminho, params (string Nome, string Valor)[])`: `UrlCliente` sem `/` final + caminho + `?` + pares com `Uri.EscapeDataString`.
- **`POST /v1/seguranca/eu/email/confirmar`** (`EuEndpoints`, herda a autenticação e a palavra-passe temporária do grupo; `.ExigeEnvioEmail()`): lê o utilizador; com o email confirmado, 409 «O email já está confirmado.»; `limites.TentarEnvioAutenticado($"utilizador:{id:N}", out var esperar)`, senão `LimitesPedidos.Recusar`; gera o token, enfileira o modelo com o link `/email/confirmar?utilizador={id}&token={token}` e responde 202 sem corpo. `.ProducesProblem(409)` e `(429)`.
- **`POST /v1/seguranca/autenticacao/confirmar-email`** (`AutenticacaoEndpoints`, anónimo, `.ExigeEnvioEmail()`, `RequireRateLimiting(Publico)`): recebe `PedidoConfirmarEmail(Guid UtilizadorId, string Token)`. Token vazio, utilizador inexistente ou inactivo, ou `ConfirmEmailAsync` com token inválido, de outro utilizador, alterado, expirado ou já usado: 400 «O link de confirmação é inválido ou expirou.», sempre a mesma; `ConcurrencyFailure`: 409 «A conta foi alterada entretanto. Tente de novo.»; sucesso: 204. A política `autenticacao` sai do grupo para `entrar` e `renovar`, para o `confirmar-email` só contar em `publico`.
- **`DocumentacaoOpenApi`:** o cabeçalho `Retry-After` passa a documentar-se em qualquer resposta 429, também a declarada pelo endpoint.
- **`Api.Contracts`:** `PedidoConfirmarEmail` e a entrada no `SiGestaoJsonContext`.

## Testes a escrever

Testador. O `HostApi.CriarAsync` ganha `bool email = false`: com ele, junta `Email:Remetente:Endereco` e `Email:UrlCliente = https://app.exemplo.test` à configuração, regista um `EnviadorEmailMemoria` singleton e expõe-no em `Email`. «Sem base» = host do `EnvioEmailTests`, com `UseSiGestao`, `MapSiGestao` e `IpTeste`. Link lido do `Texto` da mensagem e desfeito com `Uri.UnescapeDataString`.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Api.Tests/Seguranca/ConfirmacaoEmailTests.cs` (nos SGBD, `email`) | `PedirConfirmacao_EmailPorConfirmar_EnviaLink` | utilizador novo → 202; uma mensagem `confirmacao-email` para o seu email, link `https://app.exemplo.test/email/confirmar?utilizador={id}&token=…` |
| idem | `ConfirmarEmail_TokenDoLink_ConfirmaETerminaSessoes` | link → 204; `EmailConfirmado` verdadeiro; o token de acesso antigo em `GET eu` → 401 |
| idem | `ConfirmarEmail_TokenInvalido_Responde400` | `(sgbd, OutroUtilizador\|Alterado\|Usado\|Inexistente\|Inactivo\|Vazio)` → 400 com a mensagem do desenho; `EmailConfirmado` falso (no `Usado`, o 2.º uso) |
| idem | `ConfirmarEmail_TokenExpirado_Responde400` | host com `PostConfigure<OpcoesTokenConfirmacaoEmail>(o => o.TokenLifespan = TimeSpan.Zero)` → 400 |
| idem | `PedirConfirmacao_EmailJaConfirmado_Responde409` | depois de confirmar e entrar de novo → 409, nenhuma mensagem nova |
| idem | `PedirConfirmacao_QuartoNaHora_Responde429` | 3 × 202; o 4.º → 429 com `Retry-After` > 0; 3 mensagens; `Relogio` + 1 h 1 s → 202 |
| idem | `PedirConfirmacao_LimitesDeOutros_NaoImpedem` | `LimitesPedidos` do host: 3 × `TentarEnvioPublico(EMAIL)` e 3 × `TentarEnvioAutenticado($"{outraEmpresa:N}:{EMAIL}")` → o pedido responde 202 |
| idem | `ConfirmacaoEmail_SemEnvio_Responde503` | host sem `email`: os dois endpoints → 503 |
| idem | `ConfirmacaoEmail_Logs_SemTokenNemEmail` | pedir e confirmar → nenhum registo contém o token, o email nem o link |
| `Api.Tests/Seguranca/FornecedoresTokensTests.cs` (sem base) | `AddSiGestao_FornecedoresTokens_ValidadesDe24hE1h` | contentor do `AddSiGestao` → opções com 24 h e 1 h, nomes diferentes; `IdentityOptions.Tokens` aponta para eles |
| idem | `VerifyUserToken_TokenDeRecuperacao_NaoConfirmaEmail` | `UserManager` com um `Utilizador` em memória: o token de recuperação não valida como confirmação, e o de confirmação valida |
| `Api.Tests/Email/ModelosEmailTests.cs` | `ConfirmacaoEmail_NomeComHtml_Codifica` | nome `<b>Ana</b>` e link com `&` → HTML com `&lt;b&gt;` e `&amp;`; texto com o link tal como é |
| idem | `Link_UrlComBarraFinal_JuntaSemBarraDupla` | `https://a.test/` + `/email/confirmar`, token `a+b/c=` → `https://a.test/email/confirmar?…&token=a%2Bb%2Fc%3D` |
| `Api.Tests/Limites/LimitesIpTests.cs` (sem base) | `Publico_ConfirmarEmail_11oResponde429ENaoGastaAutenticacao` | 10 × token vazio → 400 (ou 503); 11.º → 429; depois, `renovar` → 400 |
| idem | `Documento_ConfirmacaoEmail_Documenta` | `eu/email/confirmar`: 202, 409, 429 com `Retry-After`, 503; `confirmar-email`: 204, 400, 409, 429 com `Retry-After`, 503 |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_PedidoConfirmarEmail_MantemValoresEmCamelCase` | `utilizadorId` e `token`; ida e volta igual |

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Api/Seguranca/FornecedoresTokens.cs` e `Email/ModelosEmail.cs` (novos).
- `SiGestaoExtensions.cs` (fornecedores e opções); `Seguranca/EuEndpoints.cs`; `Seguranca/AutenticacaoEndpoints.cs` (rota nova, política por endpoint); `DocumentacaoOpenApi.cs` (`Retry-After`).
- `src/Simansoft.SiGestao.Api.Contracts/PedidoConfirmarEmail.cs` (novo) e `SiGestaoJsonContext.cs`.
- Testes (testador): os da tabela e `HostApi.cs`.

## Riscos

- **AOT:** `TokenProviderDescriptor(typeof(…))` e o `GetRequiredService(Type)` do `UserManager` estão fora da evidência; prova-o o critério 1.
- **Regressão:** confirmar o email muda o carimbo (fase 1) e termina as sessões; a pessoa entra de novo. Mover `autenticacao` do grupo para os endpoints não muda `entrar` nem `renovar` (os testes da fase 4 ficam).
- **Tempo:** a validade usa o relógio do sistema; o expirado prova-se encurtando a validade, não com o `RelogioAjustavel`.
- **Segurança:** o token vai no corpo, nunca no caminho do pedido; o link leva o `Id`, não o email; resposta 400 única, sem dizer se o utilizador existe. **Concorrência:** dois usos do mesmo token: o segundo falha pelo carimbo ou pela `Versao` (409). **SGBD:** sem efeito.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações (critério 2).
- **Documentação: sim.** `api.md`: as duas rotas, 202, 204, 400, 409, 429 e 503, e que confirmar termina as sessões. `testes.md`: o parâmetro `email` do `HostApi`.

## Dúvidas para o responsável

1. **202** em `eu/email/confirmar` (o envio vai para a fila), e o 409 antes do limitador, para quem já confirmou não gastar o limite.
2. **Chave `utilizador:{id:N}`** no `envio-email-autenticado`; a fase 7 usará `{empresa:N}:{emailNormalizado}`, que nunca colide.
3. **Conta inactiva** em `confirmar-email`: 400 igual ao token inválido (a especificação não diz).
4. **`eu/email/confirmar` com a palavra-passe temporária:** permitido, como o resto do grupo `eu`.
5. **Tamanho:** 85 linhas, pela tabela de testes; não dividir, como nas fases 3 e 4.

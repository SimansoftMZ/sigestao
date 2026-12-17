# Fase 8 do auto-registo — `aceitar-convite`

Fase 8 de `docs/planos/2026-12-16-auto-registo.md`. Contrato: secções 5 («Tokens»), 6 («Convites», alíneas de `convites/aceitar`, e «Corridas apanhadas por índices únicos»), 8 (`publico`) e 10 (linhas de aceitação) de `docs/especificacoes/2026-11-30-auto-registo-design.md`; ADR 0015, 0019, 0021 e 0028; issue #106. **Conferido no código:** `GestorConvites.AceitarAsync` já bloqueia, confere `Versao`, estado, validade, perfil, dono do email e `EmailConfirmado`, e chama o `ConcederAsync` (que cancela os outros pendentes e marca `Aceite`); `ConvitesEndpoints.PropositoToken` e o token com a validade da `ExpiraEm` (fase 7); `AcessosEndpoints.EscreverAsync`/`EscreverSemCorridaAsync` (estratégia, `ChangeTracker.Clear` por tentativa, sem commit em erro); o ponto único de emissão é `TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(u), authenticationScheme: IdentityConstants.BearerScheme)`; o padrão de âmbito novo com `EmpresaActual.Definir` está no `EmpresasEndpoints.CriarAsync`; o `UtilizadorStore` grava o `EmailConfirmado` (setter `internal`, visível no `Api`).

## Objectivo

Dar a quem recebeu o link a rota pública `POST /v1/seguranca/convites/aceitar` (token, nome, palavra-passe): email sem conta cria o utilizador confirmado e devolve tokens; conta confirmada recebe o acesso e 200 sem tokens; conta por confirmar, 409 com o convite pendente. Fechar a #106: a aceitação volta a verificar o convidante.
**Fora:** registo (fase 9); aviso por email ao aceitar; página web do link; invalidar links antigos ao reenviar; mudar o modelo ou as migrações; a #107.

## Critérios de aceitação

1. `dotnet build` sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/*Migrations* src/Simansoft.SiGestao.Core/Dados Directory.Packages.props` vazio; no `Core` só muda `Identidade/GestorConvites.cs`.
3. Os testes da tabela passam (os de base em todas as linhas de `Sgbds.Todos`, no CI); os existentes passam sem mudanças.
4. O `OpenApiTests` da Comunidade continua verde com a rota nova na etiqueta «Segurança — Convites».
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; o PR leva «Closes #106».

## Desenho

- **Rota:** grupo próprio `v1.MapGroup("/seguranca/convites").AllowAnonymous()` (fora do `ExigePermissao`), `MapPost("/aceitar", AceitarAsync)`, `.RequireRateLimiting(LimitesPedidos.Publico)`, `.ExigeEnvioEmail()`; documenta 200 (`AccessTokenResponse`), 400, 409, 429, 503; a descrição diz que uma conta já existente recebe 200 sem corpo.
- **`AceitarAsync`:** token nulo ou vazio → 400 «Indique o token.». `CreateProtector(PropositoToken).ToTimeLimitedDataProtector().Unprotect` + `Guid.TryParseExact(…, "N")`; `CryptographicException`, `FormatException` ou Id ilegível → 400 «O link do convite é inválido ou expirou.» (sem registar o token). Lê `IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]).AsNoTracking()` o `EmpresaId`, `Email`, `EmailNormalizado` e `Versao` (inexistente → o mesmo 400). Âmbito novo, `EmpresaActual.Definir(EmpresaId)`, contexto, `UserManager` e `TimeProvider` desse âmbito; `EscreverSemCorridaAsync` com a releitura «existe utilizador com esse `EmailNormalizado`». Em cada tentativa: lê a conta `AsNoTracking`; sem conta, nome ou palavra-passe em falta → 400 «Indique o nome e a palavra-passe.», `new Utilizador(nome, convite.Email) { EmailConfirmado = true }` (`ArgumentException` → 400 `Recusa.Mensagem`), `CreateAsync(u, palavraPasse)` com os erros traduzidos como no `UtilizadoresEndpoints.CriarAsync` (`Duplicate*` → 409, sem email nas mensagens); depois `GestorConvites.AceitarAsync(contexto, id, versao, conta.Id, relogio, ct)` → `Ok()`. Depois do commit: conta criada → o `SignIn` acima, com o `SignInManager` do pedido; conta existente → 200 sem corpo. Com conta existente, o nome e a palavra-passe ignoram-se.
- **`EscreverAsync`:** novas traduções 409 — `MensagemExpirado` «O convite expirou.»; `MensagemPerfilApagado` «O perfil do convite foi apagado.»; `MensagemEmailPorConfirmar` «Esta conta tem o email por confirmar: entre, confirme o email (POST /v1/seguranca/eu/email/confirmar) e volte a abrir o link.»; `MensagemConvidante` (#106). `EscreverSemCorridaAsync` ganha `string mensagemCorrida = "O utilizador já tem acesso a esta empresa."`; a aceitação passa «A conta mudou entretanto; abra o link de novo.». O 409 da versão: «O convite foi alterado entretanto; abra o link mais recente.».
- **#106, no `GestorConvites.AceitarAsync`** (único ponto de aceitação): depois da verificação do perfil, o convidante (`ConvidadoPorId`) tem de ter acesso à empresa e o perfil do convite tem de caber no dele (`LerPermissoesAsync`/`Cabe`), senão `InvalidOperationException(MensagemConvidante = "Quem enviou o convite já não o pode dar.")`. Não se usa o `LerAutorAsync`, que lança `MensagemSemAcesso` (403).
- **`Api.Contracts`:** `PedidoAceitarConvite(string Token, string? Nome, string? PalavraPasse)` no `SiGestaoJsonContext`.

## Testes a escrever

Testador. `Api.Tests/Seguranca/ConvitesAceitarTests.cs`, como `partial class ConvitesTests` (reutiliza `SemearAsync`, `AvancarAsync`, `LerToken`, `EsperarAsync`, `GravarAcessoRivalAsync`); nos SGBD, `email: true`. Token tirado da mensagem de `POST convites`. **Quem avança o `Relogio` renova os tokens pelo `AvancarAsync`** (a Data Protection usa o relógio do sistema, por isso o token continua válido e o 409 de «expirado» vem do `GestorConvites`). Mais de 10 aceitações num teste usam IP distintos.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `ConvitesAceitarTests.cs` | `Aceitar_EmailSemConta_CriaContaConfirmadaEDevolveTokens` | → 200 com `accessToken` que serve para `GET /v1/seguranca/eu`; conta com `EmailConfirmado`, sem `MudarPalavraPasse`; acesso com o perfil; convite `Aceite` |
| idem | `Aceitar_ContaConfirmada_DaAcessoSemTokens` | conta criada e confirmada depois do convite → 200 sem corpo; acesso; `Aceite`; `Versao`, nome e hash da conta iguais |
| idem | `Aceitar_ContaPorConfirmar_Responde409EFicaPendente` | → 409 com a mensagem; sem acesso; convite `Pendente` com a mesma `Versao`; `EmailConfirmado` falso |
| idem | `Aceitar_ConviteNaoAceitavel_Responde409` | `(sgbd, Cancelado\|Aceite\|Expirado\|PerfilApagado)` → 409 com a mensagem de cada; nada muda |
| idem | `Aceitar_ContaComAcessoDado_Responde409` | convite à conta por confirmar; `POST acessos` à mesma conta → 409 «O convite não está pendente.» |
| idem | `Aceitar_QuemRetirouOProprioAcesso_NaoSobeAAdministrador` | convite de Administrador à conta U por confirmar; `POST acessos` dá a U o perfil «IT»; U confirma e retira o próprio acesso; U abre o link → 409; U sem acesso |
| idem | `Aceitar_ConvidanteSemDireito_Responde409` | **#106.** `(sgbd, AcessoRetirado\|PerfilJaNaoCabe)`: convite feito por «IT»; o Administrador retira-lhe o acesso, ou muda-o para «Consulta» → 409 «Quem enviou o convite já não o pode dar.»; nada muda |
| idem | `Aceitar_ConviteSubstituido_Responde409` | `(sgbd, Antes\|Durante)`: antes, convida de novo e usa o link antigo; durante, `AntesDeGravar` no `Utilizador` `Added` substitui o convite → 409; sem conta nova |
| idem | `Aceitar_CorridaNoIndice_Responde409` | `(sgbd, Email\|Acesso)`: `AntesDeGravar` grava por outro âmbito uma conta com o mesmo email, ou um acesso rival à conta confirmada → 409 «A conta mudou entretanto…»; convite `Pendente` |
| idem | `Aceitar_RepeticaoDepoisDoCommitFalhado_UmaContaEUmAcesso` | `repeticao: true`; `FalhaNoCommit` com a transitória do provedor (como na fase 7) → 200 com tokens; uma conta, um acesso, convite `Aceite` |
| idem | `Aceitar_PedidoInvalido_Responde400` | `(sgbd, SemToken\|TokenAlterado\|OutroProposito\|SemNome\|PalavraPasseCurta)` → 400; nenhuma conta; convite `Pendente` |
| idem | `Aceitar_SemEnvio_Responde503` / `Aceitar_Logs_SemTokenEmailNemPalavraPasse` | host sem `email` → 503; registos sem token, email nem palavra-passe |
| `Core.Tests/Identidade/GestorConvitesTests.cs` | `AceitarAsync_ConvidanteSemDireito_LancaInvalidOperationException` | **#106.** `Theory` {SemAcesso, PerfilJaNaoCabe} → `MensagemConvidante`; sem acesso, convite `Pendente` |
| `Api.Tests/Limites/LimitesIpTests.cs` (sem base) | `Publico_AceitarConvite_11oResponde429` e `Documento_AceitarConvite_Documenta` | 11.º do mesmo IP → 429; documento com 200, 400, 409, 429 (`Retry-After`), 503 |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_PedidoAceitarConvite_MantemValoresEmCamelCase` | os três campos |

**Membros novos:** `PedidoAceitarConvite`; `GestorConvites.MensagemConvidante`; o parâmetro `mensagemCorrida`.

## Ficheiros a tocar

- `Api/Seguranca/ConvitesEndpoints.cs`: grupo anónimo, `AceitarAsync`.
- `Api/Seguranca/AcessosEndpoints.cs`: quatro traduções 409 e `mensagemCorrida`.
- `Core/Identidade/GestorConvites.cs`: verificação do convidante (#106).
- `Api.Contracts/PedidoAceitarConvite.cs` (novo) e `SiGestaoJsonContext.cs`.
- Testes (testador): os da tabela.

## Riscos

- **Regressão:** as traduções novas só apanham mensagens que hoje dariam 500; o parâmetro opcional não muda os chamadores. A #106 recusa convites cujo convidante perdeu o direito, o que a especificação não previa (dúvida 1).
- **Concorrência:** a conta cria-se antes do bloqueio; uma corrida no email ou no acesso desfaz tudo e responde 409 depois de reler fora da transacção (PostgreSQL). A conta e o objecto `Utilizador` criam-se em cada tentativa, com o contexto limpo. Os tokens emitem-se depois do commit, uma vez.
- **Segurança:** o link nunca muda a palavra-passe, o nome nem o `EmailConfirmado` de uma conta existente; a releitura cruzada ignora o filtro «Empresa» só para ler (ADR 0015); logs sem token, email nem palavra-passe; limite `publico`. **AOT:** `Unprotect` e `IgnoreQueryFilters` sem reflexão. **SGBD:** sem SQL nem modelo novos.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações (critério 2); a regra nova só lê.
- **Documentação: sim.** `api.md`: a aceitação (corpo, 200 com tokens ou sem corpo, os 400 e 409, 429, 503). Especificação, secção 6: a regra do convidante (#106). Sem ADR novo.

## Dúvidas para o responsável

1. **#106 nesta fase.** O planejador não conseguiu ler a issue (sem `gh` neste agente); o plano assume o título: aceitar não verifica se o convidante ainda tem acesso e se o perfil ainda lhe cabe. **Recomendação:** resolver aqui, no `AceitarAsync`, porque é o único ponto e custa uma leitura. Alternativa: deixar fora e manter a especificação; saem a regra, os dois testes marcados e o «Closes #106». O convidante inactivo (`Activo` falso) fica fora; diga se também deve recusar.
2. **#107** não toca nesta regra: «quem retira o próprio acesso não sobe» apoia-se no cancelamento dos pendentes ao dar um acesso (fase 2) e no estado, não em bloqueios do Administrador. Confirmar pela issue.
3. **Conta existente: 200 sem corpo**, em vez de um tipo novo com uma mensagem; o cliente distingue pela falta de tokens.
4. **Token expirado pela Data Protection → 400**, como o inválido; o 409 «expirou» só aparece quando a `ExpiraEm` passa antes do token (fronteira, ou relógio de teste).
5. **Tamanho:** cerca de 90 linhas, pela tabela de testes; como nas fases 4 a 7, não se divide.

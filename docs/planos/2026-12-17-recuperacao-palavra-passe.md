# Fase 6 do auto-registo — `recuperacao-palavra-passe`

Fase 6 de `docs/planos/2026-12-16-auto-registo.md`. Contrato: secções 5 («Tokens»), 6 («Recuperação da palavra-passe» e «Avisos de segurança»), 7 e 8 (`publico`, `envio-email-publico`, CAPTCHA) de `docs/especificacoes/2026-11-30-auto-registo-design.md`; ADR 0021 («Sem enumeração», recuperação só a emails confirmados), 0003 e 0026; interpretações 2, 4, 5 e 6 do índice. **Conferido no código:** o `FornecedorTokenRecuperacao` (1 h) já é o `PasswordResetTokenProvider`; o `UserManager.ResetPasswordAsync` verifica o token antes de validar a palavra-passe e grava hash e carimbo num só `UpdateUserAsync`, sem mexer no bloqueio; os setters do store só mudam a memória (padrão do `MudarPalavraPasseAsync`); mudar o carimbo já faz o token de acesso antigo responder 401 e o `renovar` recusar; `LimitesPedidos` tem `_publico` e `_autenticado` em contadores separados; o `FilaEmail.Disponivel` diz se há envio; o `UtilizadoresEndpoints.RedefinirAsync` serve as duas redefinições administrativas; o `PedidoRedefinirPalavraPasse` já existe (é o administrativo).

## Objectivo

Deixar quem esqueceu a palavra-passe pedir um link (`POST /v1/seguranca/autenticacao/recuperar`) e definir uma nova com ele (`POST /v1/seguranca/autenticacao/redefinir`), sem revelar que contas existem. Enviar os avisos de palavra-passe mudada e redefinida aos emails confirmados.
**Fora:** convites e o aviso de acesso recebido (fase 7); registo (fase 9); páginas web do link; mudar o email; limitar os avisos.

## Critérios de aceitação

1. `dotnet build` sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* Directory.Packages.props` vazio (sem modelo, migrações nem pacotes).
3. Os testes da tabela passam (os de base de dados no CI); os existentes passam sem mudanças, além do `HostApi`.
4. O `OpenApiTests` da Comunidade continua verde com as duas rotas novas.
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **`ModelosEmail`:** `Recuperacao(destinatario, nome, link)` (tipo `recuperacao`, «Recupere a sua palavra-passe», validade de 1 hora no texto); `PalavraPasseMudada(destinatario, nome)` (tipo `palavra-passe-mudada`); `PalavraPasseRedefinida(destinatario, nome, autor)` (tipo `palavra-passe-redefinida`, com o nome do autor). Os dois avisos dizem «se não foi você, recupere a palavra-passe e fale com o administrador», sem link nem token. Nomes e link passam por `CodificacaoHtml.Codificar` no HTML.
- **`FilaEmail.Avisar(Utilizador, Func<string, MensagemEmail>)`:** enfileira só com `Disponivel`, `EmailConfirmado` e `Email` não nulo; senão nada. Um só sítio para a regra «só a confirmados, e sem envio não se avisa».
- **`recuperar`** (`AutenticacaoEndpoints`, anónimo, `RequireRateLimiting(Publico)`, `.ComCaptcha()`, `.ExigeEnvioEmail()`, `.Produces(202)`, `.ProducesProblem(400)` e `(429)`): recebe `PedidoRecuperarPalavraPasse(string Email)`. Email vazio: 400 «Indique o email.». Se `!PodePesquisar`: 202 sem mais nada. Senão `limites.TentarEnvioPublico($"email:{normalizado}", out esperar)`, **antes** de procurar o utilizador, senão `LimitesPedidos.Recusar`. Depois procura; só com conta `Activo` e `EmailConfirmado` gera o token e enfileira o modelo com o link `/palavra-passe/redefinir?utilizador={id}&token={token}`. Responde sempre `TypedResults.Accepted((string?)null)`.
- **`redefinir`** (anónimo, `RequireRateLimiting(Publico)`, `.ExigeEnvioEmail()`, 204, 400, 409, 429): recebe `PedidoConcluirRecuperacao(Guid UtilizadorId, string Token, string PalavraPasse)`. Token ou palavra-passe vazios, utilizador inexistente ou inactivo, ou token inválido, alterado, expirado ou usado: 400 «O link de recuperação é inválido ou expirou.», sempre a mesma. Em memória (store) `ResetAccessFailedCountAsync`, `SetLockoutEndDateAsync(null)` e `MudarPalavraPasse = false`; depois `ResetPasswordAsync`. Erros de validação da palavra-passe: 400 com as descrições (só chegam com token válido, e o token continua a valer); `ConcurrencyFailure`: 409 «A conta foi alterada entretanto. Tente de novo.»; sucesso: `fila.Avisar(u, e => PalavraPasseMudada(e, u.Nome))` e 204, sem tokens.
- **`eu/palavra-passe`:** depois do `ChangePasswordAsync` com sucesso, `fila.Avisar(…PalavraPasseMudada…)`.
- **`UtilizadoresEndpoints.RedefinirAsync`** ganha `FilaEmail fila, string autor` e, no sucesso, `fila.Avisar(…PalavraPasseRedefinida(…, autor))`. Os dois chamadores leem o nome do autor (`GetUserAsync(quem)`); o `PUT utilizadores/{id}/palavra-passe` passa a receber o `ClaimsPrincipal`.
- **`Api.Contracts`:** os dois DTO e as entradas no `SiGestaoJsonContext`.

## Testes a escrever

Testador. O `HostApi` ganha `ConfirmarEmailAsync(Guid id)` (`ExecuteUpdate` do `EmailConfirmado`, sem carimbo) e `nome` opcional no `CriarUtilizadorAsync`. Link lido do `Texto`, como na fase 5. `RecuperacaoTests` e `AvisosSegurancaTests` nos SGBD, com `email`, salvo indicação.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Api.Tests/Seguranca/RecuperacaoTests.cs` | `Recuperar_EmailConfirmado_EnviaLink` | conta confirmada → 202; uma `recuperacao` com `https://app.exemplo.test/palavra-passe/redefinir?utilizador={id}&token=…` |
| idem | `Recuperar_SemEnvio_Responde202IgualESemMensagem` | `(sgbd, Inexistente\|PorConfirmar\|Inactivo\|Ilegivel)` → 202 com corpo e cabeçalhos iguais aos do caso confirmado; nenhuma mensagem |
| idem | `Recuperar_EmailVazio_Responde400` | `""` → 400 «Indique o email.» |
| idem | `Redefinir_TokenDoLink_DefineDesbloqueiaETerminaSessoes` | conta bloqueada e com `MudarPalavraPasse` → 204; entra com a nova; `TentativasFalhadas` 0, `BloqueadoAte` nulo, `MudarPalavraPasse` falso; acesso antigo em `GET eu` → 401; renovação antiga → 401 |
| idem | `Redefinir_TokenInvalido_Responde400` | `(sgbd, OutroUtilizador\|Alterado\|Usado\|Inexistente\|Inactivo\|Vazio\|DeConfirmacao\|PalavraPasseMudada)` → 400 com a mensagem do desenho; o hash não muda |
| idem | `Redefinir_TokenExpirado_Responde400` | `PostConfigure<OpcoesTokenRecuperacao>(TokenLifespan = Zero)` → 400 |
| idem | `Redefinir_PalavraPasseCurta_Responde400ETokenContinua` | `"curta"` → 400; o mesmo token com uma válida → 204 |
| idem | `Recuperar_QuartoNaHora_Responde429` | 3 × 202 (mesmo email, com capitalizações diferentes); 4.º → 429 com `Retry-After`; email inexistente igual; `Relogio` + 1 h 1 s → 202 |
| idem | `Recuperar_LimitesSeparados_NaoSeImpedem` | 3 recuperações → `TentarEnvioAutenticado($"{empresa:N}:{normalizado}")` e `($"utilizador:{id:N}")` verdadeiros, e `POST acessos` 201; 3 × `TentarEnvioAutenticado` dessas chaves → recuperar 202 com mensagem |
| idem | `Recuperacao_SemEnvio_Responde503` | host sem `email`: as duas rotas → 503 |
| idem | `Recuperacao_Logs_SemTokenNemEmail` | recuperar e redefinir → nenhum registo com o token, o email nem o link |
| `Api.Tests/Seguranca/AvisosSegurancaTests.cs` | `MudarPalavraPasse_EmailConfirmado_Avisa` | `eu/palavra-passe` → `palavra-passe-mudada` ao próprio |
| idem | `RedefinirPalavraPasse_PeloAdministrador_AvisaComAutor` | `(sgbd, Acessos\|Utilizadores)`; autor «Ana Autora» → `palavra-passe-redefinida` com «Ana Autora» |
| idem | `Avisos_EmailPorConfirmar_NaoAvisa` | `(sgbd, Mudar\|Acessos\|Utilizadores)` → operação com sucesso, nenhuma mensagem |
| `Api.Tests/Email/ModelosEmailTests.cs` | `PalavraPasseRedefinida_AutorComHtml_Codifica` | autor `<b>X</b>` → HTML com `&lt;b&gt;`; texto sem link |
| `Api.Tests/Limites/LimitesIpTests.cs` (sem base) | `Publico_RecuperarERedefinir_PartilhamLimite` | 5 + 5 pedidos do mesmo IP; 11.º → 429 |
| idem | `Documento_Recuperacao_Documenta` | `recuperar`: 202, 400, 429 com `Retry-After`, 503; `redefinir`: 204, 400, 409, 429, 503 |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_PedidosRecuperacao_MantemValoresEmCamelCase` | `email`; `utilizadorId`, `token`, `palavraPasse` |

## Ficheiros a tocar

- `Api/Seguranca/AutenticacaoEndpoints.cs`: as duas rotas.
- `Api/Seguranca/EuEndpoints.cs`, `UtilizadoresEndpoints.cs`, `AcessosEndpoints.cs`: os avisos.
- `Api/Email/ModelosEmail.cs` (três modelos) e `FilaEmail.cs` (`Avisar`).
- `Api.Contracts/PedidoRecuperarPalavraPasse.cs` e `PedidoConcluirRecuperacao.cs` (novos), `SiGestaoJsonContext.cs`.
- Testes (testador): os da tabela e `HostApi.cs`.

## Riscos

- **Enumeração pelo tempo:** só as contas válidas geram token e enfileiram (microssegundos, sem rede); a procura na base corre para todos. Aceite pelo ADR 0021, que só exige não esperar pelo envio.
- **Regressão:** `RedefinirAsync` muda de assinatura (dois chamadores, ambos aqui); sem envio os avisos não se enviam e as redefinições respondem como hoje.
- **Segurança:** token no corpo, link com o `Id`; 400 único; a validação da palavra-passe só corre com token válido. **Concorrência:** dois usos do mesmo token: o segundo falha pelo carimbo ou pela `Versao` (409). **AOT:** nada novo além da fase 5. **SGBD:** sem efeito.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações (critério 2).
- **Documentação: sim.** `api.md`: `recuperar` (202 sempre, 3 por hora por email, CAPTCHA), `redefinir` (204, termina todas as sessões, desbloqueia) e os avisos. `testes.md`: os ajudantes novos do `HostApi`.

## Dúvidas para o responsável

1. **Chave `email:{normalizado}`** no `envio-email-publico`, partilhada com o `registo` da fase 9 (3 por hora por email, somados). Não colide com `utilizador:{id:N}` nem `{empresa:N}:{email}`: estão noutro contador, e o prefixo protege o futuro.
2. **Limite antes da procura e também para emails sem conta**, como a secção 8 pede; o 429 não revela nada. Email ilegível (`PodePesquisar` falso): 202 sem gastar limite.
3. **Sessões:** redefinir muda o carimbo e termina **todas** as sessões (o pedido é anónimo, não há uma «actual»), e responde 204 sem tokens.
4. **`redefinir` aceita a palavra-passe igual à antiga** (a pessoa esqueceu-a); `ResetPasswordAsync` não a recusa.
5. **Tamanho:** ~85 linhas, pela tabela; não dividir, como na fase 5.

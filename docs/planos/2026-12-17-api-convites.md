# Fase 7 do auto-registo — `api-convites`

Fase 7 de `docs/planos/2026-12-16-auto-registo.md`. Contrato: secções 5 («Tokens»), 6 («Convites», «Corridas apanhadas por índices únicos», «Avisos de segurança»), 7 e 8 (`envio-email-autenticado`) de `docs/especificacoes/2026-11-30-auto-registo-design.md`; ADR 0021, 0019, 0015, 0003 e 0028; dúvidas 8 e 9 do índice e dúvidas 8 e 9 do sub-projecto 3; issue #108. **Conferido no código:** o `GestorConvites` (fase 2) já faz convidar, cancelar e reenviar dentro da transacção do chamador e lança `ArgumentException` com `ParamName` `email`, `perfilId` e `conviteId`, `UnauthorizedAccessException` e `InvalidOperationException` com as mensagens `internal` (visíveis no `Api`); o `AcessosEndpoints.EscreverAsync` (estratégia, transacção, tradução de recusas) serve acessos e perfis; a `Data Protection` já está registada (bearer e fornecedores de tokens); `LimitesPedidos.TentarEnvioAutenticado`, `FilaEmail.Avisar` e `ModelosEmail.Link` existem; o teste da fase 6 já usa a chave `{empresa:N}:{normalizado}`; o `HostApi` tem `repeticao`, `email`, interceptores por `IInterceptor` e o `AntesDeGravar`.

## Objectivo

Dar a quem gere os acessos as rotas `POST`, `GET` e `DELETE /v1/seguranca/convites` e `POST /v1/seguranca/convites/{id}/reenviar`, com o link `/convites/aceitar?token=…` por email, e enviar o aviso de acesso recebido em `POST convites` e `POST acessos`. Fechar a #108: cada tentativa da estratégia de execução começa com o contexto limpo.
**Fora:** aceitar o convite e validar o token (fase 8); registo (fase 9); páginas web do link; invalidar o link antigo ao reenviar; filtros na listagem; mudanças no `Core`, no modelo ou nas migrações.

## Critérios de aceitação

1. `dotnet build` sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* Directory.Packages.props` vazio.
3. Os testes da tabela passam (os de base nos SGBD, no CI); os existentes passam sem mudanças, além do `HostApi`.
4. O `OpenApiTests` da Comunidade continua verde com as quatro rotas novas na etiqueta «Segurança — Convites».
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; o PR leva «Closes #108».

## Desenho

- **#108, no `EscreverAsync`** (todos os chamadores passam por ele): cada tentativa começa com `contexto.ChangeTracker.Clear()`, e só confirma a transacção se o resultado não for de erro (`IStatusCodeHttpResult` com estado ≥ 400); senão desfaz-se no `Dispose`. Novas traduções: `ArgumentException` `conviteId` → 404 «O convite não existe.»; `email` → 400 `Recusa.Mensagem(e)`; `GestorConvites.MensagemNaoPendente` → 409. `Consulta` passa a `internal`. Os endpoints de convites usam o contexto do pedido (um por âmbito) e só escrevem pelo `EscreverAsync`.
- **`ConvitesEndpoints`** (`/seguranca/convites`, `ExigePermissao(Acessos.Gerir)`, etiqueta «Segurança — Convites»; `internal const string PropositoToken = "Simansoft.SiGestao.Convite"`, que a fase 8 reutiliza):
  - `POST` (`.ExigeEnvioEmail()`; 201 `RespostaConvite`, 200 `RespostaAcesso`, 400, 404, 409, 429): email nulo → 400 «Indique o email e o perfil.»; `Utilizador.NormalizarEmail` (inválido → 400). `podeEnviar = TentarEnvioAutenticado($"{empresa:N}:{normalizado}")`, **antes** da operação. Em `EscreverAsync`: `ConvidarAsync`; convite com `!podeEnviar` → 429 (desfaz: nada muda); acesso → 200 com `Consulta`. Depois do commit, fora da estratégia (uma vez, mesmo com repetições): convite → enfileira `ModelosEmail.Convite`; acesso → aviso se `podeEnviar`, senão `fila.AvisoLimitado("acesso-recebido")`.
  - `GET` (200 `IReadOnlyList<RespostaConvite>`): todos os convites da empresa, `AsNoTracking`, `left join` ao perfil e `join` ao autor, por `ExpiraEm` descendente e `Id`; `Estado` = `"Expirado"` se `Expirado(relogio)`, senão o nome do `EstadoConvite`.
  - `DELETE /{id:guid}` (204, 403, 404, 409): `CancelarAsync`; sem email nem limite.
  - `POST /{id:guid}/reenviar` (`.ExigeEnvioEmail()`; 200 `RespostaConvite`, 403, 404, 409, 429): lê o email do convite `AsNoTracking` (inexistente → 404), `TentarEnvioAutenticado` com a mesma chave (recusa → 429, nada muda), `ReenviarAsync`, depois do commit enfileira o convite com token novo.
  - Token: `IDataProtectionProvider.CreateProtector(PropositoToken).ToTimeLimitedDataProtector().Protect(id.ToString("N"), ExpiraEm)`; link `ModelosEmail.Link(opcoes, "/convites/aceitar", ("token", token))`.
- **`AcessosEndpoints.DarAsync`:** o `ProcurarAsync` passa a trazer o `EmailConfirmado`; com `fila.Disponivel` e conta confirmada, `TentarEnvioAutenticado` (mesma chave) antes da operação; depois do 201, aviso ou `AvisoLimitado`. Sem envio responde como hoje.
- **Índice único (dúvida 8 do sub-projecto 3):** em `POST convites` e `POST acessos`, `catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException)` à volta do `EscreverAsync`; com a transacção já desfeita relê `AsNoTracking` se o utilizador tem acesso à empresa: sim → 409 «O utilizador já tem acesso a esta empresa.»; não → relança (500).
- **`ModelosEmail`:** `Convite(destinatario, empresa, perfil, autor, link)` (tipo `convite`, «Convite para {empresa}», validade de 7 dias no texto, «se não esperava este convite, ignore-o»); `AcessoRecebido(destinatario, nome, empresa, perfil)` (tipo `acesso-recebido`, sem link). Nomes e link por `CodificacaoHtml.Codificar` no HTML.
- **`FilaEmail.AvisoLimitado(string tipo)`:** `[LoggerMessage]` de aviso com o tipo, sem endereço.
- **`Api.Contracts`:** `PedidoConvidar(string Email, [JsonRequired] Guid PerfilId)`; `RespostaConvite(Guid Id, string Email, Guid? PerfilId, string? Perfil, string Estado, DateTime ExpiraEm, Guid ConvidadoPorId, string ConvidadoPor, int Versao)`; os três tipos no `SiGestaoJsonContext`.

## Testes a escrever

Testador. `HostApi`: `CorpoConvidar(email, perfilId)` e `LerConvitesAsync(empresaId)` (contexto novo, `AsNoTracking`). Link e token lidos do `Texto`; o token valida-se com o `PropositoToken` e devolve o `Id`. `ConvitesTests` nos SGBD, com `email`, salvo indicação.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Api.Tests/Seguranca/ConvitesTests.cs` | `Convidar_EmailSemConta_Cria201EEnviaLink` | `(sgbd, SemConta\|PorConfirmar)` → 201, `Estado` «Pendente», `ExpiraEm` = relógio + 7 d; uma `convite` com `https://app.exemplo.test/convites/aceitar?token=…`, empresa, perfil e autor; sem acesso |
| idem | `Convidar_ContaConfirmada_DaAcessoEAvisa` | → 200 `RespostaAcesso`; acesso criado, nenhum convite; uma `acesso-recebido` com empresa e perfil |
| idem | `Convidar_ContaComAcesso_Responde409` | `(sgbd, Confirmada\|PorConfirmar)` → 409; nenhum convite nem mensagem |
| idem | `Convidar_PendenteExistente_Substitui` | 2 convites → o 1.º `Cancelado`, o 2.º `Pendente`; 2 mensagens com tokens diferentes |
| idem | `Convidar_SemEscalada_Responde403` | `(sgbd, PerfilNaoCabe\|SubstituidoNaoCabe)` → 403; convites e mensagens iguais |
| idem | `Convidar_PedidoInvalido_Recusa` | `(sgbd, EmailNulo\|EmailComEspacos\|PerfilInexistente)` → 400, 400, 404 |
| idem | `Convidar_QuartoNaHora_Responde429ENadaMuda` | 3 × 201 (capitalizações diferentes); 4.º → 429 com `Retry-After`, o 3.º continua pendente, sem 4.ª mensagem; `Relogio` + 1 h 1 s → 201 |
| idem | `Convidar_LimiteEsgotadoContaConfirmada_DaAcessoSemAviso` | 3 × `TentarEnvioAutenticado($"{empresa:N}:{normalizado}")` → 200, acesso, nenhuma mensagem; aviso no log sem o email |
| idem | `Convidar_OutraEmpresaGastouLimite_NaoImpede` | 3 convites da empresa B → A responde 201 com mensagem |
| idem | `Convidar_EmpresaComHtml_ChegaCodificado` | empresa `<b>X</b>` → HTML com `&lt;b&gt;X&lt;/b&gt;` |
| idem | `Convidar_SimultaneoComDarAcesso_NuncaAcessoEPendente` | conta por confirmar; 10 rondas de `POST convites` e `POST acessos` em paralelo → nunca acesso e pendente juntos |
| idem | `Convidar_AcessoRivalGravado_Responde409` | `(sgbd, Convites\|Acessos)`, conta confirmada; `AntesDeGravar` no `Acesso` grava um rival por outro contexto → 409; nada muda; sem mensagem |
| idem | `Convidar_RepeticaoDepoisDoCommitFalhado_UmSoPendente` | **#108.** `repeticao: true`; pendente P; interceptor de transacção lança uma vez, no commit, uma excepção transitória do provedor (`TimeoutException`; no PostgreSQL `NpgsqlException` com ela dentro) → 201; P `Cancelado` e um só pendente; uma mensagem |
| idem | `Listar_EstadosCalculados` | pendente, expirado (`Relogio` + 8 d), cancelado e aceite (`GestorConvites.AceitarAsync`); convite de outra empresa → 4 linhas com os estados, perfil e autor; sem o da outra |
| idem | `Cancelar_PendenteOuExpirado_Responde204` | `(sgbd, Pendente\|Expirado)` → 204, `Cancelado`, nenhuma mensagem |
| idem | `Reenviar_Expirado_RenovaEEnviaLinkNovo` | → 200, `ExpiraEm` = relógio + 7 d; mensagem com token novo para o mesmo `Id` |
| idem | `CancelarEReenviar_Recusas` | `(sgbd, Cancelar\|Reenviar, Inexistente\|OutraEmpresa\|JaCancelado\|NaoCabe)` → 404, 404, 409, 403; nada muda |
| idem | `Reenviar_QuartoNaHora_Responde429ENadaMuda` | 3 reenvios; 4.º → 429, `ExpiraEm` igual, sem mensagem |
| idem | `Convites_SemEnvio` | host sem `email`: `POST` e `reenviar` → 503; `GET` 200 e `DELETE` 204 |
| idem | `Convites_SemPermissao_Responde403` | perfil sem `Acessos.Gerir` → as quatro rotas 403 |
| idem | `Convites_Logs_SemTokenNemEmail` | convidar, reenviar e limite → nenhum registo com email, token ou link |
| `Api.Tests/Seguranca/AvisosSegurancaTests.cs` | `DarAcesso_ContaConfirmada_AvisaAcessoRecebido` | `POST acessos` → 201 e `acesso-recebido` com empresa e perfil |
| idem | `DarAcesso_PorConfirmarOuLimite_DaAcessoSemAviso` | `(sgbd, PorConfirmar\|LimiteEsgotado)` → 201, nenhuma mensagem; no 2.º, aviso no log sem email; no 1.º, o limite fica intacto |
| `Api.Tests/Email/ModelosEmailTests.cs` | `ConviteEAcessoRecebido_ValoresComHtml_Codificam` | empresa, perfil, autor e nome com `<b>` → `&lt;b&gt;` no HTML; texto sem HTML |
| `Api.Tests/Limites/LimitesIpTests.cs` (sem base) | `Documento_Convites_Documenta` | `POST`: 201 e 200 com os dois esquemas, 400, 404, 409, 429, 503; `GET` 200; `DELETE` 204, 404, 409; `reenviar` 200, 404, 409, 429, 503 |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_Convites_MantemValoresEmCamelCase` | `PedidoConvidar`, `RespostaConvite` e a lista |

## Ficheiros a tocar

- `Api/Seguranca/ConvitesEndpoints.cs` (novo): as quatro rotas, o token e o link.
- `Api/Seguranca/AcessosEndpoints.cs`: `EscreverAsync` (#108, sem commit em erro, traduções), `Consulta` `internal`, aviso, limite e 409 por índice no `DarAsync`.
- `Api/SiGestaoExtensions.cs`: `v1.MapConvites()`.
- `Api/Email/ModelosEmail.cs` (dois modelos) e `FilaEmail.cs` (`AvisoLimitado`).
- `Api.Contracts/PedidoConvidar.cs`, `RespostaConvite.cs` (novos), `SiGestaoJsonContext.cs`.
- Testes (testador): os da tabela e `HostApi.cs`.

## Riscos

- **Regressão:** o `Clear` por tentativa afecta acessos e perfis: nenhum depende de entidades seguidas antes do `EscreverAsync` (lidas `AsNoTracking`); o «sem commit em erro» não muda nenhum caminho actual (as recusas vêm dos `catch`). `POST acessos` sem envio responde como hoje.
- **Concorrência:** o envio fica fora da estratégia, depois do commit: uma repetição nunca duplica emails. O 409 por índice só responde depois de reler. O limite gasta-se antes da operação, também quando ela acaba em 409 (como a secção 8 pede).
- **Segurança:** token com o `Id` e validade igual à `ExpiraEm`; o link antigo continua a valer até à nova validade, porque aponta para o mesmo convite pendente (dúvida 2). Logs sem email, token nem link. **AOT:** `ToTimeLimitedDataProtector` e `Enum.ToString` sem reflexão. **SGBD:** sem SQL nem modelo novo; o teste da #108 depende da detecção de transitórias de cada provedor.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações (critério 2); o `Clear` não muda o que se grava.
- **Documentação: sim.** `api.md`: as quatro rotas, 201/200 no `POST`, 429 e 503, o aviso de acesso recebido em `POST acessos`. `testes.md`: os ajudantes novos do `HostApi` e o teste de repetição. Fechar a #108 no PR.

## Dúvidas para o responsável

1. **#108 resolvida no `EscreverAsync`**, com `ChangeTracker.Clear()` por tentativa, em vez de `Reload` no `GestorConvites`: é o único ponto por onde passam todas as escritas com convites; o `Core` não muda.
2. **Token com a validade da `ExpiraEm`** e sem a `Versao`: reenviar não invalida o link anterior (mesmo convite, mesmo destinatário). Alternativa: pôr a `Versao` no token e a fase 8 recusar versões antigas.
3. **Convite a quem não tem conta com o limite esgotado:** o `GestorConvites` corre e a transacção desfaz-se (429, nada muda), em vez de prever o caso antes. Custa uma transacção; evita a corrida da previsão.
4. **`POST acessos` só gasta o limite com envio e conta confirmada** (sem aviso possível, não gasta).
5. **Tamanho:** ~95 linhas, acima das 60 da regra, pela tabela de testes. **Recomendação:** não dividir, como nas fases 4 a 6. Alternativa: 7a (rotas de convites e #108) e 7b (aviso de acesso recebido, limite em `POST acessos` e 409 por índice).

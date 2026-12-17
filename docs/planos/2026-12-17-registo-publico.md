# Fase 9 do auto-registo — `registo-publico`

Fase 9 de `docs/planos/2026-12-16-auto-registo.md` (interpretação 3: a criação da empresa partilha-se com o `POST /v1/seguranca/empresas`). Contrato: secções 4 (`Identidade:*`), 5 («Tokens», linha «Registo»), 6 («Registo público», «Corridas apanhadas por índices únicos»), 8 (`publico`, `registos-concluidos`, `envio-email-publico`, CAPTCHA) e 10 (linha «Registo») de `docs/especificacoes/2026-11-30-auto-registo-design.md`; ADR 0015, 0021, 0022 e 0028. **Conferido no código:** o `EmpresasEndpoints.CriarAsync` grava a empresa no âmbito A (sem empresa activa) e cria o perfil Administrador e o acesso no âmbito B, na mesma ligação e transacção, com a releitura de `(Pais, NumeroFiscal)` depois do rollback; o `ContadorReservas` (`Reservar`/`Contar`/`Dispose`) e o `LimitesPedidos.TentarEnvioPublico` com a chave `email:{normalizado}` do `recuperar`; o `ComCaptcha`, o `ExigeEnvioEmail`, o `ChaveIp.De`, o `UtilizadoresEndpoints.RecusarCriacao` e o ponto único `TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(u), …BearerScheme)`; não há ainda nenhuma opção `Identidade:*`.

## Objectivo

Com `Identidade:AutoRegisto` ligado, deixar qualquer pessoa registar-se em dois passos: `POST /v1/seguranca/registo` envia o link (ou o aviso de conta existente) e responde sempre 202; `POST /v1/seguranca/registo/concluir` cria, numa transacção, a conta confirmada, a empresa, o perfil Administrador e o acesso, e devolve os tokens. Limitar os registos concluídos por IP (`registos-concluidos`).
**Fora:** página web do link; convite no cenário e prova com o Mailpit (fase 10); mudar o modelo, as migrações ou o `Core`; limites partilhados entre instâncias.

## Critérios de aceitação

1. `dotnet build` sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/*Migrations* src/Simansoft.SiGestao.Core Directory.Packages.props` vazio.
3. Os testes da tabela passam (os de base em todas as linhas de `Sgbds.Todos`, no CI); os existentes, incluindo `EmpresasTests` e `CorridasTests`, passam sem mudanças além do `HostApi` e do `ConstruirAsync` do `LimitesIpTests`.
4. O `OpenApiTests` da Comunidade continua verde (auto-registo desligado: as rotas não aparecem).
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **`OpcoesIdentidade`** (`Api/Seguranca/OpcoesIdentidade.cs`): `internal sealed record OpcoesIdentidade(bool AutoRegisto = false, int RegistosPorIpPorDia = 5)` com `Ler(IConfiguration?)` à mão, como o `OpcoesEmail`; valor que não seja `true`/`false`, ou inteiro < 1, → `InvalidOperationException` com a chave (o host não arranca). `AddSiGestao`: `TryAddSingleton(sp => OpcoesIdentidade.Ler(…))`.
- **404 com o auto-registo desligado:** o `MapSiGestao` só chama `v1.MapRegisto()` se `rotas.ServiceProvider.GetRequiredService<OpcoesIdentidade>().AutoRegisto`. Sem rota, o 404 vem do encaminhamento, antes do limitador e do 503, e o OpenAPI não a mostra.
- **`LimitesPedidos`:** construtor ganha `OpcoesIdentidade? identidade = null` (os testes actuais continuam a compilar); nova `ContadorReservas RegistosConcluidos` = `new("registos-concluidos", identidade?.RegistosPorIpPorDia ?? 5, TimeSpan.FromDays(1), relogio, logger)`.
- **`EmpresasEndpoints.CriarEmpresaAsync`** (interno, extraído do `CriarAsync` sem mudar o comportamento): recebe o contexto do pedido, `IServiceScopeFactory`, nome, país, número fiscal, fuso, `Func<IServiceProvider, CancellationToken, Task<(Guid AdministradorId, IResult? Recusa)>> administrador` e `Func<SiGestaoDbContext, CancellationToken, Task<bool>>? outraCorrida`. Por tentativa da estratégia: `new Empresa` (400), âmbito A, transacção, `Existe` (409), grava a empresa, chama `administrador(ambitoA.ServiceProvider)` (recusa → devolve-a sem commit), âmbito B, `CriarPerfilAdministradorAsync` (404), commit, 201 com `RespostaEmpresa`. O `catch (DbUpdateException)` passa a cobrir a gravação da empresa **e** o `administrador`: rollback, `ChangeTracker.Clear()`, `Existe` → 409 da empresa; `outraCorrida` verdadeira → 409 «Já existe uma conta com este email: entre, ou recupere a palavra-passe.»; senão relança. O `CriarAsync` passa `(_, _) => (pedido.AdministradorId, null)` e `outraCorrida: null`.
- **`RegistoEndpoints`** (`Api/Seguranca/RegistoEndpoints.cs`; grupo `/seguranca/registo`, `AllowAnonymous`, etiqueta «Segurança — Registo»; `internal const string PropositoToken = "Simansoft.SiGestao.Registo"`):
  - `POST ""` (`RequireRateLimiting(Publico)`, `ComCaptcha`, `ExigeEnvioEmail`; 202, 400, 429, 503): email vazio → 400 «Indique o email.»; `!AutenticacaoEndpoints.PodePesquisar` → 400 «O email é inválido.»; `TentarEnvioPublico($"email:{NormalizeEmail}")` falso → 429 (o mesmo contador do `recuperar`, antes de procurar). Conta com o `EmailNormalizado` → `ModelosEmail.ContaExistente(conta.Email, conta.Nome)`; sem conta → token `CreateProtector(PropositoToken).ToTimeLimitedDataProtector().Protect(email, TimeSpan.FromHours(24))`, link `ModelosEmail.Link(opcoes, "/registo/concluir", ("token", token))`, `ModelosEmail.Registo(email, link)`. Sempre 202, depois de enfileirar.
  - `POST "/concluir"` (`RequireRateLimiting(Publico)`; 200 `AccessTokenResponse`, 400, 409, 429): token vazio → 400 «Indique o token.»; `Unprotect` com `CryptographicException`/`FormatException` → 400 «O link de registo é inválido ou expirou.»; nome, palavra-passe ou um dos quatro campos da empresa em falta → 400 «Indique o nome, a palavra-passe e os dados da empresa (nome, país, número fiscal e fuso).». Depois, `using var reserva = limites.RegistosConcluidos.Reservar(ChaveIp.De(ip), out esperar)`; nula → 429 com `Retry-After`. `CriarEmpresaAsync` com o `administrador` que, no âmbito A, repõe `criada = null`, faz `new Utilizador(nome, email) { EmailConfirmado = true }` (`ArgumentException` → 400), `UserManager` desse âmbito `CreateAsync` (falha → `RecusarCriacao(…, mensagem da conta existente)`), `criada = u`; `outraCorrida` = existe `Utilizador` com esse `EmailNormalizado` (depois do rollback a conta deste pedido já não existe, por isso só a corrida real o torna verdadeiro). Sucesso → `reserva.Contar()` e o `SignIn` com `criada`; qualquer outro desfecho devolve a reserva no `Dispose`.
- **`ModelosEmail`:** `Registo(destinatario, link)` (tipo `registo`, link válido durante 24 horas) e `ContaExistente(destinatario, nome)` (tipo `conta-existente`, «Já tem conta. Se esqueceu a palavra-passe, recupere-a.», sem link nem token), com o nome codificado no HTML.
- **`Api.Contracts`:** `PedidoRegisto(string Email)` e `PedidoConcluirRegisto(string Token, string? Nome, string? PalavraPasse, string? NomeEmpresa, string? Pais, string? NumeroFiscal, string? Fuso)`, no `SiGestaoJsonContext`.

## Testes a escrever

Testador. `HostApi.CriarAsync` ganha `IReadOnlyDictionary<string, string?>? configuracao` (junta-se à configuração antes do `Build`); `LimitesIpTests.ConstruirAsync` ganha `bool autoRegisto = false`. `Api.Tests/Seguranca/RegistoTests.cs`, nos SGBD, `email: true` e `Identidade:AutoRegisto=true`; token tirado do link `https://app.exemplo.test/registo/concluir?token=…`. **O limite `publico` é 10/min por IP:** o passo 1 usa IP distintos do `concluir`; quem passa de 10 pedidos no mesmo IP semeia o contador. O token de registo usa o relógio do sistema: avançar o `Relogio` não o expira (o expirado forja-se com `PropositoToken` e uma validade no passado).

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `RegistoTests.cs` | `Registo_EmailSemConta_EnviaLink` | → 202; uma mensagem `registo` para o email, com o link; nada na base |
| idem | `Registo_EmailComConta_EnviaAvisoSemToken` | → 202; mensagem `conta-existente` sem `token=` |
| idem | `Registo_QuartoEnvioNaHoraParaOEmail_Responde429` | 2 `registo` e 1 `recuperar` para o mesmo email (IP distintos) → o 4.º `registo` 429 com `Retry-After`; 3 mensagens |
| idem | `Registo_PedidoInvalido_Responde400` | `(sgbd, SemEmail\|EmailInvalido)` → 400; sem mensagens |
| idem | `Concluir_TokenValido_CriaTudoEDevolveTokens` | → 200 com `accessToken` que serve para `GET /v1/seguranca/eu`; conta com o email como foi escrito, `EmailConfirmado`, sem `MudarPalavraPasse`; empresa; perfil Administrador; acesso |
| idem | `Concluir_EmailQueGanhouConta_Responde409` | conta criada depois do link → 409 com a mensagem; empresa não criada |
| idem | `Concluir_NumeroFiscalRepetido_Responde409` | → 409 «Já existe uma empresa com este número fiscal neste país.»; nenhuma conta |
| idem | `Concluir_CorridaNoIndice_Responde409` | `(sgbd, Email\|NumeroFiscal)`: `AntesDeGravar` no `Utilizador` ou na `Empresa` `Added` grava o rival por outro âmbito → 409; nada deste pedido fica |
| idem | `Concluir_TokenInvalido_Responde400` | `(sgbd, SemToken\|Alterado\|Expirado\|DeConvite)` → 400; nada criado |
| idem | `Concluir_PedidoInvalido_Responde400` | `(sgbd, SemNome\|PalavraPasseCurta\|SemEmpresa\|FusoInvalido)` → 400; nada criado |
| idem | `Concluir_SextoRegistoDoIpEm24Horas_Responde429` | 5 concluídos do IP X; o 6.º → 429 com `Retry-After`, sem conta nem empresa; `Relogio` +24 h → o 6.º passa |
| idem | `Concluir_FalhadosNaoContam` | do IP X: token inválido, 409 do número fiscal e uma excepção (`AntesDeGravar` lança) e depois 5 concluídos → todos 200 |
| idem | `Concluir_LimiteConfigurado10_SextoPassa` | `Identidade:RegistosPorIpPorDia=10` → o 6.º do IP 200 |
| idem | `Concluir_DezEmSimultaneoCom4Registos_SoUmCria` | 4 registos semeados no `RegistosConcluidos` do IP; 10 `concluir` em paralelo, emails e números fiscais distintos → um 200, nove 429; uma empresa nova |
| idem | `Concluir_RepeticaoDepoisDoCommitFalhado_UmaContaEUmaEmpresa` | `repeticao: true`, `FalhaNoCommit` com a transitória do provedor (como na fase 7) → 200; uma conta, uma empresa, um acesso |
| idem | `Desligado_RegistoEConcluir_Respondem404` | host sem a opção → 404 nos dois |
| idem | `Registo_SemEnvio_Responde503` / `Registo_Logs_SemTokenEmailNemPalavraPasse` | sem `email` → 503 (o `concluir` com token forjado → 200); logs sem token, email nem palavra-passe |
| `Seguranca/OpcoesIdentidadeTests.cs` | `Ler_SemChaves_DesligadoE5` / `Ler_ValorInvalido_LancaInvalidOperationException` | omissão; `(AutoRegisto=talvez\|RegistosPorIpPorDia=0\|=x)` → excepção com a chave |
| `Limites/LimitesPedidosTests.cs` | `RegistosConcluidos_LimiteDasOpcoes_RecusaEDepoisDe24HorasLiberta` | limite 2: a 3.ª reserva nula; +24 h passa |
| `Limites/LimitesIpTests.cs` (sem base) | `Publico_Registo_11oResponde429`, `Documento_Registo_Documenta`, `Documento_Desligado_SemRegisto` | 11.º → 429; `registo` 202/400/429/503 e `concluir` 200 (`AccessTokenResponse`)/400/409/429, etiqueta «Segurança — Registo»; desligado, sem os caminhos |
| `Email/ModelosEmailTests.cs` | `Registo_TemLinkE24Horas`, `ContaExistente_NomeComHtml_Codificado` | — |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_PedidoRegisto_…`, `IdaEVolta_PedidoConcluirRegisto_MantemValoresEmCamelCase` | todos os campos |

**Membros novos:** `OpcoesIdentidade` (`Ler`, `AutoRegisto`, `RegistosPorIpPorDia`); `LimitesPedidos.RegistosConcluidos`; `EmpresasEndpoints.CriarEmpresaAsync`; `RegistoEndpoints.PropositoToken` e `MapRegisto`; `ModelosEmail.Registo`/`ContaExistente`; `PedidoRegisto`, `PedidoConcluirRegisto`.

## Ficheiros a tocar

- `Api/Seguranca/RegistoEndpoints.cs` e `OpcoesIdentidade.cs` (novos); `EmpresasEndpoints.cs`: extrair `CriarEmpresaAsync`.
- `Api/SiGestaoExtensions.cs`: `OpcoesIdentidade` e mapeamento condicional; `Api/Limites/LimitesPedidos.cs`: `RegistosConcluidos`; `Api/Email/ModelosEmail.cs`: dois modelos.
- `Api.Contracts/PedidoRegisto.cs`, `PedidoConcluirRegisto.cs` (novos) e `SiGestaoJsonContext.cs`.
- Testes (testador): os da tabela, `HostApi.cs`, `LimitesIpTests.ConstruirAsync`.

## Riscos

- **Regressão:** a extracção muda o `POST empresas` só de sítio; o `catch` mais largo apanha também falhas no `administrador`, que lá é trivial. Os `EmpresasTests` e `CorridasTests` guardam-no.
- **Concorrência:** a reserva antes de criar impede passar o limite em pedidos simultâneos; o estado capturado (`criada`) repõe-se em cada tentativa; os tokens emitem-se uma vez, depois do commit; a corrida no email rebenta dentro do `CreateAsync` e é apanhada pelo `catch` partilhado.
- **Segurança:** o 202 do passo 1 é igual com ou sem conta e o limite por email aplica-se antes de procurar (sem enumeração); só quem controla o email chega ao 409 «conta existente»; logs sem token, email nem palavra-passe (o `ContadorReservas` regista só o IP, como em `falhas-entrada`). **AOT:** opções lidas à mão, sem binder; `Protect`/`Unprotect` sem reflexão. **SGBD:** sem SQL nem modelo novos.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações (critério 2); o código EF só muda de método.
- **Documentação: sim.** `api.md`: registo e conclusão (corpos, 202, 200 com tokens, 400, 409, 429, 503 e 404 com o auto-registo desligado). `criar-uma-distro.md`: `Identidade:AutoRegisto` e `Identidade:RegistosPorIpPorDia`. Glossário: «Token de registo» (`RegistoEndpoints.PropositoToken`). Especificação, secção 5: o token leva o email como foi escrito (dúvida 1). Sem ADR novo.

## Dúvidas para o responsável

1. **Email no token.** A especificação diz «com o email normalizado», mas o normalizado é o email em maiúsculas e ficaria como `Email` da conta. **Recomendação:** o token leva o email como foi escrito (já validado); a unicidade continua pelo normalizado. Alternativa: levar os dois.
2. **404 por não mapear as rotas**, em vez de um filtro: a opção lê-se no arranque (mudá-la exige reiniciar, como o `Email`) e o OpenAPI só mostra o registo quando está ligado.
3. **Teste de concorrência com o contador semeado:** 4 registos reais e 10 conclusões dariam 14 pedidos do mesmo IP no minuto, acima do `publico`; os 4 semeiam-se no `RegistosConcluidos`.
4. **Tamanho:** cerca de 95 linhas, pela tabela; como nas fases 4 a 8, não se divide. Se preferir, 9a (opções, `registo`, modelos) e 9b (extracção, `concluir`, `registos-concluidos`).

# Fase 6 do 3c — `passkeys-entrada`

Fase 6 do [índice](2026-12-18-passkeys-externos.md) (dúvida 4; P2; secção 6 «Entrar» e linha `Api.Tests` «Passkeys» da secção 9; critério 4) da [especificação](../especificacoes/2026-11-30-passkeys-externos-design.md); ADR 0023 e 0028. Assenta nas fases [2](2026-12-19-sessao-recente.md), [3](2026-12-19-formas-entrada.md), [4](2026-12-19-kit-passkeys.md) e [5](2026-12-20-passkeys-registo.md). Rotas pela dúvida 1 da fase 5: `autenticacao/chave-acesso`. Branch `feat/passkeys-entrada`.

## Objectivo

Entrar só com uma chave de acesso, de forma anónima: `POST /v1/seguranca/autenticacao/chave-acesso/opcoes` dá as opções de pedido e um estado de uso único, e `POST /v1/seguranca/autenticacao/chave-acesso` valida a asserção, aplica a regra do contador, actualiza a chave e emite os tokens pelo ponto único. **Fora:** registo e gestão (fase 5); modelo, migrações e `Core`; o bloqueio da conta por palavra-passe (dúvida 4 do índice: não se aplica a este caminho); as issues #129, #136, #137, #138, #140, #141, #142 e #143, que não se resolvem aqui (dúvida 6).

## Critérios de aceitação

1. `dotnet build` sem avisos; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio. Com um aviso `IL2xxx`/`IL3xxx`, a fase pára e volta ao responsável.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* Directory.Packages.props` vazio.
3. Os testes abaixo passam em todas as linhas de `Sgbds.Todos`; os existentes de `ChavesAcessoTests`, `FalhasEntradaTests`, `LimitesIpTests`, `EntrarTests` e `OpenApiTests` passam só com as mudanças listadas.
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

No `AutenticacaoEndpoints` (dúvida 5), um subgrupo `/chave-acesso` do grupo anónimo, com `.ExigeFormaEntrada(FormaEntrada.ChaveAcesso)` (não exige autenticação) e a etiqueta «Segurança — Autenticação».
- **Estado:** `internal const string PropositoEntradaChaveAcesso = "Simansoft.SiGestao.EntradaChaveAcesso"`; protector `CreateProtector(PropositoEntradaChaveAcesso).ToTimeLimitedDataProtector()`, sem sub-propósito (não há utilizador), 5 minutos. O propósito diferente do registo faz um estado de registo falhar aqui. `RegistoUsoUnico` ganha `const string PrefixoEntradaChaveAcesso = "chave-acesso-entrada:"`; nada mais muda nele.
- **`POST …/opcoes`** (`autenticacao`, sem corpo): `MakeRequestOptionsAsync(null, http)`; 200 `RespostaOpcoesChaveAcesso(Opcoes, Estado)` (o DTO da fase 5). Estados 200, 404, 429.
- **`POST …`** (`autenticacao`), `PedidoEntrarChaveAcesso(JsonElement Credencial, string Estado)`, por esta ordem:
  1. credencial que não é objecto ou estado vazio → 400 «Indique a credencial e o estado.», sem contar (como o `entrar` com campos em falta);
  2. `limites.FalhasEntrada.Reservar(ChaveIp.De(...))` nulo → 429; daqui em diante, cada falha faz `reserva.Contar()` e responde 401 com `ChavesAcessoEndpoints.MensagemNaoAceite` («A chave de acesso não foi aceite.», que passa a `internal`), sem o motivo e sem log;
  3. `Unprotect` falha (`CryptographicException`/`FormatException`: alterado, expirado, de outro propósito) → falha;
  4. `PerformAssertionAsync` (`CredentialJson = Credencial.GetRawText()`); `!Succeeded` (credencial desconhecida ou apagada, assinatura, origem, `userHandle`) → falha; se o handler lançar com uma credencial mal formada, apanha-se a excepção concreta que o teste mostrar e é falha;
  5. `TentarUsar(PrefixoEntradaChaveAcesso, estado, validoAte)` falso → falha (dúvida 1: depois da asserção);
  6. `!sessoes.CanSignInAsync(resultado.User)` (inactivo) → falha. **Sem** `IsLockedOutAsync` e sem tocar em `TentativasFalhadas`/`BloqueadoAte` (dúvida 4 do índice; dúvida 3);
  7. relê a chave **com tracking** por `ChaveAcesso.ProcurarPorCredencial(…, resultado.Passkey.CredentialId)` e `UtilizadorId == resultado.User.Id`; nula → falha;
  8. `internal static bool ContadorAceite(uint novo, long guardado) => (novo == 0 && guardado == 0) || novo > guardado`, contra o `Contador` relido; falso → falha;
  9. `Contador = novo`, `ComCopia = IsBackedUp`, `UtilizadorVerificado = IsUserVerified`, `UltimaUtilizacaoEm = relogio.GetUtcNow().UtcDateTime`; `SaveChangesAsync`; `DbUpdateConcurrencyException` → falha (dúvida 2);
  10. `TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(utilizador), authenticationScheme: Bearer)`: `momento_entrada` novo (é entrar); a reserva liberta-se sem contar.
  Estados 200, 400, 401, 404, 415, 429. A palavra-passe temporária aplica-se sozinha: o `PedidoMiddleware` lê `MudarPalavraPasse` em cada pedido.
- **Concorrência:** a `Versao` de `ChaveAcesso` já é `[ConcurrencyCheck]` (`Entidade`). Ler com tracking **depois** do handler e aplicar a regra a essa leitura fecha a corrida: se a outra asserção gravou antes, a regra recusa; se gravou depois, o `UPDATE … WHERE Versao` falha. Sem bloqueio, sem `ExecuteUpdate`, sem modelo novo.

## Testes a escrever

Testador. Configuração `HostApi.ConfiguracaoFormasEntrada`; `AutenticadorPasskeyFalso("https://app.exemplo.co.mz")`, registado pela `RegistarChaveAcessoAsync` da fase 5 (o contador do registo fica guardado). Ajudantes novos na `HostApi`: `OpcoesEntradaChaveAcessoAsync(ip)`, `EntrarChaveAcessoAsync(credencialJson, estado, ip)` e `EntrarChaveAcessoAsync(autenticador, ip)`; estado expirado forjado com o propósito e tempo negativo, como o `Forjar` da fase 5 (#143: nenhum teste move o `RelogioAjustavel` entre opções e entrada). Cada 401 confere a mesma mensagem.
- **`Api.Tests/Seguranca/EntradaChaveAcessoTests.cs`** (nos SGBD): `Opcoes_Anonimo_DevolveOpcoesSemCredenciais` (`rpId`, `challenge`, `userVerification` `required`, sem `allowCredentials`, `timeout` 300000, estado); `Opcoes_OnzePedidosNoMinuto_Passam`; `ChaveAcesso_SemConfiguracao_Responde404` (`Theory`: opções, entrar); `Entrar_AssercaoValida_DevolveTokensEActualizaChave` (contador 5→6, `ComCopia`, `UltimaUtilizacaoEm` do relógio; o token passa em `/v1/teste/sessao-recente`); `Entrar_EstadoInvalido_Responde401EConta` (`Theory`: reutilizado depois de entrar, expirado, alterado, estado do registo); `Entrar_CredencialDesconhecida_Responde401EConta` (`Theory`: nunca registada, apagada); `Entrar_AssinaturaAlterada_Responde401EConta`; `Entrar_CredencialMalFormada_Responde401EConta`; `Entrar_ContadorNaoSobe_Responde401ENaoActualiza` (`Theory`: 5/5, 5/4, 5/0); `Entrar_ContadorZeroSincronizada_EntraDuasVezes` (`BE` e `BS`); `Entrar_UtilizadorInactivo_Responde401EConta`; `Entrar_CorpoIncompleto_Responde400SemContar` (`Theory`: sem credencial, sem estado); `Entrar_ContaBloqueada_EntraSemMexerNoBloqueio` (`BloquearAsync`); `Entrar_FalhasComChaveDoUtilizador_NaoBloqueiamConta` (5 assinaturas alteradas; `TentativasFalhadas` 0; entra com a palavra-passe); `Entrar_PalavraPasseTemporaria_SoValeNoQuePermite` (`LigarMudarPalavraPasseAsync`; `GET eu` 200, `GET eu/chaves-acesso` 403); `Entrar_DuasAssercoesSimultaneasComMesmoContador_SoUmaEntra` (`Task.WhenAll`, dois estados, contador 5→6: um 200 e um 401 em qualquer intercalação); `Entrar_Logs_SemEstadoNemAssercao` (critério 6); `FormasEntrada_SoChaveAcesso_EntraEApagarDa409` (critério 4: entra com palavra-passe, regista, `DELETE eu/palavra-passe`, entrar com palavra-passe 401, entra com a chave, `DELETE eu/chaves-acesso/{id}` 409 e a chave fica).
- **Unitário** no mesmo ficheiro: `ContadorAceite_Casos_SegueARegraDaSeccao6` (`Theory`: 0/0 sim; 1/0 sim; 6/5 sim; 5/5, 4/5 e 0/5 não).
- **Alterados:** `FalhasEntradaTests` (`EntrarChaveAcesso_20Falhas_21aResponde429SemVerificar`; `EntrarChaveAcesso_PartilhaFalhasComPalavraPasse` (10 + 10, a 21.ª dá 429 nos dois); `EntrarChaveAcesso_SucessoNaoConta`); `LimitesIpTests.Autenticacao_61PedidosNoMinuto_Responde429ComRetryAfter` com as duas rotas; `SiGestaoJsonContextTests` (ida e volta de `PedidoEntrarChaveAcesso`); `Comunidade.Tests/OpenApiTests` (opções `[200, 404, 429]`, entrar `[200, 400, 401, 404, 415, 429]`, ambas sem `security`).

**Membros novos:** `PropositoEntradaChaveAcesso`, `ContadorAceite`, `PrefixoEntradaChaveAcesso`, `MensagemNaoAceite` `internal`, `PedidoEntrarChaveAcesso`.

## Ficheiros a tocar

- `Api/Seguranca/AutenticacaoEndpoints.cs` (subgrupo e dois endpoints); `RegistoUsoUnico.cs` (prefixo); `ChavesAcessoEndpoints.cs` (`MensagemNaoAceite` `internal`).
- `Api.Contracts`: criar `PedidoEntrarChaveAcesso.cs`; `SiGestaoJsonContext.cs`.
- Testes (testador): os acima e `HostApi.cs`.

## Riscos

- **AOT:** `MakeRequestOptionsAsync` e `PerformAssertionAsync` estão na evidência; `JsonElement` já serve na fase 5. **SGBD:** só a procura do `Core` (comprimento incluído) e um `SaveChanges` com a `Versao`; sem SQL nem modelo. **Regressão:** o grupo `autenticacao` ganha um subgrupo; `entrar` e `renovar` não mudam.
- **Concorrência:** duas entradas legítimas simultâneas com contador zero (passkey sincronizada em dois aparelhos) podem dar conflito de `Versao` e uma 401; rara, repete-se (dúvida 2). O mesmo estado duas vezes: o `Lock` do registo deixa passar uma.
- **Segurança:** a mesma 401 para tudo; o tempo de resposta difere entre credencial desconhecida e assinatura errada, mas os identificadores são aleatórios e não se enumeram. O estado não fica ligado a ninguém, e sem o autenticador não serve. Opções anónimas enchem o `RegistoUsoUnico` só com asserções válidas (dúvida 1), o que reduz a #142 sem a resolver. Por instância, como na fase 5.

## Etapas condicionais

- **Revisão de dados: não.** Não muda modelo, mapeamento nem migrações (critério 2); a concorrência usa a `Versao` que já existe. Passa a sim se a dúvida 2 escolher a alternativa.
- **Documentação: sim.** `api.md` (secção «Entrar»): opções e estado (5 minutos, uso único), a asserção, a regra do contador, a 401 única que conta na `falhas-entrada`, o bloqueio da palavra-passe que não se aplica, a palavra-passe temporária que se mantém, e `momento_entrada` novo.

## Dúvidas para o responsável

1. **Quando se gasta o estado.** Recomendação: `TentarUsar` só depois de a asserção passar, para que só asserções válidas ocupem o registo (#142); reutilizar o estado continua a dar 401. Alternativa: antes da asserção, como no registo, e então qualquer IP enche o registo com estados válidos e asserções falsas, até 20 por hora.
2. **Contador em simultâneo.** Recomendação: concorrência optimista pela `Versao` (desenho), sem revisão de dados. Alternativa: `ExecuteUpdate` condicional (`Contador < novo`, ou zero e zero) que soma a `Versao` à mão e evita a 401 rara do contador zero; revisão de dados passa a sim.
3. **Entrar com chave numa conta com falhas de palavra-passe.** Recomendação: não zera `TentativasFalhadas` nem `BloqueadoAte`, porque o bloqueio é só da palavra-passe e acaba sozinho. Alternativa: zerar, como o `PasswordSignInAsync` faz quando acerta.
4. **CAPTCHA.** Recomendação: sem `ComCaptcha`, porque uma asserção não se adivinha e a `falhas-entrada` trava o abuso. Alternativa: com, como o `entrar`.
5. **Ficheiro.** Recomendação: `AutenticacaoEndpoints`, onde já estão o grupo anónimo, as políticas e o `entrar`. Alternativa: `ChavesAcessoEndpoints`, com um segundo grupo anónimo.
6. **Issues.** #129: fica aberta; com esta fase, uma entrada gasta dois pedidos dos 60 do balde `autenticacao` (opções e asserção), e o `metodos` gasta mais um. A decisão continua na #129. #142: reduzida pela dúvida 1, não resolvida. #143: os testes forjam a expiração e não mexem no relógio, e a correcção da issue deve cobrir também este estado. #136, #137 e #138: não tocam, porque não há transacção explícita nem `FornecedoresActivos`. #140 e #141: não tocam, porque a entrada não tem nome nem `excludeCredentials`.

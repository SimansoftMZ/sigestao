# Fase 9 do 3c — `entrada-externa`

Fase 9 do [índice](2026-12-18-passkeys-externos.md) (dúvida 4; interpretações 4 e 5; P6; secção 7 «Entrar», casos 1, 2, 3 e 5; critérios 2, 5 e 6) da [especificação](../especificacoes/2026-11-30-passkeys-externos-design.md); ADR 0023 e 0028. Assenta na [fase 8](2026-12-20-logins-externos.md): o `ValidadorTokensExternos`, o nonce, o `IUserLoginStore` e o aviso «forma de entrar associada». Branch `feat/entrada-externa`.

## Objectivo

`POST /v1/seguranca/autenticacao/externo` troca um ID token de Google, Apple ou Microsoft, com o nonce, pelos tokens do siGestão: entra pelo login associado (caso 2) ou associa automaticamente pela P6 a uma conta com o email confirmado e avisa (caso 3); o resto responde 401 com a mensagem do caso 5. **Fora:** o caso 4 e o campo `nome` do pedido (fase 10; até lá, o caso 4 responde como o 5); convite (11); Facebook (12; aqui responde como token recusado, como na fase 8); modelo, migrações e `Core`.

## Critérios de aceitação

1. `dotnet build` sem avisos; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* Directory.Packages.props src/*/*.csproj` vazio (sem modelo, migrações nem pacotes).
3. Os testes abaixo passam (os de integração em todas as linhas de `Sgbds.Todos`; os do validador sem Docker), e os de `LoginsExternosTests`, `ValidadorTokensExternosTests`, `FalhasEntradaTests`, `SiGestaoJsonContextTests` e `OpenApiTests` só com as mudanças listadas.
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **Validador:** `IdentidadeExterna` ganha `bool EmailGarantido`, calculado no `ValidarAsync` (a regra P6 num só sítio). Com `Email` não nulo: Google, `email_verified` verdadeiro e o domínio do email (depois do último `@`) igual a `gmail.com` ou à afirmação `hd` (ordinal, sem distinguir maiúsculas); Apple, `email_verified`; Microsoft, `xms_edov`. «Verdadeiro» é o `bool` `true` ou o texto `"true"` (sem distinguir maiúsculas; a Apple manda texto). Sem `Email`, falso. O Facebook nunca chega aqui.
- **`EntradaExternaEndpoints.cs`** (novo, `internal static`), mapeado no `MapAutenticacao` (`grupo.MapPost("/externo", EntradaExternaEndpoints.EntrarAsync)`), anónimo, `RequireRateLimiting(Autenticacao)`, sem captcha. `PedidoEntrarExterno(string Fornecedor, string Token, string Nonce)`. Por esta ordem:
  1. campos vazios, grandes (`MaximoToken`/`MaximoNonce` do `LoginsExternosEndpoints`, passam a `internal`) ou fornecedor desconhecido → 400 `LoginsExternosEndpoints.MensagemCampos`, sem contar;
  2. `forma != Facebook && !opcoes.Activa(forma)` → 404 `ExigenciaFormaEntrada.Mensagem`, sem contar;
  3. `limites.FalhasEntrada.Reservar(ChaveIp…)` → 429, como o `EntrarChaveAcessoAsync`;
  4. `ValidarAsync` nulo → 401 `LoginsExternosEndpoints.MensagemRecusado`, conta (caso 1);
  5. **caso 2:** `LoginExterno.ProcurarPorChave(...).AsTracking()` (inclui removidos; interpretação 4). Removido → 401 `MensagemNaoAssociada`, conta. Activo → `FindByIdAsync` do dono; `!CanSignInAsync` (inactivo) → 401 `MensagemNaoAssociada`, conta; senão `UltimaUtilizacaoEm = agora`, `SaveChangesAsync` (a `Versao` fecha a corrida com o `DELETE`), `TypedResults.SignIn(CreateUserPrincipalAsync)`;
  6. **caso 3:** par inexistente, `EmailGarantido`, `PodePesquisar`, `FindByEmailAsync` com `EmailConfirmado` e `CanSignInAsync` → `UserManager.AddLoginAsync(u, new InformacaoLoginExterno(...))`; sucesso → `fila.Avisar(... FormaEntradaAssociada ...)` e `SignIn`;
  7. **caso 5:** o resto → 401 `MensagemNaoAssociada` = «Esta conta externa não está associada. Entre de outra forma e associe-a, ou registe-se.», conta;
  8. **corridas (#157 e a da fase 8):** `DbUpdateConcurrencyException` no caso 2, `ConcurrencyFailure` ou `LoginAlreadyAssociated` no `AddLoginAsync`, e `InvalidOperationException` ou `DbUpdateException` no caso 3, tratados num só ramo: `contexto.ChangeTracker.Clear()` e 409 `EuEndpoints.MensagemConflito`, sem contar (dúvida 2); um `DbUpdateException` ou `InvalidOperationException` sem o par activo depois do `Clear` relança, como na fase 8;
  9. `ArgumentException` do `Core` (chave que o validador aceita e o `Core` recusa) → 401 `MensagemRecusado`, conta.
- A palavra-passe temporária e o bloqueio da conta seguem a fase 6: o primeiro aplica-se depois de entrar, o segundo não impede (dúvida 4 do índice). Nenhum log; o token, o nonce e a chave não saem em respostas.
- **OpenAPI:** `Produces<AccessTokenResponse>(200)`, `ProducesProblem` 401, 404 e 409. Anónimo, o `DocumentacaoOpenApi` junta só 400 e 415 (corpo) e 429 (limite): estados `[200, 400, 401, 404, 409, 415, 429]`, sem `security`.

## Testes a escrever

Testador. `sub` sempre novo (`Guid.NewGuid().ToString("N")`) e emails únicos (`{guid}@gmail.com` ou `{guid}@empresa.test`): a base é partilhada entre hosts da classe. `HostApi`: `CriarUtilizadorAsync(..., string? email = null)`; `GravarLoginExternoAsync(..., string? chave = null)`; `CorpoEntrarExterno` e `EntrarExternoAsync(fornecedor, token, nonce, ip = null)`.
- **`Api.Tests/Externos/ValidadorTokensExternosTests.cs`** (sem SGBD): `ValidarAsync_RegraP6_EmailGarantido` (`Theory` fornecedor × afirmações × email → esperado: Google `@gmail.com` e `@GMAIL.com` com `email_verified` bool e texto, sim; Google outro domínio sem `hd`, `hd` diferente, sem `email_verified`, `email_verified` falso, não; Google `hd` igual, sim; Apple com e sem `email_verified`; Microsoft com `xms_edov` `true`, `false`, ausente; qualquer um sem `email`, não).
- **`Api.Tests/Seguranca/EntradaExternaTests.cs`** (nos SGBD): `EntrarExterno_LoginAssociado_DevolveTokensEActualizaUltimaUtilizacao` (`Theory`: Google, Apple, Microsoft `{tid}:{oid}`; o token responde 200 em `/v1/seguranca/eu`); `EntrarExterno_UtilizadorInactivo_Responde401EConta`; `EntrarExterno_LoginRemovido_Responde401SemAssociar` (conta confirmada `@gmail.com` e token garantido: a linha fica removida e ninguém a ganha); `EntrarExterno_AssociacaoAutomatica_AssociaAvisaEEntra` (`Theory`: Google `@gmail.com`, Google `hd`, Apple, Microsoft `xms_edov`; host com `email`: linha com `Email` e o dono certo, aviso no `host.Email`, 200); `EntrarExterno_EmailNaoGarantido_Responde401SemAssociar` (`Theory`: Google outro domínio sem `hd`, Microsoft sem `xms_edov`); `EntrarExterno_ContaNaoElegivel_Responde401SemAssociar` (`Theory`: email por confirmar, conta inactiva, sem conta; a mesma mensagem nos três); `EntrarExterno_TokenRecusado_Responde401EConta` (`Theory`: assinatura, audiência, validade, nonce reutilizado, nonce não emitido, Facebook); `EntrarExterno_CamposEmFalta_Responde400SemContar` (`Theory`, como `Defeito` da fase 8); `EntrarExterno_FornecedorSemConfiguracao_Responde404`; `EntrarExterno_ContaBloqueada_EntraSemMexerNoBloqueio`; `EntrarExterno_ParGravadoEntretanto_Responde409` (`AntesDeGravar`, `LoginExterno` `Added`); `EntrarExterno_ParGravadoEntreAsLeituras_Responde409` (`AntesDeConsultar` na consulta do store a `LoginExterno`, a que vem depois da do caso 2 e da do `UserManager`); `EntrarExterno_LoginRemovidoEntretanto_Responde409` (`AntesDeGravar`, `Modified`, `ExecuteUpdate` que preenche o `RemovidoEm` e soma a `Versao`); nos três, a seguir, um nonce novo responde como o estado gravado (200 ou 401) e prova que o tracker ficou limpo; `EntrarExterno_CriterioCinco_DePontaAPonta` (associa e entra; o mesmo token e nonce reenviados, 401; outro domínio sem `hd`, 401 sem linha); `EntrarExterno_Logs_SemTokenNonceNemChave`.
- **Alterados:** `FalhasEntradaTests`: `EntrarExterno_20Falhas_21aResponde429SemVerificar` e `EntrarExterno_SucessoNaoConta`. `SiGestaoJsonContextTests`: `PedidoEntrarExterno`. `Comunidade.Tests/OpenApiTests.Documento_EntrarChaveAcesso_TemEstadosESemSecurity`: `("/v1/seguranca/autenticacao/externo", [200, 400, 401, 404, 409, 415, 429])`.

**Membros novos:** `IdentidadeExterna.EmailGarantido`; `EntradaExternaEndpoints.EntrarAsync` e `MensagemNaoAssociada` (`internal`); `PedidoEntrarExterno`; os ajudantes do `HostApi` acima.

## Ficheiros a tocar

- `Api/Externos/ValidadorTokensExternos.cs`: `EmailGarantido` e a regra P6.
- criar `Api/Seguranca/EntradaExternaEndpoints.cs`; `AutenticacaoEndpoints.cs`: uma linha no `MapAutenticacao`; `LoginsExternosEndpoints.cs`: `MaximoToken` e `MaximoNonce` a `internal`.
- `Api.Contracts`: criar `PedidoEntrarExterno.cs`; `SiGestaoJsonContext.cs` (o pedido).
- Testes (testador): os acima e `HostApi.cs`.

## Riscos

- **Segurança:** a P6 decide quem entra numa conta alheia: o Google só com `gmail.com` ou `hd`, nunca o Facebook, nunca com email por confirmar nem num login removido (testes acima). As 401 do caso 5 têm a mesma mensagem com e sem conta; o tempo difere, mas só para quem já tem um token válido desse email. Nonce de uso único (critério 5); logs e corpos sem segredos (critério 6).
- **Concorrência:** índice único, `Versao` e o `Clear` depois de cada falha de gravação (#157); provados de forma determinística pelos interceptores.
- **SGBD:** só a procura do `Core` (com o `Length`) e um `SaveChanges` com `Versao`; sem SQL nem `ExecuteUpdate` novo. **AOT:** nada novo (afirmações lidas como `bool`/`string`, JSON por source generator).
- **Regressão:** o `IdentidadeExterna` ganha um campo; a associação manual ignora-o. #129: a entrada gasta dois pedidos do balde `autenticacao` (nonce e entrada).

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações; reutiliza o store e a procura da fase 8, e a única escrita nova é a `UltimaUtilizacaoEm` por `SaveChanges`.
- **Documentação: sim.** `api.md`: «Entrar com um fornecedor» (pedido, estados 200, 400, 401, 404, 409, 429, a regra P6 por fornecedor, o login removido que só volta pela associação manual, o aviso, o 409 que pede nonce novo).

## Dúvidas para o responsável

1. **Mensagens 401.** Recomendação: token ou nonce recusado → `MensagemRecusado` da fase 8; removido, inactivo, por confirmar, sem conta e email não garantido → a do caso 5, que não revela o estado da conta. Alternativa: uma só mensagem para todas, como nas chaves de acesso.
2. **Corridas.** Recomendação: 409 «A conta foi alterada entretanto. Tente de novo.», sem contar; o cliente pede um nonce novo e entra pelo caso 2. Alternativa: depois do `Clear`, reler o par e entrar logo pelo caso 2 (menos um pedido, mais um ramo).
3. **#157 na raiz.** Recomendação: o `Clear` no endpoint, como pedido; a fase 8 fica como está (o ramo `ConcurrencyFailure` do `AssociarAsync` não grava mais nada). Alternativa: o `UpdateAsync` do store larga também os `LoginExterno` e `ChaveAcesso` pendentes do utilizador quando há conflito, o que corrige todos os chamadores de uma vez.

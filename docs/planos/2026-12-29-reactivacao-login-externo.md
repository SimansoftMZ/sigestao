# `reactivacao-login-externo` — a entrada externa nunca reactiva um login removido

Issue [#159](https://github.com/SimansoftMZ/sigestao/issues/159); ADR 0023 («um login removido nunca volta a associar-se automaticamente»). Branch `fix/reactivacao-login-externo`, a partir da `main` com o `falhas-autenticacao`.

## Objectivo

Fechar a corrida em que `POST autenticacao/externo` não encontra o par no caso 2, outro pedido o grava e remove, e o caso 3 o reactiva pelo store: a entrada passa a responder 409 e a linha fica removida. **Fora:** a associação manual e os convites, que continuam a reactivar; #156; modelo, migrações e `Core`; o 500 da associação e do convite quando o par é gravado e removido entre a leitura do store e a gravação (não reactiva nada, e repetir o pedido resolve). **Decidido pelo responsável:** a entrada diz ao store para não reactivar, e a corrida dá 409.

## Critérios de aceitação

1. `dotnet build` sem avisos novos (`IL2xxx`/`IL3xxx` incluídos), `dotnet test --no-build --coverlet` verde e `dotnet format --verify-no-changes` limpo.
2. Um par gravado e removido entre a leitura do caso 2 e a do store dá 409 «A conta foi alterada entretanto. Tente de novo.», sem contar como falha; a linha mantém o dono e o `RemovidoEm`, sem registo de auditoria de alteração. A entrada seguinte, com um nonce novo, dá 401.
3. Um par gravado e removido entre a leitura do store e a gravação dá o mesmo 409, em vez de 500.
4. A associação manual e o convite continuam a reactivar: os testes actuais passam sem alterações.

## Desenho

- **Indicação ao store.** `InformacaoLoginExterno` ganha o parâmetro final `bool podeReactivar = true` e a propriedade `PodeReactivar`. No `AddLoginAsync`, o ramo do `Reactivar` exige também `(login as InformacaoLoginExterno)?.PodeReactivar != false`; senão cai na `InvalidOperationException` que já existe, com a mensagem «O login externo já está associado ou foi removido.». Só a entrada externa passa `podeReactivar: false`. O valor por omissão deixa iguais a associação, o convite e um `UserLoginInfo` simples.
- **Tradução para 409.** O `catch` de `EntradaExternaEndpoints.EntrarAsync` já apanha `InvalidOperationException` e `DbUpdateException`, mas relança se não houver par activo. Passa a perguntar se o par existe, activo ou removido: `AnyAsync(ct)` sem o filtro, como o `RegistoEndpoints` já faz. Um par removido à partida sai no caso 2 sem excepção, por isso encontrá-lo removido no `catch` é sempre uma corrida. Sem o par, a falha continua a ser relançada.
- **Porque não a `CorridaException`.** É privada do endpoint; lançá-la do store ligava os dois e deixava o critério 3 em 500.
- **Auditoria.** Hoje a reactivação errada grava, na mesma transacção, uma `Alteracao` do `LoginExterno` sem autor, com o `RemovidoEm` a nulo e talvez outro dono: o registo é fiel, mas de um acto que o titular não fez. Com a correcção, o store lança antes do `SaveChanges` e nada se captura; no critério 3, o registo desfaz-se com a gravação. A captura automática não muda o desenho.

## Testes a escrever

Testador. Em `Api.Tests/Seguranca/EntradaExternaTests.cs`, nos dois SGBD (`Sgbds.Todos`), com 19 falhas postas, uma conta confirmada com o email do token e um rival:
- `EntrarExterno_ParGravadoERemovidoEntreAsLeituras_Responde409SemReactivar`: como `EntrarExterno_ParGravadoEntreAsLeituras_Responde409`, com `AntesDeConsultar` na 3.ª consulta a `LoginExterno`, e a acção `GravarLoginExternoAsync(rival.Id, "Google", removido: true, chave: conta.Chave)`. Espera 409 `MensagemConflito`; uma só linha, do rival, com `RemovidoEm`; `LerRegistosAsync` pelo `EntidadeId` da linha só com a `Criacao`; a conta sem logins. Depois, com um nonce novo, 401 `MensagemNaoAssociada` (se o 409 tivesse contado, seria 429). Hoje falha com 200.
- `EntrarExterno_ParGravadoERemovidoAntesDeGravar_Responde409`: o mesmo, com `AntesDeGravar` em `LoginExterno` `Added`. Hoje falha porque a `DbUpdateException` sobe.

**Guardas que já existem e ficam iguais:** `LoginsExternosTests.Associar_ParRemovido_ReactivaAMesmaLinha`, `ConvitesAceitarExternoTests.Aceitar_ExternoParRemovido_ReactivaParaContaNova`, `UtilizadorStoreTests.AddLoginAsync_ParRemovido_Reactiva` e `AddLoginAsync_ParActivo_Lanca`, e em `EntradaExternaTests` `EntrarExterno_LoginRemovido_Responde401SemAssociar` e as três corridas actuais. Sem teste novo do store: o primeiro teste acima passa pelo ramo novo.

**Membros novos** (`internal`): o parâmetro `podeReactivar` e a propriedade `InformacaoLoginExterno.PodeReactivar`. Os testes não os usam, por isso compilam antes do código.

## Ficheiros a tocar

- `Api/Seguranca/UtilizadorStore.cs`: a condição e a mensagem no `AddLoginAsync`; o parâmetro, a propriedade e o resumo em `InformacaoLoginExterno`.
- `Api/Seguranca/EntradaExternaEndpoints.cs`: `podeReactivar: false` no caso 3; o `AnyAsync` sem filtro e o comentário do `catch`.

## Riscos

- **Regressão:** no `catch`, uma falha de gravação que não seja corrida passa a dar 409 também com o par removido; só acontece se ele foi removido durante o pedido. Com o par activo já era assim.
- **Segurança:** reactivar passa a exigir sempre uma sessão recente ou o link de um convite. Um chamador novo que se esqueça do parâmetro reactiva: hoje só há três chamadores, e os outros dois devem reactivar.
- **Concorrência:** o índice `IX_LoginExterno_Chave` inclui os removidos, por isso fecha o critério 3; a `Versao` continua a fechar a remoção durante o caso 2.
- **SGBD e AOT:** a mesma consulta com menos um filtro; sem SQL, reflexão ou JSON novos.
- **Conflitos com o `falhas-autenticacao`:** nenhum em `src/` nem nos testes previstos nesse plano; só o `api.md` é comum, na mesma secção. Por isso o branch parte da `main` já com ele.

## Etapas condicionais

- **Revisão de dados: não**; sem modelo nem migrações, e o store passa a escrever menos.
- **Documentação: sim.** `api.md`, «Entrar com um fornecedor»: a linha do 409 («um par gravado em simultâneo, mesmo que já removido») e o ponto «Corrida» («sem o par gravado» em vez de «sem o par activo»; a entrada nunca reactiva). `convencoes.md`: só a associação manual e o convite reactivam. Na especificação `passkeys-externos-design.md`, secção 5: a entrada pára no caso 2 e, numa corrida, o store recusa reactivar. Sem ADR novo, porque isto cumpre o 0023; sem `CHANGELOG.md`, porque nenhuma API pública muda.

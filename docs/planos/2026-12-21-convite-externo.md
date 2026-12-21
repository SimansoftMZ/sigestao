# Fase 11 do 3c — `convite-externo`

Fase 11 do [índice](2026-12-18-passkeys-externos.md) (secção 7 «Aceitar um convite com um fornecedor»; critérios 2 e 6) da [especificação](../especificacoes/2026-11-30-passkeys-externos-design.md); ADR 0023 («aceita um fornecedor em vez da palavra-passe»), 0021 e 0028. Assenta no `convites/aceitar` do 3b, na [fase 8](2026-12-20-logins-externos.md) (validador, `AddLoginAsync` do store com reactivação), na [9](2026-12-21-entrada-externa.md) e na [10](2026-12-21-registo-externo.md). Branch `feat/convite-externo`.

## Objectivo

`POST convites/aceitar` aceita, em vez da palavra-passe, o bloco `externo` (fornecedor, token, nonce): para um email sem conta cria a conta confirmada, sem palavra-passe e com o login externo, na mesma transacção que aceita o convite. Para um email com conta confirmada, o bloco ignora-se e responde-se como no 3b. **Fora:** Facebook (12: até lá o token é recusado, 400); a correcção da #156; a #159; modelo, migrações, `Core` e pacotes; avisos por email (a conta acabou de nascer pela mão da própria pessoa, como no registo da fase 10).

## Critérios de aceitação

1. `dotnet build` sem avisos; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* Directory.Packages.props src/*/*.csproj` vazio.
3. Os testes abaixo passam em todas as linhas de `Sgbds.Todos`; `ConvitesAceitarTests`, `LimitesIpTests` e `SiGestaoJsonContextTests` só com as mudanças listadas.
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **Contrato:** `PedidoAceitarConvite` ganha `PedidoAssociarLoginExterno? Externo = null` no fim; reutiliza-se o tipo da fase 8 (mesmos três campos), já no `SiGestaoJsonContext`.
- **Ordem, antes da transacção:** token do convite vazio → 400 (como hoje). Com `Externo`: `PalavraPasse` presente → 400 «Indique a palavra-passe ou o fornecedor, não os dois.» (decisão 2); campos em falta, acima de `MaximoToken`/`MaximoNonce`, fornecedor desconhecido ou `ChaveAcesso` → 400 `MensagemCampos`; fornecedor desligado (excepto Facebook) → 404 `ExigenciaFormaEntrada.Mensagem`. Depois o token e a leitura do convite (400, como hoje), e só então `validador.ValidarAsync` (um link inválido não gasta o nonce); `null` → 400 `MensagemRecusado`. A validação fica fora da estratégia de execução: o nonce é de uso único e uma repetição reutiliza a `IdentidadeExterna` já validada.
- **Email:** basta o do convite (decisão 3). A conta fica com o email do convite, confirmado; o `LoginExterno.Email` guarda o do token, que pode ser outro ou nulo. O `EmailGarantido` não se consulta.
- **Conta nova, com bloco:** `Nome` em falta → 400 «Indique o nome.»; `CreateAsync(nova)` sem palavra-passe e `AddLoginAsync(nova, new InformacaoLoginExterno(…))` antes do `GestorConvites.AceitarAsync`. Pelo store: par inexistente insere; par removido reactiva a linha para a conta nova (`Reactivar`); par activo → `LoginAlreadyAssociated` → 409 `LoginsExternosEndpoints.MensagemJaAssociada`; `ConcurrencyFailure` → 409 `MensagemCorridaConta`; `ArgumentException` (chave que o `Core` recusa) → 400 `MensagemRecusado`; `InvalidOperationException` do store (par activo visto depois da verificação) → 409 `MensagemJaAssociada`. Todos ≥ 400, logo rollback pelo `EscreverAsync`.
- **Par removido reactiva-se, ao contrário da fase 10.** O token de registo da 10 tem até 24 horas e prova o controlo da conta externa no momento da entrada; se entretanto o par foi associado e removido, reactivá-lo com essa prova velha contornaria a regra do caso 2 (um login removido só volta por associação manual ou convite). Aqui o token valida-se agora, com nonce novo, e o link prova o email: é a associação manual numa conta nova, que a especificação manda reactivar. O preço é a #156: o `Reactivar` sobrescreve o `UtilizadorId`, e o dono anterior perde o rasto do login que removeu (e a linha fica com o `Email` antigo). A fase 8 já tem este comportamento; esta fase acrescenta-lhe um caminho, sem o piorar. Decisão 1.
- **Conta existente confirmada:** o bloco já validado ignora-se, nenhum login se associa, 200 sem corpo (decisão 4). Conta por confirmar: 409 do 3b, sem mudanças.
- **Corridas:** o índice `IX_LoginExterno_Chave` fecha a inserção simultânea e a `Versao` da linha a reactivação simultânea. O `DbUpdateException` cai no `EscreverSemCorridaAsync`, que passa a fazer `contexto.ChangeTracker.Clear()` antes de reler (#157, para todos os chamadores); o predicado do aceitar acrescenta «ou o par está activo» → 409 `MensagemCorridaConta`.
- **Limites:** a `publico` (10 por minuto por IP) já se aplica; sem `falhas-entrada` nem `registos-concluidos` (decisão 5).
- **OpenAPI:** `ProducesProblem(404)`; a descrição diz o bloco, a recusa com palavra-passe, o 409 do par e que com conta existente o bloco se ignora. Nenhum log novo; token, nonce, chave e email nunca em logs.

## Testes a escrever

Testador. `sub` sempre `Guid.NewGuid().ToString("N")` e emails pelo `NovoEmail()`: a base é partilhada. Criar `Api.Tests/Seguranca/ConvitesAceitarExternoTests.cs` (`partial class ConvitesTests`, nos SGBD); `AceitarLinkAsync` ganha `PedidoAssociarLoginExterno? externo = null`.
- `Aceitar_ExternoEmailSemConta_CriaContaSemPalavraPasseComLogin` (`Theory` Google, Apple, Microsoft; `palavraPasse: null`): 200 com tokens; `HashPalavraPasse` nulo, `EmailConfirmado`; um `LoginExterno` do dono; acesso com o perfil; convite `Aceite`; com nonce novo, `EntrarExternoAsync` dá 200 (caso 2).
- `Aceitar_ExternoEmailDoTokenDiferente_ContaFicaComEmailDoConvite` (`Theory`: outro email, sem email, Google sem `hd` noutro domínio): conta com o email do convite; `LoginExterno.Email` igual ao do token ou nulo.
- `Aceitar_ExternoParRemovido_ReactivaParaContaNova`: `GravarLoginExternoAsync(outro.Id, "Google", removido: true, chave: sub)`; 200; a mesma linha (`Id`) com `UtilizadorId` da conta nova e `RemovidoEm` nulo; o outro fica sem logins (#156).
- `Aceitar_ExternoParActivoDeOutroUtilizador_Responde409`: `MensagemJaAssociada`; sem conta nova; convite `Pendente` com a mesma `Versao`; o login intacto.
- `Aceitar_ExternoParGravadoEntretanto_Responde409` (`Theory`: `AntesDeGravar` em `LoginExterno` `Added` grava o par rival activo; em `LoginExterno` `Modified` reactiva-o para outro com `ExecuteUpdate` da `Versao`): `MensagemCorrida`; sem conta nova; convite `Pendente`.
- `Aceitar_ExternoContaConfirmada_IgnoraBloco`: 200 sem corpo; acesso dado; nenhum `LoginExterno` com o `sub`; `Versao`, `Nome` e `HashPalavraPasse` da conta iguais.
- `Aceitar_ExternoComPalavraPasse_Responde400` e `Aceitar_ExternoSemNome_Responde400`.
- `Aceitar_ExternoInvalido_Responde400` (`Theory`: campos em falta, fornecedor desconhecido, `ChaveAcesso`, token alterado, nonce reutilizado, nonce não emitido, Facebook): sem conta; convite intacto.
- `Aceitar_ExternoFornecedorDesligado_Responde404` (host sem Google pelo `configuracao`).
- `Aceitar_ExternoRepeticaoDepoisDoCommitFalhado_UmaContaEUmLogin` (`FalhaNoCommit`, `repeticao: true`).
- `Aceitar_ExternoLogs_SemTokenNonceChaveNemEmail`.
- **Alterados:** `LimitesIpTests.Documento_AceitarConvite_Documenta`: `"404"` nos estados. `SiGestaoJsonContextTests.IdaEVolta_PedidoAceitarConvite_MantemValoresEmCamelCase`: com `Externo` (`externo.fornecedor` em camelCase) e sem ele.

**Membros novos:** `PedidoAceitarConvite.Externo`; o parâmetro `externo` do `AceitarLinkAsync`.

## Ficheiros a tocar

- `Api/Seguranca/ConvitesEndpoints.cs`: validação do bloco, conta sem palavra-passe com `AddLoginAsync`, predicado de corrida, 404 e descrição no OpenAPI.
- `Api/Seguranca/AcessosEndpoints.cs`: `ChangeTracker.Clear()` no `catch` do `EscreverSemCorridaAsync`.
- `Api.Contracts/PedidoAceitarConvite.cs`: `Externo` e documentação XML.
- Testes (testador): os acima.

## Riscos

- **Segurança:** quem tem o link cria a conta com o seu fornecedor, como hoje com a sua palavra-passe: o link é a prova (especificação). A reactivação de um removido exige token e nonce actuais. Nenhuma conta existente ganha uma forma de entrar sem sessão recente.
- **Concorrência:** índice único, `Versao` e `Clear`, provados pelos interceptores; o nonce gasta-se uma vez, fora das repetições.
- **SGBD:** só o store, a procura do `Core` e `SaveChanges`; sem SQL. **AOT:** JSON pelo `SiGestaoJsonContext`; sem reflexão.
- **Regressão:** quebra binária do construtor de `PedidoAceitarConvite` (`CHANGELOG.md`); o `Clear` no `EscreverSemCorridaAsync` toca três chamadores, que só relêem sem tracking.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações; usa a entidade, o índice e o store das fases 1 e 8.
- **Documentação: sim.** `api.md`: «Aceitar um convite com um fornecedor» (bloco, 400, 404, 409, conta existente); `CHANGELOG.md`: `PedidoAceitarConvite.Externo`.

## Decisões para o responsável

1. **Par removido.** Recomendação: reactivar para a conta nova, como a especificação e a fase 8, e tratar a #156 à parte para os dois caminhos. Alternativa: 409 como na fase 10 até a #156 estar resolvida.
2. **Palavra-passe e bloco juntos.** Recomendação: 400, pelo ADR 0023 («em vez da palavra-passe») e pela decisão 1 da fase 10; quem a quiser define-a em `eu/palavra-passe`. Alternativa: aceitar as duas.
3. **Email do token.** Recomendação: basta o convite; a especificação aceita o Facebook, que não garante o email, porque «a prova do email é o link». Alternativa: exigir o mesmo email garantido, o que exclui o Facebook e a Microsoft sem `xms_edov`.
4. **Resposta com conta existente.** A especificação diz que «a resposta diz» para entrar com a conta e associar lá; o 3b responde 200 sem corpo. Recomendação: 200 sem corpo e a regra na descrição do OpenAPI e no `api.md` (o cliente sabe que enviou o bloco e mostra o texto), sem dois esquemas no 200. Alternativa: corpo `RespostaConviteAceite(Mensagem)` só neste caso. Nos dois, um bloco inválido dá 400 mesmo com conta existente.
5. **Limites.** Recomendação: só a `publico`; o token do convite já é a barreira e um ID token assinado não se adivinha. Alternativa: reservar a `falhas-entrada` antes de validar, como na entrada.

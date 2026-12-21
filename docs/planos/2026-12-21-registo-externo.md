# Fase 10 do 3c — `registo-externo`

Fase 10 do [índice](2026-12-18-passkeys-externos.md) (P7; secção 7 «Entrar», caso 4; critérios 2 e 6) da [especificação](../especificacoes/2026-11-30-passkeys-externos-design.md); ADR 0023 e 0028. Assenta na [fase 9](2026-12-21-entrada-externa.md) (`EntradaExternaEndpoints`, `EmailGarantido`), na [fase 8](2026-12-20-logins-externos.md) e no `registo/concluir` do 3b. Branch `feat/registo-externo`.

## Objectivo

Sem conta para o email garantido e com o auto-registo ligado, `POST autenticacao/externo` responde 202 com um token de registo do fornecedor; `POST registo/concluir` aceita-o, sem palavra-passe, e cria numa transacção o utilizador confirmado, o `LoginExterno`, a empresa e o acesso. **Fora:** convite (11); Facebook (12; nunca chega ao caso 4); a corrida da #159 (não se mexe na entrada pelos casos 2 e 3); modelo, migrações, `Core` e pacotes.

## Critérios de aceitação

1. `dotnet build` sem avisos; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* Directory.Packages.props src/*/*.csproj` vazio.
3. Os testes abaixo passam em todas as linhas de `Sgbds.Todos`; `RegistoTests`, `EntradaExternaTests`, `LimitesIpTests`, `SiGestaoJsonContextTests` e `OpenApiTests` só com as mudanças listadas.
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **Pedido de entrada:** `PedidoEntrarExterno` ganha `string? Nome = null` no fim (a Apple só o dá no primeiro login). Mais de 200 caracteres → 400 `MensagemCampos`, sem contar; o conteúdo valida-se na conclusão, pelo construtor do `Utilizador`.
- **Caso 4, na entrada:** `EntrarOuAssociarAsync` devolve `(Utilizador? Entrou, bool Registar)`. `Registar` só no ramo do caso 3, com o par inexistente (um removido já saiu no caso 2: não regista), `EmailGarantido`, `PodePesquisar`, `FindByEmailAsync` nulo (conta por confirmar segue para o 5) e `opcoes.AutoRegisto`. Então 202 `RespostaRegistoExterno(Token, Email, Nome)`, sem contar na `falhas-entrada` e sem escrita (sem corrida nova). Desligado → 401 do caso 5, como hoje.
- **Token do fornecedor:** `RegistoEndpoints.PropositoTokenExterno = "Simansoft.SiGestao.RegistoExterno"`, distinto do `PropositoToken` do email: um nunca se abre com o protector do outro. Conteúdo `DadosRegistoExterno(Email, Fornecedor, Chave, Nome)` (`internal`, no `ApiJsonContext`, source generator), `ToTimeLimitedDataProtector`, 24 h.
- **Conclusão:** tenta o protector do email (caminho do 3b, sem mudanças: exige palavra-passe); se falhar, o do fornecedor; os dois falham → 400 «O link de registo é inválido ou expirou.». Com o do fornecedor: `PalavraPasse` presente → 400 «O registo com um fornecedor não leva palavra-passe.» (decisão 1); nome = `pedido.Nome ?? dados.Nome`, em falta ou empresa incompleta → 400 «Indique o nome e os dados da empresa (nome, país, número fiscal e fuso).»; fornecedor desligado entretanto (`TentarFornecedor` e `opcoes.Activa`) → 404 `ExigenciaFormaEntrada.Mensagem`, porque a conta nasceria sem forma de entrar; depois a reserva da `registos-concluidos`, como no 3b, e só o sucesso conta.
- **Transacção:** no callback do `CriarEmpresaAsync` (âmbito A, mesma transacção): `LoginExterno.ProcurarPorChave(contextoA…AsNoTracking())` incluindo removidos → existe: 409 `MensagemLoginExistente` = «Esta conta externa já foi associada a uma conta. Entre de outra forma.» (rollback ao sair); senão `CreateAsync(nova)` sem palavra-passe, `contextoA.Add(new LoginExterno(nova.Id, …, Email, agora))` e `SaveChangesAsync`. Só insere, nunca reactiva (não passa pelo `AddLoginAsync` do store).
- **Corridas:** o índice `IX_LoginExterno_Chave` (inclui removidos) fecha a corrida; o `DbUpdateException` cai no `catch` do `CriarEmpresaAsync`, que já faz rollback e `ChangeTracker.Clear()`. O `outraCorrida` passa de `Task<bool>` a `Task<IResult?>` (a resposta a dar, ou nulo para relançar): o registo devolve 409 `MensagemContaExistente` se o email ganhou conta e 409 `MensagemLoginExistente` se o par apareceu. Único outro chamador: `EmpresasEndpoints.CriarAsync`, com `null`.
- **OpenAPI:** `autenticacao/externo` ganha `Produces<RespostaRegistoExterno>(202)`; `registo/concluir` ganha `ProducesProblem(404)`. Nenhum log novo; token, nonce, chave e email nunca em logs.

## Testes a escrever

Testador. `sub` sempre novo e emails únicos (`{guid}@gmail.com`): a base é partilhada entre hosts da classe. `HostApi`: `CorpoEntrarExterno` e `EntrarExternoAsync` ganham `string? nome = null`. Host com `Identidade:AutoRegisto = true` pelo parâmetro `configuracao`.
- **criar `Api.Tests/Seguranca/RegistoExternoTests.cs`** (nos SGBD): `EntrarExterno_SemContaComRegistoLigado_Responde202ComToken` (`Theory` Google `@gmail.com`, Apple, Microsoft `xms_edov`; corpo com token, email e nome; nenhum utilizador nem login gravado; não conta na `falhas-entrada`); `EntrarExterno_RegistoLigadoSemDireito_Responde401` (`Theory`: Google outro domínio sem `hd`, Microsoft sem `xms_edov`, conta por confirmar, login removido; mensagem do caso 5, nenhuma linha nova); `EntrarExterno_NomeGrande_Responde400SemContar`; `Concluir_TokenExterno_CriaContaComLoginEDevolveTokens` (sem palavra-passe: `HashPalavraPasse` nulo, `EmailConfirmado`, `LoginExterno` do dono com o email, empresa e acesso Administrador; o token responde 200 em `/v1/seguranca/eu`; um nonce novo entra pelo caso 2); `Concluir_TokenExterno_NomeDoPedidoOuDoToken` (`Theory`: só no token, só no pedido, nos dois prevalece o do pedido, em nenhum → 400); `Concluir_TokenExternoComPalavraPasse_Responde400`; `Concluir_TokenExternoParExistente_Responde409` (`Theory`: activo de outra conta, removido; sem conta nem empresa novas; a linha removida fica removida e com o dono antigo); `Concluir_TokenExternoParGravadoEntretanto_Responde409` (`AntesDeGravar` armado em `Utilizador` `Added` grava o par rival; `MensagemLoginExistente`; sem empresa); `Concluir_TokenExternoEmailQueGanhouConta_Responde409`; `Concluir_TokenExternoFornecedorDesligado_Responde404` (host sem Google, token forjado); `Concluir_TokenExternoInvalido_Responde400` (`Theory`: alterado, expirado, propósito do nonce); `Concluir_TokenExternoSextoDoIp_Responde429`; `RegistoExterno_Logs_SemTokensNonceChaveNemEmail`. Tokens forjados com `DadosRegistoExterno` e `ApiJsonContext`, como o `Forjar` do `RegistoTests`.
- **Alterados:** `RegistoTests.Concluir_PedidoInvalido_Responde400`: caso `SemPalavraPasse` (token do email sem palavra-passe, 400 `MensagemPedidoIncompleto`). `LimitesIpTests` (linha de `registo/concluir`): `["200", "400", "404", "409", "429"]`. `OpenApiTests`: `("/v1/seguranca/autenticacao/externo", [200, 202, 400, 401, 404, 409, 415, 429])`. `SiGestaoJsonContextTests`: `RespostaRegistoExterno` e `PedidoEntrarExterno` com `Nome`.

**Membros novos:** `PedidoEntrarExterno.Nome`; `RespostaRegistoExterno`; `DadosRegistoExterno`; `RegistoEndpoints.PropositoTokenExterno` e `MensagemLoginExistente` (`internal`); os parâmetros `nome` do `HostApi`.

## Ficheiros a tocar

- `Api/Seguranca/EntradaExternaEndpoints.cs`: `Nome`, o desfecho `Registar` e o 202; OpenAPI no `AutenticacaoEndpoints.cs` (mapeamento).
- `Api/Seguranca/RegistoEndpoints.cs`: emissão do token (método `internal` chamado pela entrada), conclusão pelo fornecedor, `DadosRegistoExterno`, 404 no OpenAPI.
- `Api/Seguranca/EmpresasEndpoints.cs`: `outraCorrida` devolve `IResult?`.
- `Api/ApiJsonContext.cs`: `DadosRegistoExterno`.
- `Api.Contracts`: `PedidoEntrarExterno.cs` (`Nome`); criar `RespostaRegistoExterno.cs`; `SiGestaoJsonContext.cs`.
- Testes (testador): os acima e `HostApi.cs`.

## Riscos

- **Segurança:** o caso 4 só com email garantido (P6), sem conta e sem par, incluindo removidos: um login removido nunca regista nem se reactiva. Os propósitos distintos impedem usar o token do fornecedor como o do email (e criar conta com palavra-passe sem prova do email pelo link) e vice-versa. O token não é de uso único, mas uma segunda conclusão dá 409 pelo email ou pelo par.
- **Concorrência:** só inserções; índices únicos e o rollback com `Clear` que já existe. Não piora a #159: a entrada não muda nos casos 2 e 3.
- **SGBD:** só a procura do `Core` e `SaveChanges`; sem SQL nem `ExecuteUpdate`. **AOT:** JSON do token pelo `ApiJsonContext`.
- **Regressão:** `PedidoEntrarExterno` ganha um parâmetro opcional (quebra binária do construtor no pacote `Api.Contracts`: `CHANGELOG.md`); o `outraCorrida` muda de tipo (dois chamadores).

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações; a inserção do `LoginExterno` usa a entidade e o índice da fase 1.
- **Documentação: sim.** `api.md`: «Registar com um fornecedor» (202 e corpo, conclusão sem palavra-passe, 400, 404, 409, 429); `CHANGELOG.md`: `Nome` e `RespostaRegistoExterno`.

## Decisões para o responsável

1. **Palavra-passe com o token do fornecedor.** Recomendação: recusar (400): a especificação diz «sem palavra-passe», e ignorá-la deixaria o cliente a julgar que a definiu; quem a quiser define-a depois em `eu/palavra-passe`. Alternativa: aceitá-la opcional.
2. **Corpo do 202.** Recomendação: token, email e nome, para o cliente preencher o formulário. Alternativa: só o token.
3. **Fornecedor desligado na conclusão.** Recomendação: 404, como as outras formas desligadas (fase 2). Alternativa: 400 de token inválido, sem mudar o OpenAPI do `concluir`.

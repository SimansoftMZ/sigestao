# Passkeys e fornecedores externos — índice das fases

Implementação do sub-projecto 3c da Fase 1, desenhado na [especificação das passkeys e dos fornecedores externos](../especificacoes/2026-11-30-passkeys-externos-design.md) e decidido no ADR 0023, com os ADR 0003, 0004, 0019, 0021, 0026 e 0028. Assenta no que os sub-projectos 3 ([índice](2026-12-10-identidade.md)) e 3b ([índice](2026-12-16-auto-registo.md)) deixaram na `main`: o `HashPalavraPasse` opcional, o ponto único de emissão (`SignInManager` e `TypedResults.SignIn`), o `UtilizadorStore` que cresce por interfaces, o `EmailConfirmado`, as políticas `autenticacao`, `falhas-entrada` e `registos-concluidos`, a fila de email e os avisos de segurança, o `registo/concluir` e o `convites/aceitar`. São doze fases, pela ordem das dependências. Cada uma tem plano (escrito pelo `/fluxo`), branch `feat/<tema>` e pull request próprios, e deixa sozinha `dotnet build`, `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` verdes. Nenhuma altera definições do repositório no GitHub nem publica pacotes.

## Objectivo

Deixar entrar no siGestão sem palavra-passe: com uma passkey ou com uma conta Microsoft/Entra, Google, Apple ou Facebook. Estas formas de entrar valem tanto como a palavra-passe; uma conta pode ficar sem palavra-passe, mas nunca sem nenhuma forma de entrar. Acrescentar ou retirar uma forma de entrar exige sessão recente e gera um aviso de segurança.

## Âmbito, segundo a especificação

**Dentro:** entidades `ChaveAcesso` e `LoginExterno` e a migração `FormasEntrada`; o `UtilizadorStore` com `IUserPasskeyStore` e `IUserLoginStore`; configuração `Identidade:Passkeys:*` e `Identidade:Externos:*` e o `GET autenticacao/metodos`; a afirmação `momento_entrada` e a sessão recente; formas de entrar (`eu/metodos`, definir e retirar a palavra-passe, nunca a última); passkeys (registar, entrar, gerir); nonce e validação de tokens (OIDC para Google, Apple, Microsoft e Facebook Limited Login; `debug_token` e `/me` para o Facebook clássico); associação manual, automática, registo e aceitação de convite com um fornecedor; o registo de uso único; os seis avisos novos; `EmissorOidcFalso` e `AutenticadorPasskeyFalso` no kit de testes; guias e `ROADMAP.md`.

**Fora:** 2FA e passkeys como segundo factor; outros fornecedores; verificação da atestação (aceita-se `none`); gestão das formas de entrar de outros utilizadores pelo IT; ficheiros de associação das apps (`assetlinks.json`, domínios associados), que são da distro e do cliente; registo de uso único partilhado entre instâncias (risco da secção 12 da especificação).

**Já na `main`, sem fase:** o ADR 0023 (aceite), os termos `Chave de acesso`, `Login externo`, `Forma de entrar` e `Sessão recente` do glossário e o 3c no `ROADMAP.md`.

## Fases

| Ordem | Tema | Entrega | Depende de |
|---|---|---|---|
| 1 | `formas-entrada-modelo` | `ChaveAcesso`, `LoginExterno`, procuras por `byte[]` com comprimento e a migração `FormasEntrada` | — |
| 2 | `sessao-recente` | Configuração das formas de entrar, `GET autenticacao/metodos`, `momento_entrada`, `.ExigeSessaoRecente()` (403) e `.ExigeFormaEntrada()` (404) | — |
| 3 | `formas-entrada` | Contagem com bloqueio («nunca a última») no `Core`; `GET eu/metodos`; definir e retirar a palavra-passe; avisos «palavra-passe definida» e «retirada» | 1 e 2 |
| 4 | `kit-passkeys` | `AutenticadorPasskeyFalso` no `Testing` | — |
| 5 | `passkeys-registo` | `IUserPasskeyStore`, opções do `IPasskeyHandler`, `RegistoUsoUnico`; `eu/passkeys` (opções, registar, listar, renomear, apagar); avisos | 3 e 4 |
| 6 | `passkeys-entrada` | `autenticacao/passkey/opcoes` e `autenticacao/passkey`, contador, `falhas-entrada`; critério 4 | 5 |
| 7 | `kit-oidc` | `EmissorOidcFalso` (OIDC e Graph do Facebook) no `Testing`; pacote `Microsoft.IdentityModel` | — |
| 8 | `logins-externos` | Nonce; validação OIDC de Google, Apple e Microsoft; `IUserLoginStore`; `eu/logins-externos` (associar, listar, remover); avisos | 6 e 7 |
| 9 | `entrada-externa` | `POST autenticacao/externo`: casos 2, 3 e 5 da secção 7; critério 5 | 8 |
| 10 | `registo-externo` | Caso 4: token de registo e `registo/concluir` sem palavra-passe | 9 |
| 11 | `convite-externo` | Bloco `externo` no `convites/aceitar` | 10 |
| 12 | `facebook` | Facebook clássico (`debug_token`, `/me`) e Limited Login, nos caminhos que o aceitam | 11 |

Podem correr em paralelo, por não tocarem nos mesmos ficheiros de código:

- **As fases 1, 2, 4 e 7.** A 1 fica no `Core`, nas migrações e nos `Core.Tests` e `Comunidade.Tests`; a 2 no `AutenticacaoEndpoints`, no `SiGestaoExtensions`, nas opções e nos `Api.Tests`; a 4 e a 7 só no `Testing` e nos `Testing.Tests`. A 4 e a 7 tocam ambas no `.csproj` do `Testing` (a 7 também no `Directory.Packages.props`): correm uma depois da outra, ou a segunda resolve um conflito de uma linha.
- **Da 3 à 12, a ordem é obrigatória:** todas alteram o `SiGestaoJsonContext`, o `MapSiGestao`, o `AddSiGestao` e a base dos `Api.Tests`, e a 5 e a 8 o `UtilizadorStore`. As passkeys (5 e 6) vêm antes dos fornecedores porque não têm dependências novas e provam a regra «nunca a última» com uma forma de entrar real. A 12 fica no fim porque o Facebook tem regras próprias e pode ser adiado sem bloquear as outras.

Pacotes novos, todos MIT e com a versão em `Directory.Packages.props`: `Microsoft.IdentityModel.Protocols.OpenIdConnect` (fase 7 no `Testing`, fase 8 no `Api`), que traz o `Microsoft.IdentityModel.JsonWebTokens`, o `Microsoft.IdentityModel.Tokens`, o `Microsoft.IdentityModel.Protocols`, o `Microsoft.IdentityModel.Logging` e o `Microsoft.IdentityModel.Abstractions`. A especificação provou a 8.23.0; a fase 7 usa a versão estável mais recente da linha 8 e confirma a licença de cada pacote no nuspec. O `System.Formats.Cbor` (fase 4) e o `Microsoft.Extensions.Http` (fase 12) vêm no framework partilhado `Microsoft.AspNetCore.App`, sem pacote. Depois da fase 12, um pull request de documentação marca o sub-projecto como concluído no `ROADMAP.md`.

São doze pull requests. Se o responsável preferir menos, as fusões que não criam um pull request demasiado grande são a 4 com a 5, a 7 com a 8 e a 10 com a 11.

«Nos SGBD» quer dizer, como nos sub-projectos 3 e 3b, as `Theory` por SGBD em todas as linhas do CI. Nenhum teste chama um fornecedor real: o `EmissorOidcFalso` entra pelo `HttpMessageHandler` do `ConfigurationManager` e do cliente HTTP do Facebook.

### Fase 1 — `formas-entrada-modelo`

**Entrega:** a secção 5 da especificação no modelo, sem store.
- `ChaveAcesso : Entidade` e `LoginExterno : Entidade` em `Core/Identidade/`, com as colunas e os tamanhos da secção 5, validados no construtor (`Nome` obrigatório até 100; `Fornecedor` entre os quatro; `ChaveFornecedor` até 1024 bytes); `LoginExterno.Remover(momento)` e `Reactivar(utilizadorId, momento)`;
- no `SiGestaoDbContext`: `FK_ChaveAcesso_Utilizador` e `FK_LoginExterno_Utilizador` sem cascata; `IX_ChaveAcesso_CredencialId` e `IX_LoginExterno_Chave` únicos;
- procuras partilhadas no `Core` (`ProcurarPorCredencial`, `ProcurarPorChave`, esta incluindo as linhas removidas) que comparam também o `Length`;
- a migração `FormasEntrada` nos dois projectos de migrações.

**Ficheiros:**
- criar `src/Simansoft.SiGestao.Core/Identidade/ChaveAcesso.cs` e `LoginExterno.cs`; alterar `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`;
- criar a migração `FormasEntrada` nos dois projectos `Comunidade.Migrations.*`;
- testes: criar `Core.Tests/Identidade/ChaveAcessoTests.cs`, `LoginExternoTests.cs` e `FormasEntradaPersistenciaTests.cs`; alterar `Comunidade.Tests/ComandosTests.cs`.

**Testes:**
- unitários: validações dos construtores; remover e reactivar;
- integração, nos SGBD (`Core.Tests`): a linha `Core.Tests` da secção 9 sem a regra «nunca a última» (fase 3): índices únicos com os nomes da especificação, com 30 caracteres ou menos; `Contador` acima de `int.MaxValue`; duas chaves que só diferem no caso são logins distintos; uma chave de 255 caracteres grava-se inteira; a procura não encontra um valor que só difere em zeros à direita;
- integração, nos SGBD (`Comunidade.Tests`): `migrar` aplica a `FormasEntrada`; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações.

**Etapas condicionais:** revisão de dados, sim. Documentação: `convencoes.md` (colunas `byte[]` comparadas com o comprimento).

### Fase 2 — `sessao-recente`

**Entrega:**
- `OpcoesIdentidade` lê, à mão e sem binder, as chaves da secção 4 (`Passkeys:Dominio` e `Origens`; `Externos:Google:ClientIds`, `Microsoft:ClientId` e `Inquilinos`, `Apple:ClientIds`, `Facebook:AppId` e `AppSecret`), com valores inválidos a impedir o arranque, e diz que formas de entrar estão activas;
- `GET /v1/seguranca/autenticacao/metodos` (público, política `autenticacao`, dúvida 6): formas activas e client ID públicos; nunca o `AppSecret`;
- o metadado `.ExigeFormaEntrada(forma)`, que responde 404 sem configuração, para as fases seguintes;
- `momento_entrada` (UTC) acrescentado pelo ponto único a todos os tokens; `renovar` copia-o do token de renovação (dúvida 2);
- o metadado `.ExigeSessaoRecente()`: sem a afirmação ou com mais de 10 minutos, 403 com «Entre de novo para continuar.», documentado no OpenAPI.

**Ficheiros:** alterar `OpcoesIdentidade.cs`, `AutenticacaoEndpoints.cs` (`metodos`, `renovar`), `SiGestaoExtensions.cs`, `ExigenciasExtensions.cs`, `DocumentacaoOpenApi.cs`; criar a fábrica de principals (`UserClaimsPrincipalFactory<Utilizador>` derivada, registada à mão) e a exigência de sessão recente no `Api`; DTO e `SiGestaoJsonContext` no `Api.Contracts`; testes.

**Testes** (integração, nos SGBD, com `RelogioAjustavel`): `metodos` sem configuração só devolve a palavra-passe e, com configuração, os client ID e nunca o segredo; configuração inválida impede o arranque; um endpoint de prova com `.ExigeSessaoRecente()` passa aos 9 minutos e dá 403 aos 11; `renovar` não refresca o `momento_entrada`; um endpoint de prova com `.ExigeFormaEntrada` dá 404 sem configuração.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (sessão recente, 403, `metodos`), `criar-uma-distro.md` (as chaves da secção 4).

### Fase 3 — `formas-entrada`

**Entrega:** a secção 8 da especificação, para a palavra-passe e com a contagem completa.
- um `GestorFormasEntrada` estático no `Core`, dentro da transacção do chamador, como o `GestorAcessos`: bloqueia a linha do `Utilizador` com o `ExecuteUpdate` que soma 1 à `Versao`, recarrega o utilizador (dúvida 3) e conta a palavra-passe, as passkeys se estiverem activas e os logins não removidos de fornecedores activos; recusa retirar a última;
- `GET /v1/seguranca/eu/metodos`;
- `POST /v1/seguranca/eu/palavra-passe`: numa conta sem palavra-passe, define uma sem pedir a actual, com sessão recente; aviso «palavra-passe definida»;
- `DELETE /v1/seguranca/eu/palavra-passe`: pede a actual e sessão recente; 409 se for a última; aviso «palavra-passe retirada»;
- os modelos dos dois avisos.

**Ficheiros:** criar `src/Simansoft.SiGestao.Core/Identidade/GestorFormasEntrada.cs`; alterar `EuEndpoints.cs` e `ModelosEmail.cs`; DTO e `SiGestaoJsonContext`; testes no `Core.Tests` e no `Api.Tests`.

**Testes:**
- integração, nos SGBD (`Core.Tests`): a última forma de entrar não sai, também com duas remoções em simultâneo, cada uma no seu contexto; um login removido não conta; um login de um fornecedor desligado não conta;
- integração, nos SGBD (`Api.Tests`): definir e retirar a palavra-passe; retirar sem outra forma, 409; sem sessão recente, 403; palavra-passe actual errada, 400; os avisos chegam só a emails confirmados.

**Etapas condicionais:** revisão de dados, sim, pelo bloqueio. Documentação: `convencoes.md` (formas de entrar retiram-se pelo `GestorFormasEntrada`), `api.md` (formas de entrar).

### Fase 4 — `kit-passkeys`

**Entrega:** o `AutenticadorPasskeyFalso` da secção 9: credenciais ES256 com `ECDsa`, atestação `none` e asserções em CBOR com o `System.Formats.Cbor`, com contador configurável (para os testes de contador igual, menor e zero) e `BE`/`BS` configuráveis.

**Ficheiros:** criar `src/Simansoft.SiGestao.Testing/Passkeys/AutenticadorPasskeyFalso.cs`; alterar o `.csproj` do `Testing` (`FrameworkReference` a `Microsoft.AspNetCore.App`, dúvida 1); testes no `Testing.Tests`.

**Testes** (unitários, `Testing.Tests`): o `IPasskeyHandler<T>` do Identity aceita a atestação e a asserção produzidas, com a origem e o RP ID configurados; recusa uma assinatura alterada.

**Etapas condicionais:** revisão de dados, não. Documentação: `testes.md` (o autenticador falso).

### Fase 5 — `passkeys-registo`

**Entrega:**
- o `UtilizadorStore` implementa `IUserPasskeyStore<Utilizador>` sobre a `ChaveAcesso` (`SignCount` `uint` ↔ `Contador` `long`);
- `IdentityPasskeyOptions` pela secção 6 (verificação `required`, credencial residente `required`, atestação `none`, ES256 e RS256, 5 minutos, origem validada contra `Origens`), registadas com `.ExigeFormaEntrada(Passkeys)`;
- `RegistoUsoUnico`: singleton em memória com o resumo de cada estado e nonce usado até à validade, com descarte e tecto como o `ContadorReservas`; serve também a fase 8;
- `POST eu/passkeys/opcoes` e `POST eu/passkeys` (sessão recente; estado protegido com `ITimeLimitedDataProtector`, 5 minutos, ligado ao utilizador; 400, 409 pela credencial repetida e pelo limite de 20);
- `GET`, `PUT` e `DELETE eu/passkeys/{id}`; o `DELETE` pelo `GestorFormasEntrada`;
- avisos «chave de acesso registada» e «removida».

**Ficheiros:** alterar `UtilizadorStore.cs`, `SiGestaoExtensions.cs`, `ModelosEmail.cs`; criar `PasskeysEndpoints.cs` e `RegistoUsoUnico.cs` no `Api`; DTO e `SiGestaoJsonContext`; testes.

**Testes** (integração, nos SGBD, com o autenticador falso): registar; estado reutilizado, expirado ou de outro utilizador, 400; credencial repetida, 409; 21.ª passkey, 409; sem sessão recente, 403; renomear; apagar a última forma de entrar, 409; sem `Passkeys:Dominio`, 404; a chave pública não sai na listagem; os avisos; os logs não têm o estado.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (passkeys: registar e gerir), `criar-uma-distro.md` (RP ID e origens).

### Fase 6 — `passkeys-entrada`

**Entrega:** `POST autenticacao/passkey/opcoes` (`autenticacao`) e `POST autenticacao/passkey` (`autenticacao` e `falhas-entrada`, com a reserva antes de validar): `PerformAssertionAsync`, regra do contador da secção 6, actualização do `Contador` e da `UltimaUtilizacaoEm`, emissão pelo ponto único; qualquer falha 401 com a mesma mensagem e conta como falha; a palavra-passe temporária continua a aplicar-se; bloqueio da conta pela dúvida 4.

**Ficheiros:** alterar `PasskeysEndpoints.cs` (ou `AutenticacaoEndpoints.cs`, à escolha do plano da fase); testes no `Api.Tests` e no `Comunidade.Tests`.

**Testes** (integração, nos SGBD): entrar; estado reutilizado ou expirado; credencial desconhecida; contador que desce e contador igual (não zero) recusados; contador zero de passkey sincronizada entra; utilizador inactivo; as falhas contam na `falhas-entrada`; 11 pedidos de opções por minuto do mesmo IP passam; critério 4 de ponta a ponta (registar, retirar a palavra-passe, entrar só com a passkey, apagar a passkey dá 409).

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (entrar com passkey).

### Fase 7 — `kit-oidc`

**Entrega:** o `EmissorOidcFalso` da secção 9: chaves RSA, ID tokens com as afirmações pedidas (`nonce`, `email_verified`, `hd`, `xms_edov`, `tid`, `oid`), metadados e JWKS por um `HttpMessageHandler`, com emissores para Google, Apple, Microsoft (por inquilino) e Facebook Limited Login; o Graph do Facebook falso (`debug_token` e `/me`, com verificação do `appsecret_proof`). Acrescenta o `Microsoft.IdentityModel.Protocols.OpenIdConnect` ao `Directory.Packages.props`.

**Ficheiros:** criar `src/Simansoft.SiGestao.Testing/Externos/`; alterar o `.csproj` do `Testing` e o `Directory.Packages.props`; testes no `Testing.Tests`.

**Testes** (unitários, `Testing.Tests`): o `JsonWebTokenHandler` valida, com os metadados do emissor falso obtidos pelo `ConfigurationManager`, os tokens que ele emite; recusa um token assinado por outra chave; o Graph falso recusa um `appsecret_proof` errado.

**Etapas condicionais:** revisão de dados, não. Documentação: `testes.md` (o emissor falso).

### Fase 8 — `logins-externos`

**Entrega:**
- `POST autenticacao/externo/nonce` (`autenticacao`), 10 minutos, de uso único pelo `RegistoUsoUnico`;
- o validador de tokens OIDC (Google, Apple, Microsoft) da secção 7: `ConfigurationManager` por fornecedor, audiência entre os client ID, nonce ou o seu SHA-256 em hexadecimal; na Microsoft, emissor do `tid` e lista de inquilinos (dúvida 5); recusa chaves com U+0000; o `ChaveFornecedor` de cada fornecedor (Microsoft `{tid}:{oid}`);
- o `UtilizadorStore` implementa `IUserLoginStore<Utilizador>` (UTF-8, `RemovidoEm`, reactivação);
- `POST eu/logins-externos` (sessão recente): associa, 409 com par de outro utilizador, reactiva um par removido; `GET` sem removidos; `DELETE` pelo `GestorFormasEntrada`, preenche o `RemovidoEm`;
- avisos «forma de entrar associada» e «removida», com o fornecedor.

**Ficheiros:** criar no `Api` a pasta `Externos/` (validador, nonce) e `LoginsExternosEndpoints.cs`; alterar `UtilizadorStore.cs`, `SiGestaoExtensions.cs`, `ModelosEmail.cs` e o `.csproj` do `Api`; DTO e `SiGestaoJsonContext`; testes.

**Testes** (integração, nos SGBD, com o emissor falso): assinatura, emissor, audiência e validade; nonce em falta, reutilizado ou não emitido; SHA-256 do nonce; inquilino Microsoft fora da lista; login sem email associa-se e guarda `Email` nulo; par de outro utilizador, 409; par removido reactiva-se, também noutra conta; remover a última forma de entrar, 409; fornecedor sem configuração, 404; 11 nonces por minuto do mesmo IP passam; os logs não têm tokens nem nonces.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (nonce e associação manual), `criar-uma-distro.md` (configuração de Google, Apple e Microsoft, `xms_edov`).

### Fase 9 — `entrada-externa`

**Entrega:** `POST autenticacao/externo` (`autenticacao` e `falhas-entrada`, com a reserva antes de validar), casos 1, 2, 3 e 5 da secção 7: a procura própria pelo par, incluindo removidos; associação automática pela P6 (Google `@gmail.com` ou `hd`, Apple `email_verified`, Microsoft `xms_edov`), com o aviso; a mensagem do caso 5. O caso 4 responde como o 5 até à fase 10.

**Ficheiros:** alterar `AutenticacaoEndpoints.cs` (ou um ficheiro novo de entrada externa) e a pasta `Externos/`; testes no `Api.Tests` e no `Comunidade.Tests`.

**Testes** (integração, nos SGBD): login associado entra; utilizador inactivo, 401; associação automática só com email garantido e conta confirmada (conta por confirmar, 401); Google com `email_verified` noutro domínio sem `hd` não associa (401) e com `hd` igual associa; login removido não volta a associar-se (401); as falhas contam na `falhas-entrada`; critério 5 de ponta a ponta.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (entrar com um fornecedor).

### Fase 10 — `registo-externo`

**Entrega:** o caso 4 da secção 7: com o auto-registo ligado, 202 com o token de registo (Data Protection, 24 horas, com email, fornecedor, chave e nome); `registo/concluir` aceita-o em vez do do email, sem palavra-passe, cria o utilizador confirmado e o `LoginExterno` na mesma transacção e, se o par já existir (removido ou não), 409; a `registos-concluidos` aplica-se.

**Ficheiros:** alterar `RegistoEndpoints.cs` e a entrada externa; DTO e `SiGestaoJsonContext`; testes.

**Testes** (integração, nos SGBD): registo ligado (202 e conclusão sem palavra-passe, devolve tokens) e desligado (401); conclusão com um par entretanto associado, ou associado e removido, 409; um login removido não regista; o token de registo do email (3b) continua a exigir palavra-passe.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (registo com um fornecedor).

### Fase 11 — `convite-externo`

**Entrega:** o bloco `externo` no `POST convites/aceitar`, pela secção 7: conta nova sem palavra-passe e com o login; par de outro utilizador, 409; par removido reactiva-se para a conta nova; email com conta confirmada ignora o bloco e responde como no 3b, com a mensagem a sugerir a associação manual.

**Ficheiros:** alterar `ConvitesEndpoints.cs`; DTO e `SiGestaoJsonContext`; testes.

**Testes** (integração, nos SGBD): convite aceite com um fornecedor; com par removido, que passa para a conta nova; com par de outro utilizador, 409; email com conta confirmada não associa o login.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (aceitar com um fornecedor).

### Fase 12 — `facebook`

**Entrega:** o Facebook nos caminhos que o aceitam (associação manual, entrada com login já associado, convite): login clássico por `debug_token` (token da app, `issued_at` há menos de 10 minutos) e `/me` com `appsecret_proof`, por um cliente HTTP nomeado com a versão da Graph API fixada na configuração por omissão; Limited Login por OIDC, com o identificador pela dúvida 7. Nunca associa automaticamente nem regista. O `AppSecret` não aparece em logs nem em respostas.

**Ficheiros:** alterar a pasta `Externos/` e o `SiGestaoExtensions.cs`; testes.

**Testes** (integração, nos SGBD, com o Graph falso): token antigo, de outra app, sem `issued_at` ou com `id` diferente, 401; Facebook nunca regista nem associa sozinho, mesmo com email; associação manual e convite com Facebook; Limited Login com nonce; os logs não têm o token nem o segredo.

**Etapas condicionais:** revisão de dados, não. Documentação: `criar-uma-distro.md` (configuração do Facebook e o segredo fora da configuração versionada), `api.md`.

## Requisitos da especificação, por fase

| Requisito | Fase |
|---|---|
| P1, formas de entrar equivalentes | 3; recuperação já na `main` |
| P2, passkeys | 4, 5 e 6 |
| P3, troca de token com nonce | 8 |
| P4, validação OIDC | 7 e 8 |
| P5, Facebook | 12 |
| P6, associação automática | 9 |
| P7, registo | 10 |
| P8, associação manual | 8; Facebook na 12 |
| P9, sessão recente | 2; aplicada nas 3, 5 e 8 |
| P10, configuração | 2; cada fase liga a sua forma com `.ExigeFormaEntrada` |
| Secção 4: configuração | 2 |
| Secção 5: modelo e `byte[]` | 1 |
| Secção 5: store | 5 (passkeys) e 8 (logins) |
| Secção 5: estado de uso único | 5 (`RegistoUsoUnico`) e 8 (nonce) |
| Secção 6: passkeys | 5 e 6 |
| Secção 7: nonce e validação | 8; Facebook na 12 |
| Secção 7: entrar | 9 e 10 |
| Secção 7: associação manual | 8 |
| Secção 7: convite | 11 |
| Secção 8: formas de entrar | 3 |
| Secção 8: sessão recente | 2 |
| Secção 8: avisos | 3, 5 e 8 |
| Secção 9: migração `FormasEntrada` | 1 |
| Secção 9: kit de testes | 4 e 7 |
| Secção 9: `Core.Tests` | 1 e 3 |
| Secção 9: `Testing.Tests` | 4 e 7 |
| Secção 9: `Api.Tests` | 2, 3, 5, 6, 8 a 12 |
| Secção 9: `Comunidade.Tests` | 1 (migração); OpenAPI em cada fase com endpoints |
| Secção 10: guias | Documentador de cada fase; `ROADMAP.md` no fecho |
| Critérios 1, 8 e 10 | Todas; o `Microsoft.IdentityModel` nas 7 e 8 |
| Critério 2 | 1, 3, 5, 6, 8 a 12 |
| Critério 3 | 1 |
| Critério 4 | 6 |
| Critério 5 | 9 |
| Critério 6 | 5, 8 e 12 |
| Critério 7 | 7 |
| Critério 9 | ADR e glossário já na `main`; guias pelo documentador das fases |

## Dúvidas e contradições, decididas

O responsável aprovou as oito recomendações em 2026-12-18; valem como contrato para os planos das fases.

1. **`System.Formats.Cbor` não é «sem dependências».** A especificação diz que o autenticador falso usa o `System.Formats.Cbor` do .NET, sem dependências novas. Ele vem no framework partilhado `Microsoft.AspNetCore.App` (confirmado no SDK 11.0.1), não no `Microsoft.NETCore.App`, e o `Testing` hoje é uma biblioteca `Microsoft.NET.Sdk` sem referência ao ASP.NET Core. **Recomendação:** o `Testing` passa a ter `<FrameworkReference Include="Microsoft.AspNetCore.App" />`; nenhum pacote novo. Alternativa: o pacote NuGet `System.Formats.Cbor` (MIT).
2. **`momento_entrada` e tokens anteriores.** Os tokens emitidos antes do 3c não têm a afirmação, e o `renovar` reconstrói o principal com o `CreateUserPrincipalAsync`. **Recomendação:** uma fábrica de principals derivada que acrescenta o momento actual; o `renovar` substitui-o pelo do token de renovação; sem a afirmação, a sessão não é recente (403, e a pessoa entra de novo). Nenhuma migração de tokens.
3. **Bloqueio por `Versao` e o `UserManager`.** O `ExecuteUpdate` que soma 1 à `Versao` deixa desactualizada a instância do `Utilizador` que o `UserManager` carregou; o `RemovePasswordAsync` a seguir daria sempre conflito de concorrência. **Recomendação:** o `GestorFormasEntrada` bloqueia primeiro e só depois carrega (ou recarrega) o utilizador, na mesma transacção; o `guardiao-dados` verifica-o na fase 3.
4. **Conta bloqueada por falhas de palavra-passe e as outras formas de entrar.** A especificação não diz se o bloqueio do Identity (5 falhas, 15 minutos) impede entrar com passkey ou com um fornecedor. **Recomendação:** não impede: o bloqueio protege a palavra-passe contra adivinhação, e uma asserção ou um token assinado não se adivinham; bloquear daria a um atacante maneira de impedir a vítima de entrar. As falhas destes caminhos contam na `falhas-entrada` por IP, não no bloqueio da conta. Alternativa: aplicar o bloqueio em todas as formas, como o `PreSignInCheck` do `SignInManager`.
5. **Emissor da Microsoft com vários inquilinos.** Os metadados `common` dão o emissor com `{tenantid}`, e o validador da Microsoft para isso (`AadIssuerValidator`) está no pacote `Microsoft.IdentityModel.Validators`, que não está na evidência. **Recomendação:** um validador de emissor próprio, de poucas linhas, que exige `iss` igual a `https://login.microsoftonline.com/{tid}/v2.0` com o `tid` do token, e só então aplica a lista de inquilinos; sem pacote novo.
6. **Política do `GET autenticacao/metodos`.** A especificação diz que é público, mas não a política. **Recomendação:** `autenticacao` (60 por minuto), pela mesma razão do nonce: o cliente chama-o no arranque, e escritórios partilham o IP.
7. **Facebook Limited Login e login clássico.** O risco da secção 12 manda confirmar na implementação se o `sub` do Limited Login é o `id` do login clássico, e isso não se prova com o Graph falso. **Recomendação:** a fase 12 confirma na documentação da Meta antes de escrever código; se não houver garantia escrita, guarda-os como fornecedores distintos (`Facebook` e `FacebookLimitado`), o que só acrescenta um valor ao `Fornecedor`. Se a confirmação mudar o modelo, a fase volta ao responsável.
8. **Endpoints de passkeys com a palavra-passe temporária.** O grupo `eu` aceita hoje a palavra-passe temporária. **Recomendação:** os endpoints novos de `eu` (passkeys, logins, `metodos`, retirar a palavra-passe) exigem a palavra-passe já mudada, com a excepção de `POST eu/palavra-passe`; quem entra com palavra-passe temporária não acrescenta formas de entrar antes de a mudar.

## Interpretações

Aprovadas com o plano, em 2026-12-18.

1. **Pasta e namespace:** `ChaveAcesso`, `LoginExterno` e `GestorFormasEntrada` em `Core/Identidade/`; a validação de tokens em `Api/Externos/`, porque depende do ASP.NET Core e do `Microsoft.IdentityModel`, e o `Core` não.
2. **Modelos de email:** cada fase cria os modelos dos avisos que envia, como no 3b.
3. **`RegistoUsoUnico` único:** um só registo para estados de passkey e nonces, com prefixo por tipo na chave; criado na fase 5 e reutilizado na 8.
4. **A procura pelo par na entrada** (caso 2) usa a procura do `Core` da fase 1, não o `FindByLoginAsync`, como a secção 5 pede.
5. **Estados que a especificação não lista** seguem a tabela da secção 7 da especificação da identidade, e o plano de cada fase diz qual.

## Riscos

- **AOT fora da evidência:** a especificação provou o `IPasskeyHandler` e o `ConfigurationManager` com o `JsonWebTokenHandler` numa biblioteca. Não provou a fábrica de principals derivada, o cliente HTTP do Facebook com JSON por source generator, nem o validador de emissor próprio. Com um aviso `IL2xxx` ou `IL3xxx`, a fase pára e volta ao responsável, sem supressões.
- **Versão do `Microsoft.IdentityModel`:** a evidência é da 8.23.0 para `net10.0`; o projecto está em .NET 11. Se a versão mais recente der avisos de AOT ou não tiver alvo compatível, a fase 7 fixa a 8.23.0 e diz porquê.
- **Tempo do CI:** as fases 5, 6 e 8 a 12 trazem muitos casos por SGBD. Se uma fase fizer o CI passar de forma notória o tempo actual, o plano dessa fase diz como partilhar bases.
- **Tamanho:** as fases 5 e 8 são as maiores. Se o plano de uma delas não couber num `/fluxo`, divide-se antes de começar (na 8, a validação e o nonce de um lado, o store e os endpoints do outro) e o responsável é avisado.
- **API pública:** o `EmissorOidcFalso` e o `AutenticadorPasskeyFalso` entram no pacote `Testing`, e as distros vão usá-los; mudanças depois do 3c entram no `CHANGELOG.md`.
- **Segredos:** o `AppSecret` e os tokens dos fornecedores não aparecem em logs nem em respostas; os testes de logs das fases 5, 8 e 12 provam-no (critério 6).

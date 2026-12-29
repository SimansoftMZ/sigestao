# siGestão — Passkeys e fornecedores externos (Fase 1, sub-projecto 3c): desenho

- **Estado:** aprovada pelo responsável em 2026-11-30
- **Data:** 2026-11-30
- **Âmbito:** sub-projecto 3c da Fase 1, previsto na secção 11 da [especificação da identidade e acessos](2026-11-30-identidade-design.md), no repositório `sigestao`
- **Depende de:** sub-projectos 3, «Identidade e acessos», e 3b, «Auto-registo»

## 1. Objectivo

Deixar entrar no siGestão sem palavra-passe: com uma chave de acesso (passkey) ou com uma conta Microsoft/Entra, Google, Apple ou Facebook. Estas formas de entrar valem tanto como a palavra-passe, e uma conta pode ficar sem palavra-passe, desde que nunca fique sem nenhuma forma de entrar.

## 2. Âmbito

### Dentro

- Passkeys: registar, entrar, listar, renomear, apagar.
- Fornecedores Microsoft/Entra, Google, Apple e Facebook, por troca de token com nonce emitido pelo servidor.
- Associação automática (email garantido pelo fornecedor e conta com o email confirmado) e associação manual.
- Registo (3b) e aceitação de convite (3b) com um fornecedor em vez de palavra-passe.
- Formas de entrar: listar, definir e retirar a palavra-passe, nunca retirar a última.
- Sessão recente para as operações que acrescentam ou retiram formas de entrar.
- Avisos de segurança novos.
- Emissor OIDC falso e autenticador de passkeys de software no kit de testes.
- Migração `FormasEntrada`, ADR 0023, glossário e `ROADMAP.md`.

### Fora

- 2FA, e passkeys como segundo factor.
- Outros fornecedores (GitHub, LinkedIn, OIDC genérico).
- Verificação da atestação do dispositivo: aceita-se a atestação `none`.
- Gestão das passkeys e dos logins externos de outros utilizadores pelo IT ou pelo administrador da instalação. A redefinição de palavra-passe do sub-projecto 3 chega para recuperar uma conta.
- Ficheiros de associação de apps (`assetlinks.json`, domínios associados da Apple): são da distro e do cliente (Fase 3).

## 3. Decisões

| ID | Tema | Decisão | ADR |
|---|---|---|---|
| P1 | Formas de entrar | Palavra-passe, passkeys e logins externos valem o mesmo. Uma conta pode ficar sem palavra-passe, mas nunca sem nenhuma forma de entrar. A recuperação por email (3b) e a redefinição pelo IT (3) devolvem sempre uma palavra-passe. | 0023 |
| P2 | Passkeys | `IPasskeyHandler` do Identity, com o estado do desafio protegido e devolvido ao cliente, de uso único. Verificação do utilizador exigida, credencial residente, atestação `none`, ES256 e RS256, 5 minutos, no máximo 20 por utilizador. | 0023 |
| P3 | Troca de token | A app faz o login no fornecedor e envia o token à API, com um nonce que a API emitiu (10 minutos, uso único). | 0023 |
| P4 | Validação OIDC | `Microsoft.IdentityModel` (metadados e chaves em cache, assinatura, emissor, audiência, validade, nonce). A Microsoft aceita qualquer inquilino, salvo lista configurada. | 0023 |
| P5 | Facebook | Login clássico validado no Facebook (`debug_token`, emitido há menos de 10 minutos, `/me` com `appsecret_proof`); Limited Login (iOS) por OIDC com nonce. Nunca associa automaticamente nem cria conta. | 0023 |
| P6 | Associação automática | Só quando o fornecedor garante o email e a conta com esse email tem o email confirmado. O fornecedor garante o email: Google com `email_verified` e um endereço `@gmail.com`, ou com a afirmação `hd` (Workspace) igual ao domínio do email; Apple com `email_verified`; Microsoft com `xms_edov`. Um login que o utilizador removeu nunca volta a associar-se automaticamente. | 0019 e 0023 |
| P7 | Registo | Sem conta e com o auto-registo ligado, entrar com um fornecedor que garante o email devolve um token de registo, que o `registo/concluir` do 3b aceita sem palavra-passe. | 0023 |
| P8 | Associação manual | Autenticada e com sessão recente; único caminho, numa conta existente, para o Facebook, para a Microsoft sem `xms_edov` e para o Google sem `@gmail.com` nem `hd`, e para voltar a ligar um login removido a uma conta existente (um convite liga-o a uma conta nova). | 0023 |
| P9 | Sessão recente | Acrescentar ou retirar formas de entrar exige ter entrado há menos de 10 minutos; renovar a sessão não conta como entrar. | 0023 |
| P10 | Configuração | Cada forma de entrar só fica activa se estiver configurada; o cliente pergunta quais estão activas. | 0023 |

## 4. Configuração

| Chave | Efeito |
|---|---|
| `Identidade:Passkeys:Dominio` | Domínio do serviço (RP ID do WebAuthn, por exemplo `exemplo.co.mz`). Liga as passkeys |
| `Identidade:Passkeys:Origens` | Origens aceites: páginas web (`https://app.exemplo.co.mz`) e apps Android (`android:apk-key-hash:…`) |
| `Identidade:Externos:Google:ClientIds` | Client ID aceites como audiência (web, Android, iOS). Liga o Google |
| `Identidade:Externos:Microsoft:ClientId` | Client ID do registo da app no Entra. Liga a Microsoft |
| `Identidade:Externos:Microsoft:Inquilinos` | Inquilinos aceites. Vazia ou ausente: qualquer inquilino, incluindo as contas pessoais |
| `Identidade:Externos:Apple:ClientIds` | Bundle ID e Services ID aceites como audiência. Liga a Apple |
| `Identidade:Externos:Facebook:AppId`, `…:AppSecret` | Liga o Facebook. O segredo nunca fica em configuração versionada |

- Uma forma de entrar que não está configurada faz os seus endpoints responderem 404. A palavra-passe está sempre activa.
- `GET /v1/seguranca/autenticacao/metodos` (público) devolve as formas de entrar activas e, para cada fornecedor, os client ID públicos que o cliente precisa.

## 5. Modelo de dados

### `ChaveAcesso : Entidade`

Tabela `ChaveAcesso`. Uma passkey de um utilizador; não é entidade de empresa.

| Coluna | Tipo | Regra |
|---|---|---|
| `UtilizadorId` | `Guid` | Chave estrangeira `FK_ChaveAcesso_Utilizador`, sem cascata |
| `CredencialId` | `byte[]` (até 1024) | Índice único `IX_ChaveAcesso_CredencialId` |
| `ChavePublica` | `byte[]` | Sem tamanho máximo; não entra em índice |
| `Contador` | `long` | Contador de assinaturas do autenticador. `long` porque o `uint` não é portável entre provedores |
| `Transportes` | `string(200)` | Lista separada por vírgulas (`internal`, `hybrid`, `usb`, …) |
| `Aaguid` | `byte[]` (16) | Modelo do autenticador |
| `ElegivelCopia`, `ComCopia` | `bool` | Se a passkey pode ser, e está, sincronizada |
| `ObjectoAtestacao`, `ClientDataJson` | `byte[]` | Sem tamanho máximo; não entram em índice |
| `Nome` | `string(100)` | Dado pelo utilizador |
| `CriadaEm`, `UltimaUtilizacaoEm` | `DateTime`, `DateTime?` | UTC |

### `LoginExterno : Entidade`

Tabela `LoginExterno`.

| Coluna | Tipo | Regra |
|---|---|---|
| `UtilizadorId` | `Guid` | Chave estrangeira `FK_LoginExterno_Utilizador`, sem cascata |
| `Fornecedor` | `string(20)` | `Microsoft`, `Google`, `Apple` ou `Facebook` |
| `ChaveFornecedor` | `byte[]` (até 1024) | O identificador no fornecedor, em UTF-8: Google e Apple, o `sub` (no Google, até 255 caracteres); Microsoft, `{tid}:{oid}`, como a Microsoft recomenda; Facebook, o `id` com âmbito da app. Em bytes porque o identificador distingue maiúsculas de minúsculas e uma coluna de texto compara conforme a collation, que no SQL Server é por omissão insensível ao caso; os bytes comparam-se da mesma forma nos dois SGBD, nas consultas e no índice |
| `Email` | `string(256)`, nulo | O email que o fornecedor indicou ao associar, se indicou; só para mostrar. Pode faltar (por exemplo, um token Microsoft sem `email` ou uma conta Facebook criada com o número de telefone): a identidade é a chave do fornecedor |
| `CriadoEm`, `UltimaUtilizacaoEm` | `DateTime`, `DateTime?` | UTC |
| `RemovidoEm` | `DateTime?` | UTC. Preenchido quando o utilizador remove o login: a linha fica, para o par não voltar a associar-se automaticamente (secção 7). As listagens, a contagem das formas de entrar e o `FindByLoginAsync` do store ignoram as linhas removidas. A entrada pelo fornecedor não usa o `FindByLoginAsync`: procura o par com uma consulta própria, que inclui as linhas removidas, e um par removido pára no caso 2 da secção 7 |

- Índice único `(Fornecedor, ChaveFornecedor)`: `IX_LoginExterno_Chave`. O nome por omissão teria 43 caracteres (ADR 0004). O índice inclui as linhas removidas, porque um índice filtrado não é portável (ADR 0004).
- Um utilizador pode ter vários logins externos, de fornecedores diferentes ou do mesmo.
- O `UtilizadorStore` (sub-projecto 3) passa a implementar `IUserPasskeyStore<Utilizador>` e `IUserLoginStore<Utilizador>` sobre estas tabelas. No `IUserLoginStore`, a chave do fornecedor converte-se de e para UTF-8, remover preenche o `RemovidoEm` e associar um par removido reactiva a sua linha, salvo com `PodeReactivar = false`, que só a entrada externa indica. Só a associação manual e a aceitação de um convite chegam a esse caminho com um par removido; a associação automática e o registo nunca, porque a entrada pára antes, no caso 2. Se o par for removido entre a leitura do caso 2 e a gravação, a entrada responde 409 e a linha fica removida.

### Comparação de colunas `byte[]`

- O SQL Server ignora os bytes zero à direita ao comparar `varbinary` (`0x01 = 0x0100`); o PostgreSQL não.
- Por isso, as procuras por `CredencialId` e por `ChaveFornecedor` comparam também o comprimento (`Length` no LINQ, que os dois provedores traduzem). Nunca devolvem a credencial ou o login de outra pessoa.
- O índice único pode tratar como iguais dois valores que só diferem em zeros à direita:
  - na `ChaveFornecedor` não acontece, porque o UTF-8 de um identificador só tem bytes zero se o identificador tiver o carácter U+0000, e a validação recusa-o;
  - no `CredencialId`, que o autenticador gera ao acaso, é improvável e dá 409 ao registar, nunca acesso a outra conta.

### Estado de uso único

- O nonce dos fornecedores (10 minutos) e o estado do desafio das passkeys (5 minutos) protegem-se com a Data Protection (`ITimeLimitedDataProtector`) e vão para o cliente, que os devolve.
- Um registo em memória (`RegistoUsoUnico`) guarda o resumo de cada nonce e de cada estado usados até à sua validade; uma segunda utilização é recusada.

## 6. Passkeys

**Opções do handler:** verificação do utilizador `required`; credencial residente `required`, para entrar sem escrever o email; atestação `none`; algoritmos ES256 e RS256; 5 minutos. A origem valida-se contra `Identidade:Passkeys:Origens`. Usa-se o `IPasskeyHandler<Utilizador>` do Identity, porque devolve o estado do desafio como texto; os métodos do `SignInManager` guardam-no num cookie e não servem para a API.

**Registar** (autenticado, com sessão recente):

1. `POST /v1/seguranca/eu/passkeys/opcoes` devolve as opções de criação (JSON do WebAuthn) e o `estado` protegido.
2. `POST /v1/seguranca/eu/passkeys` recebe a credencial, o `estado` e um nome.
   - Valida com `PerformAttestationAsync` e grava a `ChaveAcesso`.
   - Estado usado, expirado ou de outro utilizador: 400. Credencial já registada: 409. Mais de 20 passkeys: 409.
   - Envia o aviso «chave de acesso registada».

**Entrar** (anónimo; políticas `autenticacao` e `falhas-entrada` do 3b, com a reserva antes de validar):

1. `POST /v1/seguranca/autenticacao/passkey/opcoes` (política `autenticacao`) devolve as opções de pedido, sem utilizador, e o `estado`.
2. `POST /v1/seguranca/autenticacao/passkey` recebe a credencial e o `estado`.
   - Valida com `PerformAssertionAsync`, que encontra o utilizador pela credencial.
   - Um contador que não sobe (igual ou menor que o guardado), quando o novo ou o guardado não é zero, recusa a entrada (possível credencial clonada; WebAuthn, §7.2).
   - Actualiza o `Contador` e a `UltimaUtilizacaoEm` e emite os tokens pelo ponto único.
   - Qualquer falha (estado usado ou expirado, credencial desconhecida, assinatura inválida, utilizador inactivo) responde 401 com a mesma mensagem e conta como falha de entrada.
   - A palavra-passe temporária do sub-projecto 3 continua a aplicar-se depois de entrar.

**Gerir** (autenticado):

- `GET /v1/seguranca/eu/passkeys`: `Id`, nome, criação, última utilização. A chave pública não sai da base.
- `PUT /v1/seguranca/eu/passkeys/{id}`: renomeia.
- `DELETE /v1/seguranca/eu/passkeys/{id}`: exige sessão recente; a última forma de entrar dá 409 (secção 8); envia o aviso «chave de acesso removida».

**Clientes:** na web, o RP ID é `Identidade:Passkeys:Dominio`; no Android, a app declara-se em `Origens` e no `assetlinks.json` do domínio; no iOS, pelo domínio associado.

## 7. Fornecedores externos

### Nonce

`POST /v1/seguranca/autenticacao/externo/nonce` (anónimo, política `autenticacao`) devolve um nonce válido 10 minutos.

**Políticas dos passos de entrada:** o nonce e as opções de passkey são o primeiro passo de cada entrada, por isso ficam na política `autenticacao` do 3b (60 por minuto por IP), como `entrar` e `renovar`, e não na `publico` (10 por minuto), que travaria os escritórios atrás do mesmo IP. A protecção contra abusos fica no passo seguinte, com a reserva da `falhas-entrada`. A app passa-o ao fornecedor. O token tem de trazer esse nonce ou o seu SHA-256 em hexadecimal (o que a Apple recomenda nas apps nativas).

### Entrar

`POST /v1/seguranca/autenticacao/externo` recebe o fornecedor, o token, o nonce e, opcionalmente, o nome (a Apple só o dá no primeiro login). Políticas `autenticacao` e `falhas-entrada`, com a reserva antes de validar.

1. **Validar o token.** Uma falha responde 401 e conta como falha de entrada.

| Fornecedor | Validação |
|---|---|
| Google, Apple, Microsoft | OIDC com `Microsoft.IdentityModel`: metadados e chaves do fornecedor em cache (`ConfigurationManager`, que os refresca quando aparece uma chave nova); assinatura; emissor; audiência entre os client ID configurados; validade; nonce emitido e por usar. Na Microsoft, o emissor é o do inquilino (`tid`), e o `tid` tem de estar na lista de inquilinos, ou a lista está vazia |
| Facebook clássico (Android e web) | `debug_token` com o token da app (`AppId|AppSecret`): app certa, token válido, `issued_at` há menos de 10 minutos (sem `issued_at`, recusa). Depois `/me?fields=id,name,email` com `appsecret_proof`; o `id` tem de ser o do `debug_token`. O nonce não se aplica a este caminho |
| Facebook Limited Login (iOS) | OIDC, com nonce, como os outros |

2. **Login já associado** (pelo par fornecedor e chave): emite os tokens pelo ponto único. Utilizador inactivo: 401. Se o utilizador removeu esse login (`RemovidoEm` preenchido), responde como no caso 5, sem associação automática nem registo: remover um login diz que essa conta externa já não deve entrar (por exemplo, por estar comprometida), e só a associação manual, ou um convite numa conta nova, a volta a ligar.
3. **Associação automática** (P6): o fornecedor garante o email e há um utilizador com esse email e `EmailConfirmado`. No Google, só garante o email com `email_verified` e um endereço `@gmail.com`, ou com `hd` igual ao domínio do email: segundo a documentação do Google, nos outros endereços o `email_verified` pode manter-se depois de o endereço mudar de dono, e o antigo titular entraria na conta do novo. Um token do Google sem estas condições segue para o caso 5, e a pessoa associa o Google manualmente. Cria o `LoginExterno`, envia o aviso «forma de entrar associada» e emite os tokens. O Facebook nunca chega aqui.
4. **Registo** (P7): o fornecedor garante o email, nenhum utilizador o tem e o auto-registo do 3b está ligado. Responde 202 com um token de registo (Data Protection, 24 horas, com o email, o fornecedor, a chave e o nome). `POST /v1/seguranca/registo/concluir` aceita esse token em vez do do email, sem palavra-passe, e cria o utilizador (`EmailConfirmado = true`, sem palavra-passe), o `LoginExterno`, a empresa e o acesso, como no 3b. Na mesma transacção, a conclusão volta a procurar o par, incluindo as linhas removidas: se já existir, porque nas 24 horas do token foi associado a outra conta (e talvez removido), responde 409. A conclusão só insere uma linha nova e nunca reactiva uma removida. A política `registos-concluidos` do 3b aplica-se. O Facebook nunca chega aqui.
5. **Os outros casos** respondem 401: «Esta conta externa não está associada. Entre de outra forma e associe-a, ou registe-se.» A mensagem não diz se o email existe.

### Associar manualmente

- `POST /v1/seguranca/eu/logins-externos` (autenticado, com sessão recente) recebe o fornecedor, o token e o nonce, valida como acima e associa o login ao utilizador actual. É o único caminho, numa conta existente, para o Facebook, para a Microsoft sem `xms_edov` e para o Google sem `@gmail.com` nem `hd`, e para voltar a ligar um login removido. Par já associado a outro utilizador: 409. Par removido, deste ou de outro utilizador: a sua linha reactiva-se para o utilizador actual. Envia o aviso «forma de entrar associada».
- `GET /v1/seguranca/eu/logins-externos`: `Id`, fornecedor, email, associação e última utilização. Sem linhas removidas.
- `DELETE /v1/seguranca/eu/logins-externos/{id}`: exige sessão recente; a última forma de entrar dá 409; preenche o `RemovidoEm` em vez de apagar a linha; envia o aviso «forma de entrar removida».

### Aceitar um convite com um fornecedor

`POST /v1/seguranca/convites/aceitar` (3b) aceita, em vez da palavra-passe, o bloco `externo` (fornecedor, token, nonce). A conta nasce com esse login externo e sem palavra-passe; o email do convite fica confirmado, porque o link o prova. Aceita-se qualquer fornecedor, incluindo o Facebook, porque aqui a prova do email é o link e não o fornecedor. O par fornecedor e chave já associado a outro utilizador dá 409; um par removido reactiva-se para a conta nova, como na associação manual.

Se o email do convite já tiver uma conta com o email confirmado (o 3b dá-lhe o acesso e responde 200 sem tokens), o bloco `externo` ignora-se: não se associa nenhum login a essa conta, porque juntar uma forma de entrar a uma conta existente exige a associação manual, com sessão recente. A resposta diz que entre com a conta que já tem e, se quiser, associe lá o fornecedor.

## 8. Formas de entrar e sessão recente

### Formas de entrar

- `GET /v1/seguranca/eu/metodos`: se tem palavra-passe, as passkeys e os logins externos, com os campos das suas listagens.
- `POST /v1/seguranca/eu/palavra-passe` (sub-projecto 3): muda a palavra-passe, pedindo a actual. Numa conta sem palavra-passe, define uma, sem pedir a actual, mas com sessão recente. Envia o aviso «palavra-passe definida».
- `DELETE /v1/seguranca/eu/palavra-passe`: retira a palavra-passe; pede a actual e sessão recente; envia o aviso «palavra-passe retirada».
- **Nunca a última:** retirar a palavra-passe, apagar uma passkey ou remover um login externo dá 409 se não sobrar nenhuma forma de entrar activa. Contam a palavra-passe, as passkeys se estiverem configuradas e os logins externos não removidos de fornecedores configurados; um login de um fornecedor que a instalação desligou não conta, porque os seus endpoints respondem 404. Antes de contar, a operação bloqueia a linha do `Utilizador` com um `ExecuteUpdate` que soma 1 à `Versao`, na mesma transacção, para dois pedidos em simultâneo não retirarem as duas últimas formas de entrar.
- **Recuperação:** a recuperação por email (3b) e a redefinição pelo IT ou pelo administrador da instalação (sub-projecto 3) definem sempre uma palavra-passe, por isso devolvem uma forma de entrar a quem perdeu as outras.

### Sessão recente (P9)

- Exigem sessão recente: registar ou apagar uma passkey, associar ou remover um login externo, definir ou retirar a palavra-passe.
- O ponto único de emissão (sub-projecto 3) acrescenta aos tokens a afirmação `momento_entrada` (UTC). `renovar` copia-a sem a mudar, porque renovar não é voltar a entrar.
- Uma entrada com mais de 10 minutos responde 403, e a mensagem pede para entrar de novo.
- Motivo: com uma sessão roubada, um atacante podia acrescentar a sua passkey ou o seu login externo e ficar com acesso permanente à conta.

### Avisos de segurança (3b)

Novos, só para emails confirmados: chave de acesso registada ou removida; forma de entrar associada ou removida (com o fornecedor); palavra-passe definida ou retirada.

## 9. Distro, testes e kit de testes

### Distro Comunidade

- Migração `FormasEntrada`, em cada provedor: tabelas `ChaveAcesso` e `LoginExterno`.
- O guia de distros explica a configuração de cada fornecedor, a afirmação opcional `xms_edov` no registo da app no Entra e os ficheiros de associação das apps.

### Kit de testes (`Simansoft.SiGestao.Testing`)

- **`EmissorOidcFalso`:** gera chaves RSA, emite ID tokens com as afirmações pedidas (incluindo `nonce`, `email_verified`, `xms_edov`, `tid`) e serve metadados e JWKS por um `HttpMessageHandler` que se injecta no `ConfigurationManager`. Também simula o Graph do Facebook (`debug_token` e `/me`).
- **`AutenticadorPasskeyFalso`:** cria credenciais ES256 com `ECDsa` e produz atestações `none` e asserções, em CBOR com o `System.Formats.Cbor` do .NET. Sem dependências novas.
- Servem às distros para os seus próprios testes.

### Testes

| Projecto | Tipo | O que prova |
|---|---|---|
| `Core.Tests` | Integração, nos dois SGBD | Índices únicos de `ChaveAcesso` e `LoginExterno`; `Contador` acima de `int`; a última forma de entrar não sai, também com duas remoções em simultâneo; um login removido não conta como forma de entrar; duas chaves de fornecedor que só diferem em maiúsculas e minúsculas são logins distintos; uma chave de 255 caracteres grava-se inteira; a procura por `CredencialId` e por `ChaveFornecedor` não encontra um valor que só difere em zeros à direita |
| `Testing.Tests` | Unitários | O emissor falso produz tokens que o `JsonWebTokenHandler` valida com os seus metadados; o autenticador falso produz atestações e asserções que o `IPasskeyHandler` aceita |
| `Api.Tests` | Integração, nos dois SGBD, sem chamadas a fornecedores reais | **Passkeys:** registar; entrar; estado reutilizado, expirado ou de outro utilizador; contador que desce e contador igual ao guardado (não sendo zero) são recusados, contador zero de uma passkey sincronizada entra; utilizador inactivo; limite de 20; credencial repetida; 11 pedidos de opções por minuto do mesmo IP passam. **Fornecedores:** assinatura, emissor, audiência e validade; nonce em falta, reutilizado ou não emitido; SHA-256 do nonce; inquilino Microsoft fora da lista; Facebook com token antigo, de outra app ou com `id` diferente; associação automática só com email garantido e conta confirmada (com conta por confirmar, 401); Google com `email_verified` num endereço que não é `@gmail.com` e sem `hd` não associa nem regista (401), com `hd` igual ao domínio associa; login externo sem email associa-se manualmente e guarda `Email` nulo; um login removido não volta a associar-se automaticamente nem regista (401) e volta pela associação manual, também noutra conta; registo com o auto-registo ligado (202 e conclusão sem palavra-passe) e desligado (401); conclusão com um token de registo cujo par foi entretanto associado, ou associado e removido (409); Facebook nunca regista nem associa sozinho; associação manual e par de outro utilizador (409); convite aceite com um fornecedor, também com um par removido, que passa para a conta nova; convite com o bloco `externo` para um email que já tem conta confirmada não associa o login; 11 nonces por minuto do mesmo IP passam. **Formas de entrar:** a última não sai; um login de um fornecedor desligado não conta (retirar a palavra-passe a quem só tem esse login dá 409); definir e retirar a palavra-passe; sessão recente (403 depois de 10 minutos; `renovar` não a refresca); os avisos de segurança; as falhas de entrada contam nos três caminhos; fornecedor ou passkeys sem configuração (404) |
| `Comunidade.Tests` | Integração, nos dois SGBD | A migração `FormasEntrada` aplica-se; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações; o OpenAPI tem os endpoints novos documentados |

## 10. Documentação

**Neste pull request:** esta especificação; ADR 0023 (passkeys e fornecedores externos); glossário com os termos novos; `ROADMAP.md`.

**Na implementação** (etapa do `documentador`):

- `docs/guias/api.md`: passkeys, fornecedores externos, nonce, formas de entrar e sessão recente;
- `docs/guias/criar-uma-distro.md`: configuração de cada fornecedor, `xms_edov`, origens das passkeys e ficheiros de associação das apps;
- `docs/guias/testes.md`: o emissor OIDC falso e o autenticador de passkeys falso.

## 11. Critérios de aceitação

1. `dotnet build` passa com avisos como erros, sem supressões de avisos `IL2xxx` ou `IL3xxx`, com o `Microsoft.IdentityModel.Protocols.OpenIdConnect` no projecto `Api`.
2. Existem testes, verdes nos dois SGBD, para cada linha de `Api.Tests` e de `Core.Tests` da secção 9.
3. A migração `FormasEntrada` aplica-se em PostgreSQL 19 e em SQL Server 2025; `HasPendingModelChanges()` é falso e o `VerificadorModelo` não encontra violações.
4. Com o autenticador falso, um utilizador regista uma passkey, retira a palavra-passe e volta a entrar só com a passkey; tentar apagar a passkey a seguir dá 409.
5. Com o emissor falso, um ID token do Google com `email_verified` e um endereço `@gmail.com` igual ao email confirmado de uma conta existente associa-se e entra; o mesmo token, reenviado, é recusado pelo nonce; o mesmo cenário com um endereço de outro domínio e sem `hd` não associa.
6. Nenhum teste chama um fornecedor real; nenhum token, nonce, estado ou segredo aparece nos logs capturados; o `AppSecret` não está em nenhum ficheiro versionado.
7. A dependência nova (`Microsoft.IdentityModel.Protocols.OpenIdConnect` e as suas dependências) tem licença MIT e está em `Directory.Packages.props`.
8. `dotnet format --verify-no-changes` passa.
9. O ADR 0023 está aceite; o glossário tem os termos novos; os guias da secção 10 estão actualizados.
10. Nenhuma definição do repositório no GitHub foi alterada e nenhum pacote foi publicado.

## 12. Riscos

| Risco | Mitigação |
|---|---|
| O registo de uso único fica em memória: com várias instâncias, um nonce ou um estado de passkey podia servir duas vezes, uma em cada instância, dentro da validade | A validade é curta (10 e 5 minutos) e o atacante precisava do token ou da asserção em claro; partilhar o registo fica para quando houver várias instâncias |
| Sem Internet, os fornecedores externos não validam tokens (metadados, chaves, Graph do Facebook) | Ficam indisponíveis nessa instalação; a palavra-passe e as passkeys continuam a funcionar |
| A afirmação `xms_edov` tem de ser configurada no registo da app no Entra | Sem ela, a Microsoft só se associa manualmente; o guia de distros explica a configuração |
| O `sub` do Facebook Limited Login pode não ser igual ao `id` do login clássico | Confirma-se na implementação; se não for, guardam-se como fornecedores distintos (`Facebook` e `FacebookLimitado`) |
| O Facebook muda a Graph API ou a validade dos tokens | A versão da Graph API fixa-se na configuração por omissão; os testes com o Graph falso mostram o contrato esperado |
| Os emails privados da Apple (`privaterelay.appleid.com`) nunca coincidem com contas existentes | Quem usa um email privado associa a Apple manualmente; com o auto-registo ligado, criaria uma conta nova com esse email |
| A instalação desliga um fornecedor ou as passkeys, e uma conta só tinha essa forma de entrar | Recupera pelo email (3b) ou pelo IT (sub-projecto 3), que lhe definem uma palavra-passe; o guia de distros avisa disto antes de se desligar uma forma de entrar |
| Uma pessoa sem palavra-passe perde o telemóvel e as passkeys | Recupera pelo email (3b) ou pelo IT (sub-projecto 3), que lhe definem uma palavra-passe |
| Bloquear a linha do `Utilizador` ao retirar formas de entrar dá conflito de `Versao` a uma alteração em simultâneo do administrador da instalação | Raro; a alteração responde 409 e repete-se |
| Uma conta comprometida num fornecedor que garante o email da conta entra por associação automática, mesmo que o utilizador nunca a tenha associado | É o preço da associação automática, que o responsável pediu; o aviso «forma de entrar associada» vai para o email confirmado, e o utilizador remove o login, que deixa de se associar sozinho |
| Uma passkey sincronizada (contador sempre zero) não permite detectar clones | É o comportamento normal das passkeys sincronizadas; a verificação do utilizador exigida compensa |

## 13. Evidência

Provas descartáveis de 2026-11-30, Windows 11 ARM64, SDK 11.0.100, .NET 11.0.0:

**API de passkeys do Identity** (por reflexão no framework partilhado 11.0.0):

- `IPasskeyHandler<TUser>`: `MakeCreationOptionsAsync(PasskeyUserEntity, HttpContext)` devolve `CreationOptionsJson` e `AttestationState`; `PerformAttestationAsync(PasskeyAttestationContext)` recebe o `AttestationState` e o `CredentialJson`; `MakeRequestOptionsAsync` e `PerformAssertionAsync` fazem o mesmo para a entrada, com o `AssertionState`. O estado é texto e não depende de cookies.
- `IdentityPasskeyOptions`: `ServerDomain`, `ValidateOrigin`, `UserVerificationRequirement`, `ResidentKeyRequirement`, `AttestationConveyancePreference`, `IsAllowedAlgorithm`, `AuthenticatorTimeout`, `ChallengeSize`.
- `IUserPasskeyStore<TUser>` e `UserPasskeyInfo` (`CredentialId`, `PublicKey`, `SignCount` como `uint`, `Transports`, `Aaguid`, `IsBackupEligible`, `IsBackedUp`, `AttestationObject`, `ClientDataJson`, `Name`, `CreatedAt`); `IUserLoginStore<TUser>`, `UserManager.AddLoginAsync`, `FindByLoginAsync`, `RemoveLoginAsync`.

**AOT numa biblioteca com `IsAotCompatible=true`** (avisos como avisos):

| Construção | Resultado |
|---|---|
| `IPasskeyHandler<T>`: criação, atestação, pedido e asserção | Sem avisos |
| `ConfigurationManager<OpenIdConnectConfiguration>` com `OpenIdConnectConfigurationRetriever` e `JsonWebTokenHandler.ValidateTokenAsync` (`Microsoft.IdentityModel.Protocols.OpenIdConnect` 8.23.0) | Sem avisos. O `Microsoft.IdentityModel.Protocols.OpenIdConnect`, o `Microsoft.IdentityModel.JsonWebTokens` e o `Microsoft.IdentityModel.Tokens` 8.23.0 estão marcados como `IsAotCompatible` e `IsTrimmable` para `net10.0` |

**Licenças** (nuspec, 2026-11-30): `Microsoft.IdentityModel.Protocols.OpenIdConnect`, `Microsoft.IdentityModel.JsonWebTokens` e `Microsoft.IdentityModel.Tokens` 8.23.0 com a MIT.

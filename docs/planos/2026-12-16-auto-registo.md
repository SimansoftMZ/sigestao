# Auto-registo — índice das fases

Implementação do sub-projecto 3b da Fase 1, desenhado na [especificação do auto-registo](../especificacoes/2026-11-30-auto-registo-design.md) e decidido no ADR 0021, com os ADR 0015, 0019, 0022, 0025, 0026, 0028 e 0029. Assenta no que o sub-projecto 3 deixou na `main` ([índice](2026-12-10-identidade.md)): o `HashPalavraPasse` opcional, o ponto único de emissão de tokens (`SignInManager`, com `TypedResults.SignIn`) e as regras no `GestorAcessos` (interpretação 4 desse índice). São dez fases, pela ordem das dependências. Cada uma tem plano (escrito pelo `/fluxo`), branch `feat/<tema>` e pull request próprios, e deixa sozinha `dotnet build`, `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` verdes. Nenhuma altera definições do repositório no GitHub nem publica pacotes.

## Objectivo

Deixar as pessoas entrar no siGestão sem passar pelo administrador da instalação: registar-se e criar a sua empresa, quando a instalação o permite; aceitar um convite; recuperar a palavra-passe e confirmar o email. Os fluxos são públicos, por isso vêm com limites contra abusos, sem enumeração de emails e com avisos de segurança.

## Âmbito, segundo a especificação

**Dentro:** `EmailConfirmado` no `Utilizador`; entidade `Convite` e `EstadoConvite`; migração `AutoRegisto`; regras dos convites no `Core`, com o bloqueio do perfil Administrador; `IEnviadorEmail`, `EnviadorEmailSmtp` (MailKit), fila em memória e modelos de email; limitador de pedidos por IP e por email, contador com reserva para `falhas-entrada` e `registos-concluidos`, `UseForwardedHeaders` e `ProxiesConfiaveis` na Comunidade, ponto de extensão para CAPTCHA; as 11 rotas da secção 6; avisos de segurança; convite pendente no cenário `Demonstracao`; contentor Mailpit no kit de testes; guias e `ROADMAP.md`.

**Fora:** CAPTCHA (só o ponto de extensão); passkeys e fornecedores externos (3c); mudar o email de um utilizador; limites partilhados entre instâncias e fila que sobreviva a reinícios; OAuth2 no SMTP; páginas web dos links (Fase 3); a captura da Auditoria (sub-projecto 4), que lerá os cancelamentos gravados pelo `SaveChanges` (dúvida 5).

**Já na `main`, sem fase:** as rotas por módulo (R9, ADR 0022) e a revisão das rotas do sub-projecto 3 (secção 9 da especificação): todas as rotas estão debaixo de `/v1/seguranca`, com as etiquetas «Módulo — Recurso», e o `OpenApiTests` da Comunidade já o prova. Também os ADR 0021 e 0022, os termos `Convite` e `Email confirmado` do glossário e o 3b no `ROADMAP.md`.

## Fases

| Ordem | Tema | Entrega | Depende de |
|---|---|---|---|
| 1 | `auto-registo-modelo` | `EmailConfirmado`, `Convite`, `EstadoConvite` e a migração `AutoRegisto`; o `UtilizadorStore` lê e grava o `EmailConfirmado` | — |
| 2 | `gestor-convites` | Regras dos convites no `Core`; dar um acesso cancela os convites pendentes; apagar um perfil bloqueia e conta os convites pendentes | 1 |
| 3 | `envio-email` | `IEnviadorEmail`, `MensagemEmail`, `EnviadorEmailSmtp`, fila e serviço em segundo plano, configuração `Email`, «envio disponível» e 503; contentor Mailpit | — |
| 4 | `limitador-pedidos` | Políticas por IP, contador com reserva, `falhas-entrada` no `entrar`, limitadores por email, chave IP /64, `ProxiesConfiaveis`, filtro de CAPTCHA | 3 (mesmo ficheiro) |
| 5 | `confirmacao-email` | Fornecedores de tokens do Identity; `eu/email/confirmar` e `autenticacao/confirmar-email` | 1 e 4 |
| 6 | `recuperacao-palavra-passe` | `autenticacao/recuperar` e `autenticacao/redefinir`; avisos de palavra-passe mudada e redefinida | 5 |
| 7 | `api-convites` | `POST`, `GET` e `DELETE convites`, `convites/{id}/reenviar`; aviso de acesso recebido em `convites` e `acessos` | 2 e 6 |
| 8 | `aceitar-convite` | `POST convites/aceitar`, público | 7 |
| 9 | `registo-publico` | `registo` e `registo/concluir`, `Identidade:AutoRegisto` e a política `registos-concluidos` | 8 |
| 10 | `convite-demonstracao` | `EmailConfirmado` e o convite pendente no cenário `Demonstracao`; prova de ponta a ponta com o Mailpit na Comunidade | 9 |

Podem correr em paralelo, por não tocarem nos mesmos ficheiros de código:

- **A sequência 1 → 2 e a sequência 3 → 4:** a primeira fica no `Core`, nas migrações e no `UtilizadorStore` (a 2 também no `PerfisEndpoints`); a segunda no `SiGestaoExtensions`, no `AutenticacaoEndpoints`, no `Testing` e na Comunidade.
- **De 5 a 10, a ordem é obrigatória:** todas alteram o `SiGestaoJsonContext`, o `MapSiGestao`, o `AddSiGestao` e a base dos `Api.Tests`. A 9 podia vir antes da 7, mas não ao mesmo tempo; fica no fim porque é a única que depende de `Identidade:AutoRegisto` e pode ser adiada sem bloquear as outras.

A 3 e a 4 alteram ambas o `AddSiGestao`; correm uma depois da outra para não haver conflito. Pacotes novos, todos MIT e com a versão em `Directory.Packages.props`: `MailKit` (fase 3), que traz o `MimeKit` e o `BouncyCastle.Cryptography`; o Mailpit corre com o `ContainerBuilder` do `Testcontainers`, que o kit já usa. Depois da fase 10, um pull request de documentação marca o sub-projecto como concluído no `ROADMAP.md`.

São dez pull requests. Se o responsável preferir menos, as fusões que não criam um pull request demasiado grande são a 5 com a 6 e a 7 com a 8.

«Nos SGBD» quer dizer, como no sub-projecto 3 (dúvida 1 desse índice), as `Theory` por SGBD em todas as linhas do CI, e todas contam. «Com Mailpit» quer dizer um teste com o trait `Contentor=Mailpit`, que só corre onde há Docker (dúvida 1).

### Fase 1 — `auto-registo-modelo`

**Entrega:** a secção 5 da especificação no modelo.
- `Utilizador.EmailConfirmado` (`bool`, setter interno), desligado no construtor; ligá-lo muda o carimbo de segurança, como o `Activo`;
- `Convite : EntidadeDeEmpresa` em `Core/Identidade/`, com `Email`, `EmailNormalizado`, `PerfilId`, `ConvidadoPorId`, `ExpiraEm` e `Estado`, validados no construtor; `EstadoConvite` com `Pendente` (1), `Aceite` (2) e `Cancelado` (3); «Expirado» calcula-se com o `TimeProvider`;
- no `SiGestaoDbContext`: `ReferenciaDeEmpresa<Convite, Perfil>` com `ClientSetNull` e o nome `FK_Convite_Perfil`; `FK_Convite_ConvidadoPor` sem cascata; `IX_Convite_Empresa_Email` não único;
- a migração `AutoRegisto` nos dois projectos de migrações;
- o `UtilizadorStore` passa a ler e gravar o `EmailConfirmado` (hoje devolve sempre `false` e recusa gravar).

**Ficheiros:**
- alterar `src/Simansoft.SiGestao.Core/Identidade/Utilizador.cs`; criar `Convite.cs` e `EstadoConvite.cs`;
- alterar `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`;
- criar a migração `AutoRegisto` nos dois projectos `Comunidade.Migrations.*`;
- alterar `src/Simansoft.SiGestao.Api/Seguranca/UtilizadorStore.cs`;
- testes: criar `Core.Tests/Identidade/ConviteTests.cs` e `ConvitePersistenciaTests.cs`; alterar `UtilizadorTests.cs`, os testes do store no `Api.Tests` e `Comunidade.Tests/ComandosTests.cs`.

**Testes:**
- unitários: email obrigatório e dentro do tamanho; `EmailNormalizado` em maiúsculas invariantes; um convite novo é `Pendente` e expira 7 dias depois; «expirado» é `Pendente` com a `ExpiraEm` passada; ligar o `EmailConfirmado` muda o carimbo;
- integração, nos SGBD (`Core.Tests`): o índice e as chaves têm os nomes da especificação, com 30 caracteres ou menos; apagar um perfil põe o `PerfilId` a nulo nos convites aceites e cancelados carregados, com o `EmpresaId` intacto; um convite com o perfil de outra empresa é recusado; os convites não se vêem noutra empresa;
- integração, nos SGBD (`Comunidade.Tests`): `migrar` aplica a `AutoRegisto`; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações;
- integração, nos SGBD (`Api.Tests`): o store grava e lê o `EmailConfirmado`.

**Etapas condicionais:** revisão de dados, sim. Documentação: `convencoes.md` (o `Convite` e a referência com `ClientSetNull`).

### Fase 2 — `gestor-convites`

**Entrega:** as regras dos convites no `Core`, dentro da transacção do chamador, como o `GestorAcessos` (dúvida 4):
- convidar: bloqueia a linha do perfil Administrador da empresa com o mesmo `ExecuteUpdate`, verifica pela ordem da secção 6 (conta com acesso: recusa; conta com o email confirmado: dá o acesso; senão, convite), cancela o pendente para o mesmo email e cria o novo; os perfis do novo e do substituído têm de caber no autor;
- cancelar e reenviar (este só para `Pendente`, expirado ou não, com mais 7 dias), com o perfil a caber no autor;
- aceitar: lê o convite, verifica o estado, a validade e o perfil, dá o acesso e grava o `Aceite` com a `Versao` lida;
- `DarAcessoAsync` passa a cancelar, depois do bloqueio, os convites pendentes desse email na empresa, carregados e gravados pelo `SaveChanges`; nos caminhos autenticados, os seus perfis têm de caber no autor;
- apagar um perfil passa para o `Core`: bloqueia a mesma linha, recusa um perfil com acessos ou com convites pendentes, e põe a nulo o `PerfilId` dos aceites e cancelados no mesmo `SaveChanges`. O `PerfisEndpoints` passa a chamá-lo numa transacção, dentro da estratégia de execução (dúvida 9 do sub-projecto 3).

**Ficheiros:**
- criar `src/Simansoft.SiGestao.Core/Identidade/GestorConvites.cs`; alterar `GestorAcessos.cs` (cancelamento ao dar acesso; apagar perfil; ajudantes partilhados passam a `internal`);
- alterar `src/Simansoft.SiGestao.Api/Seguranca/PerfisEndpoints.cs` (`ApagarAsync`);
- testes: criar `Core.Tests/Identidade/GestorConvitesTests.cs` e `GestorConvitesConcorrenciaTests.cs`; alterar `GestorAcessosTests.cs` e os testes dos perfis no `Api.Tests`.

**Testes** (integração, nos SGBD):
- um só pendente por empresa e email, também com dois convites em simultâneo, cada um no seu contexto: o segundo cancela o primeiro;
- convidar uma conta com acesso: recusa, confirmada ou não, e não cria convite; conta confirmada sem acesso: recebe o acesso; conta por confirmar: fica um convite;
- substituir um convite cujo perfil não cabe no autor: recusa e nada muda; «sem escalada» ao convidar, cancelar e reenviar;
- dar um acesso cancela os pendentes desse email; dar um acesso menor a quem tem um convite de Administrador pendente, sem o perfil Administrador: recusa e nada muda;
- aceitar: cancelado, aceite, expirado ou com o perfil apagado, recusa; substituído entretanto, conflito de concorrência;
- um perfil com convite pendente não se apaga; apagar um perfil ao mesmo tempo que se cria um convite com ele fica serializado, sem convite órfão;
- `DELETE /v1/seguranca/perfis/{id}` com convite pendente responde 409 (`Api.Tests`).

**Etapas condicionais:** revisão de dados, sim, pelo bloqueio, embora o diff não mude o modelo. Documentação: `convencoes.md` (os convites alteram-se pelo `GestorConvites`; o bloqueio partilhado).

### Fase 3 — `envio-email`

**Entrega:** a secção 7 da especificação, sem modelos de email (chegam com cada fluxo, interpretação 2):
- `IEnviadorEmail` e `MensagemEmail` (destinatário, assunto, texto e HTML), públicos no `Api`;
- `EnviadorEmailSmtp`, com MailKit, registado quando há `Email:Smtp:Servidor`; uma distro pode registar outro `IEnviadorEmail`;
- fila num `Channel` limitado a 1 000 mensagens e um `BackgroundService`; fila cheia descarta e regista; uma falha regista o tipo de email e o erro, sem endereço, conteúdo nem tokens;
- opções `Email` lidas da configuração; com envio disponível, `Email:Remetente:Endereco` e `Email:UrlCliente` em falta fazem o host não arrancar, com a chave na mensagem;
- o metadado `.ExigeEnvioEmail()`, que responde 503 em `ProblemDetails` sem envio disponível, e a sua documentação no OpenAPI;
- um ajudante que codifica para HTML os valores vindos de utilizadores;
- o contentor Mailpit no `Testing` (`ContentorMailpit`), com a leitura das mensagens pela API HTTP.

**Ficheiros:**
- criar no `Api` a pasta `Email/`; alterar `SiGestaoExtensions.cs`, `ExigenciasExtensions.cs`, `DocumentacaoOpenApi.cs` e o `.csproj`; `Directory.Packages.props`;
- criar `src/Simansoft.SiGestao.Testing/Contentores/ContentorMailpit.cs`;
- testes: `Api.Tests` (um `IEnviadorEmail` de teste que guarda as mensagens) e `Testing.Tests`.

**Testes:**
- unitários: a fila descarta a 1 001.ª mensagem e regista-o; a codificação transforma `<`, `>`, `&` e aspas;
- integração (`Api.Tests`, sem base): sem envio disponível, um endpoint de prova com `.ExigeEnvioEmail()` responde 503; com o enviador de teste e sem `Email:Smtp`, responde e a mensagem chega; com envio e sem remetente ou sem `UrlCliente`, o host não arranca; com um enviador que bloqueia, o endpoint responde na mesma; os logs de uma falha não têm o endereço;
- integração, com Mailpit (`Testing.Tests`): o contentor arranca, recebe uma mensagem pelo `EnviadorEmailSmtp` e devolve-a pela API, com texto e HTML.

**Etapas condicionais:** revisão de dados, não. Documentação: `criar-uma-distro.md` (configuração `Email`, trocar o `IEnviadorEmail`, SPF, DKIM e DMARC), `testes.md` (o Mailpit e o enviador de teste) e `api.md` (o 503).

### Fase 4 — `limitador-pedidos`

**Entrega:** a secção 8 da especificação, aplicada aos endpoints que já existem; os novos ligam-se nas fases seguintes.
- `AddRateLimiter` com as políticas `publico` (10 por minuto) e `autenticacao` (60 por minuto), janela fixa, partidas pela chave IP; `autenticacao` em `entrar` e `renovar`;
- a chave IP: o endereço em IPv4, o prefixo /64 em IPv6, um IPv4 mapeado conta como IPv4; sem endereço (por exemplo, no `TestServer`), uma partição única (dúvida 6);
- o contador com reserva (`ContadorReservas`), sob bloqueio por chave, com janela deslizante, descarte das chaves vazias e tecto de 100 000; a política `falhas-entrada` no `entrar`, com a reserva antes da verificação, passada a falha logo que o resultado é conhecido e devolvida num `try/finally`;
- os dois limitadores por email (`envio-email-publico` e `envio-email-autenticado`), `PartitionedRateLimiter` em memória, 3 por hora, que as fases 5 a 9 chamam dentro dos endpoints;
- 429 com `Retry-After` e `ProblemDetails`, documentado no OpenAPI;
- o filtro opcional de CAPTCHA: um `IFiltroCaptcha` que a distro regista e que corre em `entrar` antes da reserva (e em `registo` e `recuperar`, quando existirem);
- na Comunidade, `ProxiesConfiaveis` e `UseForwardedHeaders` antes do `UseSiGestao()`.

**Ficheiros:**
- criar no `Api` a pasta `Limites/`; alterar `SiGestaoExtensions.cs`, `AutenticacaoEndpoints.cs` e `DocumentacaoOpenApi.cs`;
- alterar `src/Simansoft.SiGestao.Comunidade/Comandos.cs`;
- testes: `Api.Tests` (um middleware de teste que define o IP do pedido) e `Comunidade.Tests`.

**Testes:**
- unitários: chave IP de IPv4, IPv6 (dois endereços do mesmo /64 dão a mesma chave) e IPv4 mapeado; o contador reserva, passa a falha, devolve e descarta;
- integração (`Api.Tests`): `autenticacao` responde 429 ao 61.º pedido por minuto, com `Retry-After`; 20 entradas falhadas fazem a 21.ª responder 429 sem verificar, mesmo com a palavra-passe certa; entradas com sucesso não contam; com 19 falhas, de 60 tentativas em simultâneo só uma é verificada; um pedido cancelado e uma excepção da base durante a verificação devolvem o lugar; com um filtro de CAPTCHA registado, `entrar` passa por ele;
- integração (`Comunidade.Tests`): com `ProxiesConfiaveis`, o IP vem do `X-Forwarded-For` desse proxy, e de outro não.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (429 e os limites), `criar-uma-distro.md` (`UseForwardedHeaders`, `ProxiesConfiaveis` e o filtro de CAPTCHA).

### Fase 5 — `confirmacao-email`

**Entrega:**
- os fornecedores de tokens do Identity registados à mão, sem o `AddDefaultTokenProviders` (dúvida 3): confirmação de email com 24 horas, e o de recuperação, com 1 hora, que a fase 6 usa;
- `POST /v1/seguranca/eu/email/confirmar` (autenticação, envio): com o email já confirmado, 409; passa pelo `envio-email-autenticado`, partido pelo `Id` do utilizador; envia o link `/email/confirmar?utilizador=…&token=…`;
- `POST /v1/seguranca/autenticacao/confirmar-email` (público, envio, política `publico`): liga o `EmailConfirmado` e responde 204; token inválido ou expirado, 400;
- o modelo de email de confirmação.

**Ficheiros:** endpoints e modelo no `Api`; DTO e `SiGestaoJsonContext` no `Api.Contracts`; testes no `Api.Tests` e no `Api.Contracts.Tests`.

**Testes** (integração, nos SGBD): o link chega e confirma; token de outro utilizador, alterado ou expirado, 400; email já confirmado, 409; o 4.º pedido numa hora, 429; sem envio, 503; 3 convites de outra empresa para o mesmo email não impedem a confirmação (com o limitador da fase 4, partido pelo utilizador); os logs não têm tokens nem endereços.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (confirmação de email).

### Fase 6 — `recuperacao-palavra-passe`

**Entrega:**
- `POST /v1/seguranca/autenticacao/recuperar` (público, envio, `publico` e `envio-email-publico`, filtro de CAPTCHA): responde sempre 202, sem esperar pelo envio; só envia a um utilizador activo com o email confirmado;
- `POST /v1/seguranca/autenticacao/redefinir` (público, envio, `publico`): define a palavra-passe, desliga o `MudarPalavraPasse`, desbloqueia e muda o carimbo; responde 204;
- os avisos de palavra-passe mudada (`eu/palavra-passe` e recuperação) e redefinida, com o nome do autor (`acessos/{id}/palavra-passe` e `utilizadores/{id}/palavra-passe`), só para emails confirmados;
- os modelos de recuperação, palavra-passe mudada e palavra-passe redefinida.

**Ficheiros:** endpoints e modelos no `Api`; alterar `EuEndpoints.cs`, `AcessosEndpoints.cs` e `UtilizadoresEndpoints.cs` (avisos); DTO e `SiGestaoJsonContext` no `Api.Contracts`; testes.

**Testes** (integração, nos SGBD): só envia a emails confirmados, e a resposta é a mesma 202 nos outros casos; o token serve uma vez e deixa de valer quando a palavra-passe muda; desbloqueia a conta; termina as outras sessões; palavra-passe curta, 400; o 4.º pedido numa hora para o mesmo email, 429, e 3 pedidos anónimos não impedem convidar nem dar acesso a essa pessoa (prova completa na fase 7); os três avisos chegam, o da redefinição com o nome do autor, e não chegam a emails por confirmar; os logs não têm tokens nem endereços.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (recuperação, 202 e avisos).

### Fase 7 — `api-convites`

**Entrega:**
- `POST /v1/seguranca/convites` (`Acessos.Gerir`, envio, `envio-email-autenticado` antes da operação): sobre o `GestorConvites`, numa transacção dentro da estratégia de execução; responde 201 com o convite, ou 200 quando dá o acesso directamente;
- `GET /v1/seguranca/convites`, com o estado calculado («Expirado»); `DELETE /v1/seguranca/convites/{id}`; `POST /v1/seguranca/convites/{id}/reenviar`;
- o token do convite pela Data Protection (`ITimeLimitedDataProtector`, 7 dias) com o `Id`, e o link `/convites/aceitar?token=…`;
- o aviso de acesso recebido, em `convites` e em `POST /v1/seguranca/acessos`; neste, passar o `envio-email-autenticado` dá o acesso e só não envia o aviso;
- as corridas apanhadas por índice único respondem 409, pela regra da dúvida 8 do sub-projecto 3;
- os modelos de convite e de acesso recebido.

**Ficheiros:** criar `ConvitesEndpoints.cs` no `Api`; alterar `AcessosEndpoints.cs` e `SiGestaoExtensions.cs`; DTO e `SiGestaoJsonContext` no `Api.Contracts`; testes.

**Testes** (integração, nos SGBD): as linhas «Convites» e «Limite de avisos» da secção 10 que não dependem da aceitação: criar, substituir, listar com estados incluindo «Expirado», cancelar, reenviar; conta confirmada recebe o acesso e o aviso; conta por confirmar recebe um convite; conta com acesso, 409 e sem convite; convite e `POST acessos` em simultâneo para a mesma conta por confirmar nunca deixam um acesso e um convite pendente; «sem escalada» e substituição que não cabe, 403; o 4.º convite numa hora para um email sem conta, 429; o 4.º `POST acessos`, acesso dado sem aviso; 3 convites de outra empresa não impedem esta; o nome de uma empresa com HTML chega codificado no email.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (convites).

### Fase 8 — `aceitar-convite`

**Entrega:** `POST /v1/seguranca/convites/aceitar` (público, envio, `publico`): lê o convite ignorando o filtro «Empresa», com `AsNoTracking`, e grava num âmbito novo com a empresa do convite activa (ADR 0015), pelo `GestorConvites`. Email sem conta: cria o utilizador com o email confirmado e devolve os tokens pelo ponto único. Conta confirmada: dá o acesso e responde 200 sem tokens. Conta por confirmar: 409 e o convite fica pendente.

**Ficheiros:** alterar `ConvitesEndpoints.cs`; DTO e `SiGestaoJsonContext`; testes.

**Testes** (integração, nos SGBD): as linhas da secção 10 sobre a aceitação: aceitar; expirado, cancelado ou com o perfil apagado, 409; conta que entretanto apareceu, com o email confirmado e por confirmar, sem nunca mudar o `EmailConfirmado` de uma conta existente; conta a quem já foi dado acesso, 409; quem retira o próprio acesso não sobe a Administrador com um convite antigo; convite substituído durante a aceitação, 409; corrida no índice do email ou do acesso, 409 e nunca 500.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (aceitação).

### Fase 9 — `registo-publico`

**Entrega:**
- `Identidade:AutoRegisto` (desligado por omissão) e `Identidade:RegistosPorIpPorDia` (5);
- `POST /v1/seguranca/registo` (auto-registo, envio, `publico` e `envio-email-publico`, filtro de CAPTCHA): 202 sempre; link de registo (Data Protection, 24 horas, com o email normalizado) ou aviso de conta existente;
- `POST /v1/seguranca/registo/concluir` (auto-registo, `publico` e `registos-concluidos`): numa transacção, cria o utilizador com o email confirmado, a empresa, o perfil Administrador e o acesso, com os dois contextos do ADR 0015, pelo mesmo código do `POST /v1/seguranca/empresas` (interpretação 3); devolve os tokens pelo ponto único;
- com o auto-registo desligado, os dois respondem 404;
- os modelos de link de registo e de conta existente.

**Ficheiros:** criar `RegistoEndpoints.cs` no `Api`; alterar `EmpresasEndpoints.cs` (extrair a criação) e `SiGestaoExtensions.cs`; DTO e `SiGestaoJsonContext`; testes.

**Testes** (integração, nos SGBD): a linha «Registo» da secção 10: os dois passos; o 6.º registo concluído em 24 horas do mesmo IP, 429 sem criar nada; falhados não contam; com 10 configurado, o 6.º passa; com 4 registos e 10 conclusões em simultâneo, só uma cria a empresa; conta existente recebe o aviso sem token; `(Pais, NumeroFiscal)` repetido, 409; token expirado, 400; auto-registo desligado, 404; `publico` responde 429 ao 11.º pedido por minuto.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (registo e 404), `criar-uma-distro.md` (`Identidade:AutoRegisto` e `RegistosPorIpPorDia`).

### Fase 10 — `convite-demonstracao`

**Entrega:** a secção 10 da especificação na distro e no cenário: os utilizadores de demonstração ficam com o email confirmado; a primeira empresa fixa ganha um convite `Pendente` para `convidado@exemplo.test`, com o perfil «Consulta», feito pelo seu Administrador, que expira 7 dias depois de semear; a prova de ponta a ponta do critério 4 pelo host da Comunidade, com o Mailpit.

**Ficheiros:** `SampleData` (`Cenario.cs`, `Demonstracao.cs`, `UtilizadorFicticio.cs`, criar `ConviteFicticio.cs`, `Semeador.cs`); `Comunidade.Tests`; `CHANGELOG.md` se o `Cenario` público mudar.

**Testes:**
- unitários (`SampleData.Tests`): o convite e os emails confirmados no cenário; tudo igual em cada execução;
- integração, nos SGBD (`Comunidade.Tests`): `semear` grava o convite pendente; com Mailpit e o auto-registo ligado, `registo` entrega um email com o link e `registo/concluir` com esse token devolve tokens que servem para `GET /v1/seguranca/eu`.

**Etapas condicionais:** revisão de dados, não. Documentação: `criar-uma-distro.md` (correr o Mailpit e apontar-lhe o `Email:Smtp`), `testes.md` (o convite no cenário).

## Requisitos da especificação, por fase

| Requisito | Fase |
|---|---|
| R1, registo em dois passos | 9 |
| R2, interruptores | 3 (envio disponível), 9 (`AutoRegisto`) |
| R3, convites | 1 (modelo), 2 (regras), 7 e 8 (endpoints) |
| R4, email confirmado | 1 (modelo), 5 (confirmação), 6 (só a confirmados) |
| R5, envio | 3 |
| R6, abusos | 4; cada endpoint novo liga as suas políticas |
| R7, sem enumeração | 3 (fila), 6 e 9 (202) |
| R8, avisos de segurança | 6 (palavra-passe), 7 (acesso recebido) |
| R9, rotas | Já na `main` |
| Secção 4: configuração | 3 (`Email`), 4 (`ProxiesConfiaveis`), 9 (`Identidade`) |
| Secção 5: modelo | 1 |
| Secção 5: um pendente e o bloqueio | 2 |
| Secção 5: tokens | 5 e 6 (Identity), 7 (convite), 9 (registo) |
| Secção 6: fluxos | 5 a 9 |
| Secção 7: envio | 3; modelos nas fases 5 a 9 |
| Secção 8: limitador | 4; `registos-concluidos` na 9 |
| Secção 10: dados fictícios | 10 |
| Secção 10: migração `AutoRegisto` | 1 |
| Secção 10: `Core.Tests` | 1 e 2 |
| Secção 10: `Api.Tests` | 1 a 9 |
| Secção 10: `Testing.Tests` | 3 |
| Secção 10: `Comunidade.Tests` | 1, 4 e 10 |
| Secção 11: guias | Documentador de cada fase; `ROADMAP.md` no fecho |
| Critérios 1, 8 e 10 | Todas; o MailKit na 3 |
| Critério 2 | 1 a 9 |
| Critério 3 | 1 |
| Critério 4 | 10 |
| Critério 5 | Já na `main` |
| Critério 6 | 3, 5, 6, 7 e 9 |
| Critério 7 | 3 |
| Critério 9 | ADR e glossário já na `main`; guias pelo documentador das fases |

## Dúvidas e contradições, decididas

O responsável aprovou as nove recomendações em 2026-12-16; valem como contrato para os planos das fases.

1. **Mailpit nos `Api.Tests`.** A secção 10 diz que os `Api.Tests` correm «com Mailpit». O Mailpit é um contentor Linux: não corre nas linhas `windows-latest` e `macos-26-intel` do CI, onde hoje correm os testes da API com SQL Server no LocalDB (Windows) ou sem base. **Recomendação:** os `Api.Tests` usam um `IEnviadorEmail` de teste, em memória, que guarda as mensagens; prova o mesmo (conteúdo, destinatário, que não se envia) sem rede e em todas as linhas. O Mailpit fica para o `Testing.Tests` (fase 3) e para a prova de ponta a ponta na Comunidade (fase 10), com o trait `Contentor=Mailpit`, e o `ci.yml` acrescenta `--filter-not-trait Contentor=Mailpit` às linhas `windows-latest` e `macos-26-intel`. O nome do check obrigatório não muda.
2. **Rotas por módulo.** A especificação inclui a revisão das rotas do sub-projecto 3, mas o sub-projecto 3 já as implementou debaixo de `/v1/seguranca`, com as etiquetas. **Recomendação:** nenhuma fase para isto; o critério 5 conta como cumprido.
3. **Tokens do Identity sem reflexão, com duas validades.** O `AddDefaultTokenProviders` regista os fornecedores por tipo (`MakeGenericType`), e o `DataProtectorTokenProvider` tem uma só validade por tipo de opções; a especificação pede 1 hora para a recuperação e 24 horas para a confirmação. **Recomendação:** como o store no sub-projecto 3, registar à mão duas subclasses de `DataProtectorTokenProvider<Utilizador>`, cada uma com as suas opções, e pô-las no `Tokens.ProviderMap`. A evidência da especificação não as cobre; se o primeiro build da fase 5 der um aviso `IL2xxx` ou `IL3xxx`, a fase pára e volta ao responsável.
4. **Onde ficam as regras dos convites.** A interpretação 4 do sub-projecto 3 pôs as regras no `GestorAcessos` para o 3b as reutilizar; o `GestorAcessos.cs` já tem 379 linhas. **Recomendação:** um `GestorConvites` estático em `Core/Identidade/`, que reutiliza o bloqueio, a regra «cabe» e a leitura do autor do `GestorAcessos` (passam de `private` a `internal`). Os endpoints só traduzem recusas, como hoje. Alternativa: tudo no `GestorAcessos`.
5. **Cancelamentos e Auditoria.** A especificação pede que cada cancelamento automático fique na Auditoria, que é o sub-projecto 4 e ainda não existe. **Recomendação:** os cancelamentos fazem-se com entidades carregadas e gravadas pelo `SaveChanges` (nunca `ExecuteUpdate` sobre o `Estado`), o que a Auditoria capturará sem mudar o 3b; o `guardiao-dados` verifica-o na fase 2.
6. **Pedido sem IP.** No `TestServer`, e atrás de alguns proxies mal configurados, o `RemoteIpAddress` é nulo; a especificação não diz o que fazer. **Recomendação:** os pedidos sem IP partilham uma partição única, para nunca escaparem aos limites; os `Api.Tests` definem o IP com um middleware de teste. Alternativa: responder 400 sem IP, que partiria hosts sem ligação TCP.
7. **Limites com o envio desligado.** As políticas `autenticacao` e `falhas-entrada` protegem o `entrar` e não dependem de email nem de auto-registo. **Recomendação:** ficam sempre ligadas, desde a fase 4, em qualquer configuração; os testes existentes não chegam a 20 falhas por IP, mas os que fazem muitas entradas passam a usar IP distintos.
8. **Apagar um perfil passa a transacção.** Hoje o `DELETE /v1/seguranca/perfis/{id}` lê, conta e apaga sem transacção nem bloqueio. **Recomendação:** a fase 2 põe-no numa transacção dentro da estratégia de execução, com o bloqueio, como as outras escritas do `Api` (dúvida 9 do sub-projecto 3). Muda só o comportamento em concorrência.
9. **Resposta de `POST convites` a uma conta confirmada.** A especificação diz que dá o acesso directamente, mas não o código. **Recomendação:** 201 com o convite quando cria um convite; 200 com o acesso quando dá o acesso, documentado no OpenAPI com os dois esquemas.

## Interpretações

Aprovadas com o plano, em 2026-12-16.

1. **Pasta e namespace:** `Convite` e `GestorConvites` em `Core/Identidade/`; o envio em `Api/Email/` e os limites em `Api/Limites/`, porque dependem do ASP.NET Core e o `Core` não.
2. **Modelos de email:** cada fase cria os modelos dos emails que envia; a fase 3 só traz a infra-estrutura e a codificação. Assim nenhuma fase entrega código sem quem o use.
3. **Criação da empresa no registo:** o `registo/concluir` e o `POST /v1/seguranca/empresas` partilham o mesmo método interno, que a fase 9 extrai do `EmpresasEndpoints`.
4. **«Envio disponível»:** há um `IEnviadorEmail` registado no contentor; o metadado `.ExigeEnvioEmail()` consulta-o uma vez por pedido.
5. **Limitadores por email como serviço:** os dois contadores são singletons do `Api`, chamados dentro dos endpoints antes da operação, como a especificação pede; o `AddRateLimiter` só trata das políticas por IP.
6. **Estados que a especificação não lista** seguem a tabela da secção 7 da especificação da identidade, e o plano de cada fase diz qual.

## Riscos

- **AOT fora da evidência:** a especificação provou o MailKit numa biblioteca e o `AddRateLimiter` com janela fixa. Não provou o MailKit no `Api` com o gerador de delegates, os fornecedores de tokens registados à mão, nem o `BackgroundService`. As fases 3 e 5 provam-no no primeiro build; com um aviso `IL2xxx` ou `IL3xxx`, a fase pára e volta ao responsável, sem supressões.
- **Testes de concorrência e de tempo:** as janelas de 1 hora e 24 horas provam-se com o `TimeProvider` ajustável que os `Api.Tests` já têm (`RelogioAjustavel`); os limitadores do .NET usam o relógio do sistema, por isso os testes de janela fixa provam só o 429 e o `Retry-After`, não a libertação.
- **Tempo do CI:** a fase 2 traz testes de concorrência novos e as fases 7 a 9 muitos casos por SGBD. Se uma fase fizer o CI passar de forma notória o tempo actual, o plano dessa fase diz como partilhar bases.
- **Mailpit em ARM64:** a imagem `axllent/mailpit` é multi-arquitectura; o kit escolhe-a como o PostgreSQL. Se falhar na máquina de desenvolvimento, os testes com o trait ficam por correr localmente e o CI decide.
- **Tamanho:** as fases 2 e 7 são as maiores. Se o plano de uma delas não couber num `/fluxo`, divide-se antes de começar e o responsável é avisado.
- **API pública:** `IEnviadorEmail`, `MensagemEmail` e `IFiltroCaptcha` entram no pacote `Api`; o `Cenario` pode mudar na fase 10, com entrada no `CHANGELOG.md`.

# siGestão — Auto-registo (Fase 1, sub-projecto 3b): desenho

- **Estado:** aprovada pelo responsável em 2026-11-30
- **Data:** 2026-11-30
- **Âmbito:** sub-projecto 3b da Fase 1, previsto na secção 11 da [especificação da identidade e acessos](2026-11-30-identidade-design.md), no repositório `sigestao`
- **Depende de:** sub-projecto 3, «Identidade e acessos»

## 1. Objectivo

Deixar as pessoas entrar no siGestão sem passar pelo administrador da instalação: registar-se e criar a sua empresa, quando a instalação o permite; aceitar um convite; e recuperar a palavra-passe por email. Os fluxos são públicos, por isso vêm com confirmação de email, limites contra abusos e avisos de segurança.

Esta especificação revê também as rotas do sub-projecto 3, que passam a seguir `/v1/{modulo}/{recurso}` (ADR 0022).

## 2. Âmbito

### Dentro

- Registo público em dois passos, ligado por configuração.
- Convites guardados na base, para quem ainda não tem conta.
- Recuperação da palavra-passe por email, só para emails confirmados.
- Confirmação de email para quem ainda não a fez.
- Avisos de segurança por email.
- Envio de email por SMTP com MailKit, atrás de um interface, com fila em memória.
- Limitador de pedidos por IP e por email.
- Rotas por módulo (ADR 0022) e revisão das rotas do sub-projecto 3.
- Migração `AutoRegisto`, um convite pendente no cenário `Demonstracao` e um contentor Mailpit no kit de testes.
- ADR 0021 e 0022, glossário e `ROADMAP.md`.

### Fora

- CAPTCHA. Fica um ponto de extensão (secção 8).
- Passkeys e fornecedores externos (sub-projecto 3c).
- Mudar o email de um utilizador.
- Limites partilhados entre instâncias e fila de emails que sobreviva a reinícios.
- OAuth2 no SMTP: o MailKit suporta-o, mas não se configura agora.
- Páginas web para os links: são do cliente (Fase 3).

## 3. Decisões

| ID | Tema | Decisão | ADR |
|---|---|---|---|
| R1 | Registo | Dois passos: a pessoa indica o email e recebe um link; com o link, indica o nome, a palavra-passe e a empresa, e só então se criam o utilizador, a empresa, o perfil Administrador e o acesso. Nada fica por confirmar na base. | 0021 |
| R2 | Interruptores | Só o registo público depende de `Identidade:AutoRegisto`. Convites, recuperação e confirmação de email dependem só de haver email configurado. | 0021 |
| R3 | Convites | Guardados na entidade `Convite`, por empresa, válidos 7 dias, com no máximo um pendente por empresa e email. Quem já tem conta recebe o acesso directamente. A regra «sem escalada» do sub-projecto 3 aplica-se. | 0021 |
| R4 | Email confirmado | O `Utilizador` ganha `EmailConfirmado`. A recuperação da palavra-passe só envia o link a emails confirmados. | 0021 |
| R5 | Envio | Interface `IEnviadorEmail`; implementação por omissão por SMTP com MailKit; fila em memória com um serviço em segundo plano. | 0021 |
| R6 | Abusos | Limitador do ASP.NET Core por IP nos endpoints anónimos e por email de destino nos que enviam emails. Sem CAPTCHA. | 0021 |
| R7 | Sem enumeração | Os pedidos que recebem um email respondem sempre 202, sem esperar pelo envio, quer o email exista quer não. | 0021 |
| R8 | Avisos de segurança | Email quando a palavra-passe muda ou é redefinida (com quem a redefiniu) e quando se recebe acesso a uma empresa. | 0021 |
| R9 | Rotas | `/v1/{modulo}/{recurso}`; a plataforma usa o módulo `seguranca`. | 0022 |

## 4. Configuração

| Chave | Efeito |
|---|---|
| `Email:Smtp:Servidor` | Liga a implementação SMTP (`EnviadorEmailSmtp`). Sem ela, e sem outra implementação registada pela distro, não há envio de email |
| `Email:Smtp:Porta`, `Email:Smtp:Seguranca` | Porta e segurança da ligação: `Nenhuma`, `StartTls` ou `SslTls` |
| `Email:Smtp:Utilizador`, `Email:Smtp:PalavraPasse` | Credenciais SMTP, se o servidor as pedir. A palavra-passe nunca fica em configuração versionada |
| `Email:Remetente:Endereco`, `Email:Remetente:Nome` | Remetente dos emails |
| `Email:UrlCliente` | Base dos links nos emails |
| `Identidade:AutoRegisto` | `false` por omissão; liga o registo público |
| `Identidade:RegistosPorIpPorDia` | 5 por omissão; máximo de registos concluídos por IP em 24 horas (política `registos-concluidos`, secção 8) |
| `ProxiesConfiaveis` | Na Comunidade: endereços dos proxies cujo `X-Forwarded-For` se aceita (secção 8) |

- **Envio disponível:** há envio de email quando está registado um `IEnviadorEmail`, seja o SMTP da base, ligado por `Email:Smtp:Servidor`, seja outro registado pela distro (por exemplo, a API HTTP de um fornecedor). A disponibilidade não depende do transporte. Com envio disponível, `Email:Remetente:Endereco` e `Email:UrlCliente` são obrigatórios; se faltarem, o host não arranca e a mensagem diz qual chave falta.
- Os endpoints existem sempre, para o OpenAPI ser o mesmo em qualquer configuração.
- Sem envio disponível, os endpoints marcados «Email» na secção 6 respondem 503 com `ProblemDetails`; os avisos de segurança não se enviam.
- Com o auto-registo desligado, os endpoints de registo respondem 404.

## 5. Modelo de dados

### `Utilizador` (acrescenta)

| Coluna | Tipo | Regra |
|---|---|---|
| `EmailConfirmado` | `bool` | Ligado nas contas criadas pelo registo ou pela aceitação de um convite, e quando o utilizador conclui a confirmação de email. Desligado para quem é criado pelo administrador da instalação ou pelo `criar-administrador`. Aceitar um convite com uma conta que já existe não o altera |

### `Convite : EntidadeDeEmpresa`

Tabela `Convite`.

| Coluna | Tipo | Regra |
|---|---|---|
| `Email` | `string(256)` | Email da pessoa convidada |
| `EmailNormalizado` | `string(256)` | Maiúsculas invariantes, como no `Utilizador` |
| `PerfilId` | `Guid?` | Perfil que a pessoa recebe. Referência de empresa (ADR 0025), `FK_Convite_Perfil`, com `ClientSetNull`. Quando se apaga o perfil, o sub-projecto 3 carrega os convites aceites e cancelados com esse perfil, que ficam com o `PerfilId` a nulo no mesmo `SaveChanges`; a base não faz `SET NULL` numa chave com o `EmpresaId` |
| `ConvidadoPorId` | `Guid` | Utilizador que convidou. Chave estrangeira sem cascata |
| `ExpiraEm` | `DateTime` | UTC; 7 dias depois do envio ou do último reenvio |
| `Estado` | `int` | `EstadoConvite`: `Pendente` (1), `Aceite` (2), `Cancelado` (3) |

- Índice `(EmpresaId, EmailNormalizado)`, não único: `IX_Convite_Empresa_Email`.
- Chave estrangeira para `Utilizador`: `FK_Convite_ConvidadoPor`. O nome por omissão teria 35 caracteres (ADR 0004).
- «Expirado» não se guarda: é um convite `Pendente` cuja `ExpiraEm` já passou.
- Há no máximo um convite `Pendente` por empresa e email. Convidar de novo cancela o anterior e cria outro, na mesma transacção. Como o índice não é único (um índice único filtrado pelo `Estado` não é portável, ADR 0004), a operação serializa-se. Antes de procurar o pendente, bloqueia a linha do perfil Administrador da empresa com o mesmo `ExecuteUpdate` que o `GestorAcessos` do sub-projecto 3 usa. Dois convites em simultâneo para o mesmo email esperam um pelo outro, e o segundo cancela o primeiro.
- Não há limpeza automática; os convites ficam como histórico.
- O sub-projecto 3 recusa apagar um perfil em uso. Passa a contar também os convites `Pendente` com esse perfil. Apagar um perfil bloqueia antes a mesma linha do perfil Administrador que a criação de convites, e mantém o bloqueio até ao fim da transacção, para nenhum convite nascer entre a contagem e a eliminação.

### Tokens

| Uso | Forma | Validade | Link (sobre `Email:UrlCliente`) |
|---|---|---|---|
| Registo | Data Protection (`ITimeLimitedDataProtector`), com o email como foi escrito (não normalizado; a unicidade usa a normalização) | 24 horas | `/registo/concluir?token=…` |
| Convite | Data Protection, com o `Id` do convite | 7 dias, e o convite tem de estar `Pendente` e por expirar | `/convites/aceitar?token=…` |
| Recuperação | Token do Identity, ligado ao carimbo de segurança; deixa de valer quando a palavra-passe muda | 1 hora | `/palavra-passe/redefinir?utilizador=…&token=…` |
| Confirmação de email | Token do Identity | 24 horas | `/email/confirmar?utilizador=…&token=…` |

- Os links levam o `Id` do utilizador, não o email, para não pôr dados pessoais nos URL. A excepção é o token do registo: ainda não há conta, e o email vai dentro do token, protegido pela Data Protection, não em claro no URL.
- Os tokens nunca se escrevem em logs.

## 6. Fluxos e endpoints

Todas as rotas no módulo `seguranca` (ADR 0022). Na coluna «Exige», «Auto-registo» quer dizer que, desligado, o endpoint responde 404; «Email» quer dizer que, sem email configurado, responde 503.

| Rota | Exige | O que faz |
|---|---|---|
| `POST /v1/seguranca/registo` | Auto-registo, Email | Responde sempre 202 |
| `POST /v1/seguranca/registo/concluir` | Auto-registo | Conclui o registo e devolve os tokens |
| `POST /v1/seguranca/convites` | `Acessos.Gerir`, Email | Convida, ou dá o acesso a quem já tem conta |
| `GET /v1/seguranca/convites` | `Acessos.Gerir` | Lista os convites da empresa com o estado |
| `DELETE /v1/seguranca/convites/{id}` | `Acessos.Gerir` | Cancela um convite pendente |
| `POST /v1/seguranca/convites/{id}/reenviar` | `Acessos.Gerir`, Email | Link novo e mais 7 dias |
| `POST /v1/seguranca/convites/aceitar` | Email | Público; aceita o convite |
| `POST /v1/seguranca/autenticacao/recuperar` | Email | Responde sempre 202 |
| `POST /v1/seguranca/autenticacao/redefinir` | Email | Define a palavra-passe nova e responde 204 |
| `POST /v1/seguranca/autenticacao/confirmar-email` | Email | Público; confirma o email e responde 204 |
| `POST /v1/seguranca/eu/email/confirmar` | Autenticação, Email | Envia o link de confirmação |

### Registo público

1. `POST /v1/seguranca/registo` recebe o email.
   - Sem conta com esse email: envia o link de registo.
   - Com conta: envia um aviso sem token («Já tem conta. Se esqueceu a palavra-passe, recupere-a.»).
   - Responde 202 nos dois casos.
2. `POST /v1/seguranca/registo/concluir` recebe o token, o nome, a palavra-passe e a empresa (nome, país, número fiscal, fuso).
   - Token inválido ou expirado: 400. Email que entretanto ganhou conta, ou `(Pais, NumeroFiscal)` repetido: 409.
   - Numa só transacção, cria o utilizador (`EmailConfirmado = true`, `MudarPalavraPasse = false`), a empresa, o perfil Administrador e o acesso, com os dois contextos do ADR 0015, como `POST /v1/seguranca/empresas`.
   - Devolve os tokens, pelo ponto único de emissão do sub-projecto 3.

### Convites

- `POST /v1/seguranca/convites` recebe o email e o perfil, que tem de caber no autor (regra «sem escalada»).
  - **Ordem:** o endpoint abre a transacção, bloqueia primeiro a linha do perfil Administrador da empresa (o mesmo bloqueio de dar acessos e de apagar perfis) e só depois faz as verificações abaixo, por esta ordem, com o bloqueio até ao commit. Um `POST /v1/seguranca/acessos` em simultâneo espera, por isso a conta nunca fica com um acesso e um convite pendente.
  - Email com conta que já tem acesso à empresa, com o email confirmado ou não: 409 e nada muda.
  - Email com conta sem acesso à empresa e com o email confirmado: dá o acesso directamente, como `POST /v1/seguranca/acessos`, e envia o aviso de acesso recebido.
  - Email com conta sem acesso à empresa, mas com o email por confirmar: trata-se como um email sem conta. Cria o convite e envia o link para esse email, e a aceitação responde 409 até a conta confirmar o email (ver «Aceitar»). Um convite é para o dono do email. Uma conta com o email por confirmar, criada por exemplo com o endereço errado, não prova que é desse dono.
  - `POST /v1/seguranca/acessos` não muda: dá acesso a uma conta que quem gere os acessos identifica pelo email, e tem de funcionar em instalações sem envio de email, onde ninguém consegue confirmar emails. Quem quer chegar ao dono do email usa o convite.
  - Email sem conta: cancela um convite pendente para o mesmo email, cria o convite e envia o link. Substituir exige também que o perfil do convite pendente caiba no autor; se não couber, responde 403 e nada muda. Assim, quem não pode cancelar um convite (por exemplo, um de Administrador) também não o cancela indirectamente com outro convite.
- **Dar um acesso cancela os convites pendentes.** Sempre que um utilizador recebe acesso a uma empresa (`POST /v1/seguranca/acessos`, `POST /v1/seguranca/convites` a uma conta existente, ou a aceitação de outro convite), os convites `Pendente` para o email dele nessa empresa passam a `Cancelado`, na mesma transacção: a operação lê-os depois do bloqueio e grava-os pelo `SaveChanges`, para cada cancelamento ficar na Auditoria (revisto pela [especificação da Auditoria](2026-12-01-auditoria-design.md), secção 5). Um convite pendente nunca serve, assim, para repor ou subir privilégios depois de o acesso ter sido dado e retirado. Esta regra acrescenta-se ao `POST /v1/seguranca/acessos` do sub-projecto 3.
  - Dar um acesso bloqueia antes a linha do perfil Administrador da empresa, como a criação de convites, e só então procura os pendentes.
  - Nos caminhos autenticados (`POST /v1/seguranca/acessos` e `POST /v1/seguranca/convites` a uma conta existente), os perfis dos convites a cancelar também têm de caber no autor. Se algum não couber, responde 403 e nem dá o acesso nem cancela nada. Assim, quem não pode cancelar um convite de Administrador também não o cancela dando um acesso menor à mesma pessoa.
- `DELETE /v1/seguranca/convites/{id}` e `POST /v1/seguranca/convites/{id}/reenviar` exigem que o perfil do convite caiba no autor. O reenvio só se aplica a convites `Pendente`, expirados ou não.
- `POST /v1/seguranca/convites/aceitar` recebe o token, o nome e a palavra-passe.
  - Lê o convite ignorando o filtro «Empresa», com `AsNoTracking`, e grava num âmbito novo com a empresa do convite activa (ADR 0015).
  - Convite cancelado, aceite ou expirado, ou perfil apagado: 409.
  - Email sem conta: cria o utilizador (`EmailConfirmado = true`) e o acesso com o perfil do convite, marca o convite como `Aceite` e devolve os tokens.
  - Email que entretanto ganhou conta, com o email confirmado: dá o acesso a essa conta, marca o convite como `Aceite` e responde 200 sem tokens, a pedir que entre com a conta que já tem. O email confirmado prova que o dono da conta é o dono do email que recebeu o link. O `EmailConfirmado` da conta não muda.
  - Email que entretanto ganhou conta, com o email por confirmar (por exemplo, uma conta criada pelo administrador da instalação): responde 409 e o convite fica `Pendente`. A mensagem pede que entre na conta, confirme o email (`POST /v1/seguranca/eu/email/confirmar`) e volte a abrir o link. Assim, quem é dono de um email nunca dá acessos nem confirma o email de uma conta que outra pessoa criou com esse endereço, por exemplo por engano.
  - Uma conta que já tem acesso à empresa não encontra o convite pendente: o acesso foi dado por uma das vias que cancelam os convites pendentes, e a aceitação responde 409 (convite cancelado).
  - A gravação do `Estado` usa a `Versao` do convite lido: um convite cancelado, substituído ou cancelado por um acesso dado entretanto dá conflito e responde 409. Se a aceitação gravar primeiro, o acesso dado em simultâneo falha no índice único `IX_Acesso_Empresa_Utilizador` e responde 409.
  - **Quem enviou o convite tem de ter direito (#106).** Antes de dar o acesso, confere-se que quem convidou (`ConvidadoPorId`) ainda tem acesso à empresa e que o perfil do convite cabe nas permissões dele. Se não, responde 409 «Quem enviou o convite já não o pode dar.» e nada muda: o convite fica `Pendente` e não se cria conta. Assim, quem perdeu o direito de dar um perfil não o dá por um convite que ficou por aceitar. Esta regra não confere se o convidante está activo: fica em aberto.

**Corridas apanhadas por índices únicos.** Em todos os fluxos deste sub-projecto, uma gravação que falhe por um índice único conhecido responde 409, nunca 500. São os casos `IX_Utilizador_EmailNormalizado` (dois registos ou aceitações com o mesmo email), `IX_Acesso_Empresa_Utilizador` (um acesso dado ao mesmo tempo por outra via) e `(Pais, NumeroFiscal)`. A transacção desfaz-se por inteiro e o convite fica como estava.

### Recuperação da palavra-passe

- `POST /v1/seguranca/autenticacao/recuperar` recebe o email e responde sempre 202. Só envia o link se o utilizador existir, estiver activo e tiver o email confirmado.
- `POST /v1/seguranca/autenticacao/redefinir` recebe o `Id` do utilizador, o token e a palavra-passe nova.
  - Token inválido, expirado ou já usado: 400. Palavra-passe que não cumpre as regras do sub-projecto 3: 400.
  - Define a palavra-passe, desliga o `MudarPalavraPasse`, desbloqueia a conta (fim do bloqueio e falhas a zero) e muda o carimbo, por isso as outras sessões terminam.
  - Envia o aviso de palavra-passe mudada e responde 204. A pessoa entra de novo.

### Confirmação de email

- `POST /v1/seguranca/eu/email/confirmar`: envia o link a quem tem o email por confirmar. Com o email já confirmado: 409.
- `POST /v1/seguranca/autenticacao/confirmar-email` recebe o `Id` do utilizador e o token, liga o `EmailConfirmado` e responde 204. Token inválido ou expirado: 400.

### Avisos de segurança (R8)

Enviam-se só para emails confirmados:

| Acontecimento | Aviso |
|---|---|
| A própria pessoa muda a palavra-passe (`POST /v1/seguranca/eu/palavra-passe`) | Palavra-passe mudada |
| Recuperação concluída | Palavra-passe mudada |
| Redefinição pelo IT (`PUT /v1/seguranca/acessos/{id}/palavra-passe`) ou pelo administrador da instalação (`PUT /v1/seguranca/utilizadores/{id}/palavra-passe`) | Palavra-passe redefinida, com o nome de quem a redefiniu |
| Acesso dado a uma conta existente (`POST /v1/seguranca/acessos` ou `POST /v1/seguranca/convites`) | Acesso recebido, com o nome da empresa e do perfil |

O aviso de redefinição pelo administrador da instalação é a forma de o dono da conta dar pelo caminho de recuperação que o sub-projecto 3 deixou documentado como intencional.

## 7. Envio de email

- **Interface:** `IEnviadorEmail.EnviarAsync(MensagemEmail mensagem, CancellationToken ct)`. Uma `MensagemEmail` tem destinatário, assunto, texto e HTML. Uma distro pode registar outra implementação.
- **Implementação por omissão:** `EnviadorEmailSmtp`, com MailKit 4.18 (MIT) e a configuração da secção 4.
- **Modelos:** um por tipo de email (link de registo, aviso de conta existente, convite, acesso recebido, recuperação, confirmação de email, palavra-passe mudada, palavra-passe redefinida), escritos em C#, em português, com texto e HTML. Não há motor de modelos: o Razor não é compatível com AOT. Os valores vindos de utilizadores (nomes de pessoas e de empresas) são codificados para HTML, para ninguém injectar HTML ou links num email.
- **Fila:** os endpoints põem a mensagem num `Channel` em memória, limitado a 1 000 mensagens, e um `BackgroundService` envia-as.
  - As respostas não esperam pelo envio, por isso o tempo de resposta não revela se um email existe (R7).
  - Com a fila cheia, a mensagem nova descarta-se e regista-se no log.
  - Uma falha de envio regista o tipo de email e o erro, sem o endereço, sem o conteúdo e sem tokens. O envio não se repete sozinho; a pessoa pede de novo.
  - Num reinício, as mensagens por enviar perdem-se.
- **Kit de testes:** o `Simansoft.SiGestao.Testing` ganha um contentor Mailpit (imagem `axllent/mailpit`, MIT) que recebe por SMTP e mostra as mensagens por HTTP, para os testes e para as demonstrações.

## 8. Limitador de pedidos

Com o `AddRateLimiter` do ASP.NET Core.

| Política | Onde | Limite |
|---|---|---|
| `publico` | Os endpoints anónimos que não são de entrada: `recuperar`, `redefinir`, `confirmar-email`, `registo`, `registo/concluir`, `convites/aceitar` | 10 pedidos por minuto por IP, janela fixa |
| `autenticacao` | `entrar` e `renovar` | 60 pedidos por minuto por IP, janela fixa. É mais alto porque num escritório todos os postos saem muitas vezes pelo mesmo IP (NAT) e entram à mesma hora; contra quem tenta adivinhar palavras-passe há o bloqueio por conta (5 falhas, 15 minutos) e a política `falhas-entrada` |
| `falhas-entrada` | `entrar`, contando só as entradas falhadas | 20 falhas por hora por IP, janela deslizante. Ao chegar ao limite, `entrar` responde 429 a esse IP, sem verificar as credenciais, até a janela libertar falhas |
| `registos-concluidos` | `registo/concluir`, contando só os registos concluídos com sucesso | `Identidade:RegistosPorIpPorDia` (5 por omissão) por IP, em 24 horas, janela deslizante. Ao chegar ao limite, responde 429 sem criar nada |
| `envio-email-publico` | Os fluxos anónimos que enviam emails: `registo` e `recuperar`, pelo email de destino normalizado | 3 por hora por email. Ao passar o limite, responde 429 |
| `envio-email-autenticado` | Os fluxos autenticados que enviam emails: `convites`, `convites/{id}/reenviar` e `acessos` (quando há envio, pelo aviso de acesso recebido), por empresa activa e email de destino normalizado; `eu/email/confirmar`, pelo `Id` do utilizador | 3 por hora por chave, num contador separado do anterior. Como a chave inclui a empresa (ou o próprio utilizador), uma empresa só gasta o seu limite: nem outra empresa nem quem se regista e cria uma empresa nova consegue impedir uma empresa de convidar alguém, nem uma pessoa de confirmar o seu email. Verifica-se antes da operação. Nos fluxos que só existem para enviar o email (`eu/email/confirmar`, convite a quem não tem conta, reenvio), passar o limite responde 429 e nada muda. Nos que dão um acesso (`acessos` e convite a uma conta existente), o acesso é dado na mesma e só o aviso não se envia; o log regista-o, sem o endereço |

- Ao passar o limite, a resposta é 429, com `Retry-After` e `ProblemDetails`.
- Os limites por email aplicam-se dentro do endpoint, com um `PartitionedRateLimiter` em memória para cada um dos dois contadores, porque o email vem no corpo do pedido. Aplicam-se quer o email exista quer não, por isso não revelam nada. Os dois contadores são separados, para os pedidos anónimos nunca gastarem o limite dos fluxos autenticados, e o autenticado parte pela empresa (ou pelo utilizador), para uma empresa nunca gastar o limite de outra. Uma pessoa pode, assim, receber convites de várias empresas, até 3 por hora de cada; quem quisesse multiplicar isto teria de registar várias empresas, o que já está limitado por IP e por email.
- **Falhas de entrada por IP** (`falhas-entrada`): trava a pulverização de palavras-passe, em que se experimenta a mesma palavra-passe em muitas contas, uma tentativa por conta, sem bloquear nenhuma. Aplica-se dentro do endpoint, com um contador próprio em memória (`ContadorFalhasEntrada`), porque os limitadores do .NET não devolvem autorizações numa janela deslizante. Por IP, o contador guarda as falhas da última hora e as entradas em curso, sob um bloqueio por IP:
  - **antes** de verificar as credenciais, reserva um lugar: se as falhas da última hora mais as entradas em curso já chegam a 20, responde 429 sem verificar nada; caso contrário, conta mais uma entrada em curso;
  - depois de uma entrada falhada (palavra-passe errada, utilizador inexistente, inactivo, sem palavra-passe ou bloqueado), a reserva passa a falha, com a hora;
  - depois de uma entrada com sucesso, a reserva é devolvida e nada fica a contar. Os postos legítimos atrás do mesmo IP, que raramente falham, só ocupam lugar durante a verificação;
  - em qualquer outro desfecho (pedido cancelado pelo cliente, excepção da base de dados, tempo esgotado, erro 500), a reserva é devolvida, num `try/finally`, para nunca ficar presa;
  - a reserva passa a falha logo que o resultado da verificação é conhecido, antes de se escrever a resposta. Assim, fechar a ligação de propósito não evita a contagem: quem a fecha antes de haver resultado não fica a saber nada.

  Como a reserva vem antes da verificação, pedidos em paralelo não passam do limite: com 19 falhas na última hora, de 60 tentativas em simultâneo só uma é verificada. Um IP faz assim no máximo cerca de 480 tentativas falhadas por dia, em vez de 86 000. As entradas de IP sem falhas nem tentativas em curso apagam-se; acima de 100 000 IP no contador, descartam-se as mais antigas.
- **Registos concluídos por IP** (`registos-concluidos`): trava quem regista muitas empresas a partir de um IP, por exemplo com um domínio que aceita qualquer endereço, para multiplicar os convites ou ocupar números fiscais. Usa o mesmo contador com reserva da política `falhas-entrada`, com o desfecho invertido:
  - antes de criar o utilizador e a empresa, reserva um lugar; se os registos das últimas 24 horas mais os registos em curso já chegam ao limite, responde 429 sem criar nada;
  - quando a transacção do registo confirma, a reserva passa a registo, com a hora;
  - em qualquer outro desfecho (token inválido, 409, cancelamento, excepção), a reserva é devolvida num `try/finally`.

  O limite configura-se em `Identidade:RegistosPorIpPorDia` (5 por omissão). Uma instalação onde, por exemplo, um gabinete de contabilidade registe muitas empresas de clientes a partir da mesma rede sobe o valor, ou cria as empresas pelo administrador da instalação.
- Os contadores ficam em memória, um conjunto por instância.
- **Chave «por IP»:** em IPv4, o endereço; em IPv6, o prefixo /64, porque um só cliente costuma ter um /64 inteiro e podia mudar de endereço em cada pedido para contornar os limites. Vale para `publico`, `autenticacao`, `falhas-entrada` e `registos-concluidos`. Um IPv4 mapeado em IPv6 (`::ffff:a.b.c.d`) conta como IPv4.
- O IP é o da ligação. Atrás de um proxy, a distro chama `UseForwardedHeaders` e só aceita o `X-Forwarded-For` dos proxies listados; na Comunidade, em `ProxiesConfiaveis`.
- **Ponto de extensão para CAPTCHA:** um filtro de endpoint opcional nos endpoints `entrar`, `registo` e `recuperar`, que uma distro pode registar sem mudar a base. Em `entrar`, corre antes da reserva da política `falhas-entrada`.

## 9. Rotas por módulo (ADR 0022)

- Todas as rotas seguem `/v1/{modulo}/{recurso}…`, sem excepções.
- O módulo é o nome da área, em minúsculas e sem acentos. A plataforma usa `seguranca`, como a área de Segurança do V1; os módulos de negócio usam o seu nome (por exemplo, `/v1/gestao/vendas`, `/v1/rh/funcionarios`), e o que vem depois do prefixo decide-se na especificação de cada módulo.
- No OpenAPI, cada endpoint tem a etiqueta «Módulo — Recurso», por exemplo «Segurança — Perfis».
- **Revisão do sub-projecto 3** (só muda a rota; o comportamento fica igual):

| Antes | Depois |
|---|---|
| `/v1/autenticacao/entrar`, `/v1/autenticacao/renovar` | `/v1/seguranca/autenticacao/entrar`, `…/renovar` |
| `/v1/eu`, `/v1/eu/palavra-passe` | `/v1/seguranca/eu`, `/v1/seguranca/eu/palavra-passe` |
| `/v1/instalacao/utilizadores…` | `/v1/seguranca/utilizadores…` |
| `/v1/instalacao/empresas` | `/v1/seguranca/empresas` |
| `/v1/empresa` | `/v1/seguranca/empresas/actual` |
| `/v1/permissoes`, `/v1/perfis…`, `/v1/acessos…` | `/v1/seguranca/permissoes`, `/v1/seguranca/perfis…`, `/v1/seguranca/acessos…` |
| `/v1/autenticacao/externo` (3c) | `/v1/seguranca/autenticacao/externo` |

A especificação do sub-projecto 3 já está actualizada neste pull request.

## 10. Dados fictícios, distro e testes

### Dados fictícios (cenário `Demonstracao`)

- Os utilizadores de demonstração ficam com `EmailConfirmado = true`.
- A primeira empresa fixa ganha um convite `Pendente` para `convidado@exemplo.test`, com o perfil «Consulta», feito pelo Administrador dessa empresa, que expira 7 dias depois de semear.

### Distro Comunidade

- Migração `AutoRegisto`, em cada provedor: coluna `EmailConfirmado` e tabela `Convite`.
- Lê `ProxiesConfiaveis` e chama `UseForwardedHeaders`.
- O guia de demonstração mostra como correr o Mailpit e apontar-lhe o `Email:Smtp`.

### Testes

| Projecto | Tipo | O que prova |
|---|---|---|
| `Core.Tests` | Integração, nos dois SGBD | `Convite`: índice; apagar o perfil põe o `PerfilId` a nulo nos convites aceites e cancelados, com o `EmpresaId` intacto; um só pendente por empresa e email, também com dois convites em simultâneo para o mesmo email; perfil com convite pendente não se apaga |
| `Api.Tests` | Integração, nos dois SGBD, com Mailpit | **Registo:** os dois passos; o 6.º registo concluído em 24 horas a partir do mesmo IP responde 429 sem criar nada, registos falhados (409, token inválido, excepção) não contam, e com o valor configurado a 10 o 6.º passa; com 4 registos e 10 conclusões em simultâneo, só uma cria a empresa; email com conta (aviso sem token); `(Pais, NumeroFiscal)` repetido (409); token expirado (400); auto-registo desligado (404). **Convites:** criar; substituir o pendente; listar com estados, incluindo «Expirado»; cancelar; reenviar; aceitar; expirado ou cancelado (409); email que entretanto ganhou conta: com o email confirmado recebe o acesso, por confirmar dá 409 e o convite fica pendente, e a aceitação nunca muda o `EmailConfirmado` de uma conta existente; conta a quem já foi dado acesso (409, convite cancelado); dar um acesso menor a quem tem um convite de Administrador pendente, sem o perfil Administrador (403, nada muda); apagar um perfil ao mesmo tempo que se cria um convite com ele (serializado, sem convite órfão); convite substituído durante a aceitação (409); substituir um convite cujo perfil não cabe no autor (403, nada muda); dar um acesso cancela os convites pendentes desse email na empresa, e quem retira o próprio acesso já não sobe a Administrador com um convite antigo (409); corrida no índice único do email ou do acesso (409, sem 500); conta existente com o email confirmado recebe o acesso; conta existente com o email por confirmar recebe um convite pendente e não o acesso; convidar uma conta que já tem acesso à empresa responde 409, confirmada ou não, e não cria convite; um convite para uma conta com o email por confirmar e um `POST /v1/seguranca/acessos` para a mesma conta, em simultâneo, nunca deixam um acesso e um convite pendente; «sem escalada» (403); perfil apagado (409). **Recuperação:** só envia a emails confirmados; o token serve uma vez; desbloqueia; termina as sessões. **Confirmação de email.** **Avisos de segurança**, incluindo a redefinição pelo administrador da instalação, com o nome do autor. **Configuração:** sem envio disponível, 503; com um `IEnviadorEmail` de teste registado e sem `Email:Smtp`, os fluxos de email funcionam; com envio disponível e sem `Email:Remetente:Endereco` ou `Email:UrlCliente`, o host não arranca. **Limite de avisos:** o 4.º `POST /v1/seguranca/acessos` numa hora para o mesmo email dá o acesso mas não envia o aviso; 3 pedidos anónimos de `recuperar` para um email não impedem convidar nem dar acesso a essa pessoa; o 4.º convite numa hora para um email sem conta responde 429; 3 convites de outra empresa para o mesmo email não impedem esta empresa de convidar, e não impedem a pessoa de pedir a confirmação do seu email. **Limitador:** 429 por IP nas duas políticas (`publico` ao 11.º pedido por minuto, `autenticacao` ao 61.º) e por email; `falhas-entrada`: 20 entradas falhadas de um IP fazem a 21.ª tentativa responder 429 sem verificar as credenciais, mesmo com a palavra-passe certa; entradas com sucesso não contam; com 19 falhas, de 60 tentativas em simultâneo só uma é verificada e as outras respondem 429; um pedido cancelado a meio e uma excepção da base de dados durante a verificação devolvem o lugar, e o IP continua a entrar; dois endereços IPv6 do mesmo /64 partilham os limites, e um IPv4 mapeado em IPv6 conta como o IPv4; com um filtro de CAPTCHA registado, `entrar` passa por ele. **Envio:** com um `IEnviadorEmail` que bloqueia, os endpoints respondem na mesma. **Emails:** um nome com HTML chega codificado. **Logs:** sem tokens nem endereços de email |
| `Testing.Tests` | Integração | O contentor Mailpit arranca, recebe uma mensagem por SMTP e devolve-a pela API |
| `Comunidade.Tests` | Integração, nos dois SGBD | A migração `AutoRegisto` aplica-se; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações; `semear` grava o convite pendente; o OpenAPI tem todas as rotas debaixo de `/v1/seguranca` e as etiquetas «Módulo — Recurso» |

## 11. Documentação

**Neste pull request:** esta especificação; ADR 0021 (auto-registo, convites e email) e 0022 (rotas por módulo); rotas revistas na especificação do sub-projecto 3; glossário com os termos novos; `ROADMAP.md`.

**Na implementação** (etapa do `documentador`):

- `docs/guias/api.md`: registo, convites, recuperação, confirmação, códigos 202, 404, 429 e 503, e rotas por módulo;
- `docs/guias/criar-uma-distro.md`: configuração `Email`, `Identidade:AutoRegisto`, `UseForwardedHeaders` e `ProxiesConfiaveis`, e como trocar o `IEnviadorEmail`;
- `docs/guias/testes.md`: o contentor Mailpit;
- `docs/guias/convencoes.md`: rotas `/v1/{modulo}/{recurso}` e etiquetas do OpenAPI.

## 12. Critérios de aceitação

1. `dotnet build` passa com avisos como erros, sem supressões de avisos `IL2xxx` ou `IL3xxx`, com o MailKit no projecto `Api`.
2. Existem testes, verdes nos dois SGBD, para cada linha de `Api.Tests` e de `Core.Tests` da secção 10.
3. A migração `AutoRegisto` aplica-se em PostgreSQL 19 e em SQL Server 2025; `HasPendingModelChanges()` é falso e o `VerificadorModelo` não encontra violações.
4. Com o Mailpit e o auto-registo ligado: `POST /v1/seguranca/registo` entrega um email com um link, e `POST /v1/seguranca/registo/concluir` com esse token cria a empresa e devolve tokens que servem para `GET /v1/seguranca/eu`.
5. Todas as rotas da API seguem `/v1/{modulo}/{recurso}`, e o OpenAPI tem as etiquetas «Módulo — Recurso».
6. Nenhum token, palavra-passe ou endereço de email aparece nos logs capturados pelos testes, e a palavra-passe SMTP não está em nenhum ficheiro versionado.
7. As dependências novas (MailKit, MimeKit, BouncyCastle.Cryptography) têm licença MIT e estão em `Directory.Packages.props`.
8. `dotnet format --verify-no-changes` passa.
9. Os ADR 0021 e 0022 estão aceites; o glossário tem os termos novos; os guias da secção 11 estão actualizados.
10. Nenhuma definição do repositório no GitHub foi alterada e nenhum pacote foi publicado.

## 13. Riscos

| Risco | Mitigação |
|---|---|
| Os limites ficam em memória: valem por instância e perdem-se num reinício | Chega para uma instância; limites partilhados ficam para quando houver várias instâncias com abuso |
| A fila de emails em memória perde-se num reinício | A pessoa pede de novo; os links e os avisos não são críticos para a consistência dos dados |
| Proxy mal configurado: todos os pedidos parecem vir do mesmo IP, ou alguém contorna o limite com um `X-Forwarded-For` falso | Só se aceita o cabeçalho dos proxies listados; o guia de distros explica a configuração |
| Alguém com um email real regista o NUIT de outra empresa | O registo exige um email controlado, e o 409 seguinte avisa o verdadeiro dono; a resolução fica com o administrador da instalação, fora do sistema |
| O Microsoft 365 e o Gmail estão a abandonar a autenticação básica no SMTP | O MailKit suporta OAuth2; configura-se quando um cliente o exigir, ou usa-se um serviço SMTP de envio |
| Os links apontam para `Email:UrlCliente`, que só existe com o cliente da Fase 3 | Até lá, os testes e as demonstrações usam a API e o Mailpit |
| Pulverização de palavras-passe: a mesma palavra-passe experimentada em muitas contas, uma tentativa por conta. O bloqueio por conta não a trava | A política `falhas-entrada` (20 falhas por hora por IP) reduz o ataque a cerca de 480 tentativas por dia por IP, e as palavras-passe têm pelo menos 12 caracteres. Um ataque distribuído por muitos IP continua possível; trava-se com o CAPTCHA, pelo ponto de extensão. Um limite por email não serve, porque cada conta só recebe uma tentativa |
| Um atacante atrás do mesmo IP de um escritório (por exemplo, um posto comprometido) esgota as falhas desse IP e trava a entrada de todo o escritório durante até uma hora | Aceite: o escritório continua com as sessões abertas (`renovar` não conta falhas), e o log regista o IP travado |
| Com o auto-registo ligado e um domínio que aceita qualquer endereço, um atacante regista muitas empresas e multiplica os convites para a mesma vítima, 3 por hora por empresa, enviados do domínio da instalação | A política `registos-concluidos` limita os registos novos a 5 por IP em 24 horas (configurável). Trava o ritmo, não o total: as empresas criadas nos dias anteriores continuam a convidar, por isso um IP acrescenta cerca de 15 convites por hora para a mesma vítima por cada dia de ataque (ao fim de uma semana, cerca de 105 por hora). Este crescimento lento aceita-se. O tecto põe-no o administrador da instalação, que desactiva as contas por trás das empresas abusivas (as sessões terminam no pedido seguinte), ou o CAPTCHA no registo, pelo ponto de extensão, que também trava um ataque a partir de muitos IP. Um tecto global por email de destino não serve, porque voltaria a deixar umas poucas empresas falsas bloquear os convites das verdadeiras |
| Um escritório atrás do mesmo IP que registe muitas empresas legítimas num dia recebe 429 | O valor configura-se em `Identidade:RegistosPorIpPorDia`; o administrador da instalação também cria empresas |
| Os emails podem ir parar ao spam | O guia de distros pede SPF, DKIM e DMARC no domínio do remetente |
| Rotas mudadas no sub-projecto 3 depois de aprovado | Ainda não há implementação nem clientes; a especificação do 3 está actualizada neste pull request |

## 14. Evidência

Provas descartáveis de 2026-11-30, Windows 11 ARM64, SDK 11.0.100, .NET 11.0.0, numa biblioteca com `IsAotCompatible=true` (avisos como avisos):

| Construção | Resultado |
|---|---|
| MailKit 4.18.2: `MimeMessage`, `BodyBuilder` (texto e HTML) e `SmtpClient` (`ConnectAsync` com `StartTlsWhenAvailable`, `SendAsync`) | Sem avisos. O MailKit e o MimeKit 4.18.2 estão marcados como `IsTrimmable` e `IsAotCompatible` para `net10.0` |
| `System.Net.Mail.SmtpClient` | Sem avisos |
| `AddRateLimiter` com uma política de janela fixa partida por IP | Sem avisos |

**Licenças** (nuspec, 2026-11-30): MailKit e MimeKit 4.18.2 com a MIT; o MimeKit depende do `BouncyCastle.Cryptography` 2.7.0 (MIT) e do `System.Security.Cryptography.Pkcs` (Microsoft, MIT).

**V1** (`siGestaoV1`): a API organizava-se por área, em `Controllers/API/Acessos`, `Frota`, `Gestao`, `RH` e `Seguranca`; a instituição (empresa) ficava em `Seguranca`. É a forma que o ADR 0022 retoma.

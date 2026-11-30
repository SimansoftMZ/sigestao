# ADR 0021 — Auto-registo, convites e email

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O ADR `0019-identidade-e-acessos.md` deixou para o sub-projecto 3b o registo público por configuração, os convites, a recuperação da palavra-passe por email e os limites por IP. São fluxos sem autenticação: precisam de provar a posse do email, de não revelar que emails têm conta e de travar abusos. O par `(Pais, NumeroFiscal)` da empresa é único, por isso quem registasse primeiro um número fiscal impedia o verdadeiro dono de o registar. As bibliotecas têm de ser compatíveis com AOT (ADR `0003-aot.md`) e as dependências têm de ter uma das licenças do ADR `0017-licenciamento.md`.

## Decisão

- **Registo em dois passos.** O primeiro passo recebe só o email e envia um link (token da Data Protection, 24 horas). O segundo, com o link, recebe o nome, a palavra-passe e a empresa, e só então cria o utilizador com o email confirmado, a empresa, o perfil Administrador e o acesso. Nada fica por confirmar na base. O registo público liga-se em `Identidade:AutoRegisto`, desligado por omissão.
- **Interruptores.** Convites, recuperação e confirmação de email dependem só de haver envio de email, também sem registo público. Há envio quando está registado um `IEnviadorEmail`, seja o SMTP da base, ligado por `Email:Smtp:Servidor`, seja outro da distro; a disponibilidade não depende do transporte.
- **Convites.** Guardam-se na entidade `Convite`, por empresa: email, perfil, quem convidou, validade de 7 dias e estado (`Pendente`, `Aceite`, `Cancelado`; «Expirado» calcula-se). Há no máximo um pendente por empresa e email; criar um convite bloqueia antes a linha do perfil Administrador da empresa, como o `GestorAcessos`, porque um índice único filtrado não é portável. O link leva um token que aponta para o convite. Quem já tem conta com o email confirmado recebe o acesso directamente. Uma conta com o email por confirmar, quer já exista quando se convida quer apareça antes da aceitação, não recebe o acesso: fica um convite pendente até a conta confirmar o email, porque um convite é para o dono do email. Convidar uma conta que já tem acesso à empresa responde 409: um convite pendente e um acesso nunca existem ao mesmo tempo. Para isso, criar um convite bloqueia a linha do perfil Administrador antes de qualquer verificação, na mesma transacção. `POST /v1/seguranca/acessos` continua a dar acesso a uma conta identificada pelo email, também sem envio de email. Substituir um convite exige que o perfil do pendente também caiba no autor. Dar um acesso, por qualquer via, cancela os convites pendentes desse email nessa empresa, para um convite antigo nunca repor nem subir privilégios; nos caminhos autenticados, os perfis desses convites também têm de caber no autor. Criar convites, dar acessos e apagar perfis partilham o mesmo bloqueio. Uma corrida apanhada por um índice único responde 409. A regra «sem escalada» do ADR 0019 aplica-se a convidar, cancelar e reenviar.
- **Email confirmado.** O `Utilizador` tem `EmailConfirmado`. As contas criadas pelo registo ou pela aceitação de um convite nascem com ele confirmado; aceitar um convite com uma conta que já existe não o altera. Quem é criado pelo administrador da instalação confirma-o com um link, num fluxo autenticado. A recuperação da palavra-passe só envia o link a emails confirmados.
- **Sem enumeração.** Os pedidos que recebem um email (registo e recuperação) respondem sempre 202, quer o email exista quer não. Os emails vão para uma fila em memória com um serviço em segundo plano, por isso a resposta não espera pelo envio e o tempo não revela nada.
- **Envio.** Interface `IEnviadorEmail`, que as distros podem substituir. A implementação por omissão envia por SMTP com MailKit. Os modelos são escritos em C#, com texto e HTML, e os valores vindos de utilizadores são codificados para HTML.
- **Abusos.** Limitador do ASP.NET Core, em memória: 60 pedidos por minuto por IP em `entrar` e `renovar` (postos atrás do mesmo IP entram à mesma hora; o bloqueio por conta trava as tentativas), 10 por minuto por IP nos outros endpoints anónimos e 3 emails por hora por endereço de destino, em dois contadores separados: um para os fluxos anónimos (registo e recuperação), por email; e outro para os autenticados, por empresa e email (convites e o aviso de acesso recebido) ou pelo utilizador (confirmação de email). Assim, os pedidos anónimos nunca gastam o limite dos autenticados, e uma empresa nunca gasta o de outra. Nos fluxos que dão um acesso, passar o limite não impede o acesso: só o aviso deixa de se enviar. Além disso, `entrar` conta só as entradas falhadas por IP, num contador próprio que reserva um lugar antes de verificar as credenciais, para pedidos em paralelo não passarem do limite. A reserva passa a falha logo que se sabe que a entrada falhou e é devolvida em qualquer outro desfecho (sucesso, cancelamento, excepção), para nunca ficar presa. Ao fim de 20 falhas numa hora, esse IP recebe 429 sem verificação das credenciais. Isto trava a pulverização de palavras-passe (a mesma palavra-passe em muitas contas), que o bloqueio por conta não trava, sem travar os postos legítimos atrás do mesmo IP. Com o mesmo contador com reserva, `registo/concluir` conta só os registos concluídos: no máximo 5 por IP em 24 horas, configurável em `Identidade:RegistosPorIpPorDia`, para ninguém registar empresas em massa e multiplicar convites ou ocupar números fiscais. O IP só vem do `X-Forwarded-For` de proxies configurados. Os limites por IP partem pelo endereço em IPv4 e pelo prefixo /64 em IPv6, porque um só cliente costuma ter um /64 inteiro. Sem CAPTCHA; fica um ponto de extensão, um filtro opcional em `entrar`, `registo` e `recuperar`.
- **Avisos de segurança.** Email para endereços confirmados quando a palavra-passe muda ou é redefinida, com quem a redefiniu, e quando se recebe acesso a uma empresa.
- Tokens, palavras-passe e endereços de email nunca se escrevem em logs.

## Alternativas consideradas

- **Criar já e confirmar depois:** rejeitada; ficariam contas e empresas por confirmar, que seria preciso limpar, e um email falso ocuparia um número fiscal até à limpeza.
- **Tudo no mesmo interruptor:** rejeitada; uma instalação sem registo público ficaria sem recuperação por email e sem convites.
- **Um interruptor para cada fluxo:** rejeitada; mais combinações para testar e documentar, sem caso de uso.
- **Convites só no link, sem tabela:** rejeitada; um convite enviado por engano não se cancelaria, e o IT não veria quem ainda não aceitou.
- **Recuperação para qualquer email registado:** rejeitada; um email mal escrito pelo administrador entregaria a recuperação da conta ao dono desse endereço.
- **`System.Net.Mail.SmtpClient`:** rejeitado; a Microsoft desaconselha-o para código novo e não suporta OAuth2.
- **Só o interface, sem implementação:** rejeitado; cada distro repetiria o SMTP, e a Comunidade e os testes precisariam de uma implementação na mesma.
- **Envio dentro do pedido:** rejeitado; o tempo de resposta revelaria se o email existe, e uma falha do SMTP faria falhar o pedido.
- **CAPTCHA (Turnstile, hCaptcha):** rejeitado por agora; depende de um serviço externo e de ligação à Internet, que não servem uma instalação local isolada.

## Consequências

- Os limites e a fila ficam em memória: valem por instância e perdem-se num reinício.
- Os links apontam para `Email:UrlCliente`; até haver cliente (Fase 3), usam-se a API e um servidor SMTP de teste.
- O MailKit traz o `BouncyCastle.Cryptography`; ambos têm licença MIT.
- O OAuth2 no SMTP fica por configurar até um cliente o exigir.
- Um número fiscal registado por quem não é dono resolve-se fora do sistema, pelo administrador da instalação.

## Evidência

Descrita na secção 14 de `docs/especificacoes/2026-11-30-auto-registo-design.md`: numa biblioteca com `IsAotCompatible=true`, o MailKit 4.18.2 (marcado como compatível com AOT para `net10.0`), o `SmtpClient` do .NET e o `AddRateLimiter` não dão avisos; e as licenças do MailKit, do MimeKit e do BouncyCastle são MIT.

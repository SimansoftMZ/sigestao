# ADR 0023 — Passkeys e fornecedores externos

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O ADR `0019-identidade-e-acessos.md` deixou para o sub-projecto 3c as passkeys e os fornecedores externos (Microsoft/Entra, Google, Apple, Facebook). Fixou já que o store cresce por interfaces, que todas as formas de entrar terminam num ponto único de emissão de tokens, que um utilizador pode ter vários fornecedores e que a associação automática exige que o fornecedor garanta o email. O ADR `0021-auto-registo-convites-e-email.md` acrescentou o email confirmado, o registo e os convites. A API serve clientes web e nativos sem cookies, e as bibliotecas têm de ser compatíveis com AOT (ADR `0003-aot.md`).

## Decisão

- **Formas de entrar equivalentes.** Palavra-passe, passkeys e logins externos valem o mesmo. Uma conta pode ficar sem palavra-passe, mas nunca sem nenhuma forma de entrar activa na configuração (um login de um fornecedor desligado não conta); a operação que retira uma bloqueia antes a linha do utilizador. A recuperação por email e a redefinição pelo IT definem sempre uma palavra-passe.
- **Passkeys.** Usa-se o `IPasskeyHandler` do Identity, que devolve o estado do desafio como texto: o servidor protege-o com a Data Protection, entrega-o ao cliente e aceita-o uma só vez. Verificação do utilizador exigida, credencial residente, atestação `none`, ES256 e RS256, no máximo 20 por utilizador. Um contador que não sobe (quando o novo ou o guardado não é zero) recusa a entrada, como manda o WebAuthn.
- **Troca de token com nonce.** A app faz o login no fornecedor e envia o token à API com um nonce que a API emitiu (10 minutos, uso único; aceita-se o SHA-256). Os tokens OIDC validam-se com o `Microsoft.IdentityModel`: metadados e chaves em cache, assinatura, emissor, audiência, validade e nonce.
- **Microsoft.** Aceita qualquer inquilino, incluindo contas pessoais, salvo lista configurada. A chave do login é `{tid}:{oid}`.
- **Facebook.** O login clássico valida-se no Facebook (`debug_token`, emitido há menos de 10 minutos, e `/me` com `appsecret_proof`); o Limited Login do iOS, por OIDC com nonce. O Facebook nunca associa automaticamente nem cria conta: só se associa a uma conta autenticada ou ao aceitar um convite.
- **Associação automática.** Só quando o fornecedor garante o email e a conta com esse email tem o email confirmado. Garantem o email: o Google com `email_verified` num endereço `@gmail.com` ou com `hd` (Workspace) igual ao domínio do email, porque noutros endereços o `email_verified` pode sobreviver a uma mudança de dono; a Apple com `email_verified`; a Microsoft com `xms_edov`. O mesmo critério vale para o registo pelo fornecedor. O email de um login externo pode faltar, e a identidade é sempre a chave do fornecedor. Um login que o utilizador removeu fica marcado como removido e nunca volta a associar-se automaticamente nem a registar: remover diz que essa conta externa já não deve entrar, e só a associação manual, com sessão recente, ou a aceitação de um convite, numa conta nova, a volta a ligar.
- **Registo e convites.** Sem conta e com o auto-registo ligado, entrar com um fornecedor que garante o email devolve um token de registo, que o registo do ADR 0021 aceita sem palavra-passe. A aceitação de um convite aceita um fornecedor em vez da palavra-passe.
- **Sessão recente.** Registar ou apagar uma passkey, associar ou remover um login externo, e definir ou retirar a palavra-passe exigem ter entrado há menos de 10 minutos. O ponto único de emissão guarda o momento da entrada nos tokens, e renovar a sessão copia-o sem o mudar.
- **Configuração.** Cada forma de entrar só fica activa se estiver configurada; os segredos nunca ficam em configuração versionada.

## Alternativas consideradas

- **Palavra-passe sempre obrigatória:** rejeitada; perde a principal vantagem das passkeys e obriga quem entra com um fornecedor a inventar uma palavra-passe.
- **Verificação do utilizador só preferida:** rejeitada; um dispositivo desbloqueado chegaria para entrar numa conta que pode não ter palavra-passe.
- **Métodos de passkey do `SignInManager`:** rejeitados; guardam o estado do desafio num cookie, que uma API para apps nativas não tem.
- **Troca de token sem nonce:** rejeitada; um ID token apanhado podia ser reutilizado até expirar.
- **Fluxo de redirecção no servidor (código de autorização):** rejeitado; a API não tem páginas, e as apps nativas usam os SDK dos fornecedores.
- **Deixar o Facebook para depois:** rejeitada pelo responsável; entra com regras próprias.
- **Só inquilinos Microsoft listados:** rejeitada; excluiria as contas pessoais e obrigaria a configurar cada cliente.
- **Associar automaticamente a contas com o email por confirmar:** rejeitada; uma conta criada com o endereço errado passaria para o dono desse endereço.
- **Acrescentar formas de entrar sem sessão recente:** rejeitada; uma sessão roubada daria acesso permanente à conta.

## Consequências

- O registo de uso único fica em memória: com várias instâncias, um nonce ou um estado podia servir duas vezes dentro da validade.
- Uma conta comprometida num fornecedor que garante o email da conta entra por associação automática, mesmo nunca associada; o aviso de segurança vai para o email confirmado, e remover o login impede que se associe de novo.
- A chave do fornecedor guarda-se em bytes (UTF-8), para a comparação distinguir maiúsculas de minúsculas em qualquer SGBD e collation. As procuras por chave ou por credencial comparam também o comprimento, porque o SQL Server ignora os bytes zero à direita.
- Os logins externos removidos ficam na tabela, porque o índice único do par fornecedor e chave não pode ser filtrado de forma portável.
- Os fornecedores externos precisam de ligação à Internet.
- A Microsoft só se associa automaticamente se a afirmação `xms_edov` estiver configurada no registo da app.
- O `Microsoft.IdentityModel.Protocols.OpenIdConnect` e as suas dependências (MIT) entram no projecto `Api`.
- O kit de testes ganha um emissor OIDC falso e um autenticador de passkeys de software, que as distros também usam.

## Evidência

Descrita na secção 13 de `docs/especificacoes/2026-11-30-passkeys-externos-design.md`: a API de passkeys do Identity do .NET 11 devolve o estado do desafio como texto; o `IPasskeyHandler` e a validação OIDC com o `Microsoft.IdentityModel` 8.23.0 não dão avisos de AOT numa biblioteca; e as licenças são MIT.

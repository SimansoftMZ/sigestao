# Fase 12B do 3c — `facebook-limitado` (Limited Login)

Segunda metade da fase 12 do [índice](2026-12-18-passkeys-externos.md) (P5; secção 7 «Facebook Limited Login»; dúvida 7) da [especificação](../especificacoes/2026-11-30-passkeys-externos-design.md); ADR 0023 e 0028. Assenta na [12A](2026-12-21-facebook.md). Branch `feat/facebook-limitado`. **Dúvida 7 decidida pelo responsável a 2026-12-21 (decisão 1): avança com o `sub` como ASID.**

## Objectivo

O Facebook Limited Login (iOS) entra pelos mesmos três caminhos que o clássico, validado por OIDC com nonce, como a Google e a Apple. Assume que o `sub` do Limited Login é o `id` com âmbito da app do clássico: as duas formas dão o mesmo `LoginExterno` «Facebook». **Fora:** a 503 nos OIDC; modelo, migrações, `Core` e pacotes. Se a Meta não garantir por escrito o mesmo identificador, esta fase pára e volta ao responsável (`FacebookLimitado` muda o `Core`, o `FormaEntrada` e o `GET metodos`).

## Critérios de aceitação

1. Os critérios 1, 2 e 4 da 12A, com o diff desta fase.
2. Os testes abaixo passam em todas as linhas de `Sgbds.Todos`; os da 12A ficam verdes sem mudanças.

## Desenho

- **Como o pedido distingue (decisão 2):** pela forma do token, com o fornecedor «Facebook». Um JWT compacto (`JsonWebTokenHandler.CanReadToken`) segue o OIDC; qualquer outro texto segue o `debug_token` da 12A. Os DTO e as validações dos três endpoints não mudam.
- **Validador:** com o Facebook ligado, um segundo `TokenValidationParameters` (campo próprio, fora do dicionário por `FormaEntrada`): metadados em `https://limited.facebook.com/.well-known/openid-configuration/` (com a barra final, como a Meta publica; o `Registar` aceita o endereço inteiro), emissor `https://www.facebook.com`, audiência o `AppId`, RS256. Daí em diante o caminho OIDC actual: nonce em claro ou SHA-256, uso único, `Chave` = `sub`, `Email` pela regra actual, `EmailGarantido = false`.
- **Erros:** como os outros OIDC (401 ou 400); sem 503.
- **OpenAPI:** a descrição dos três endpoints diz que o Facebook aceita o token de acesso clássico ou o ID token do Limited Login.

## Testes a escrever

Testador. `sub` sempre `Guid.NewGuid().ToString("N")`, emails únicos. O `HostApi.TokenOidc` ganha o caso `"FacebookLimitado"` (emissor `EmissorOidcFalso.EmissorFacebookLimitado`, audiência `"1234567890"`).
- **`ValidadorTokensExternosTests`:** `ValidarAsync_FacebookLimitado_DevolveSubComoFacebook` (`Fornecedor` «Facebook», `EmailGarantido` falso, nonce gasto); `ValidarAsync_FacebookLimitadoRecusado_Nulo` (`Theory`: audiência de outra app, emissor da Google, expirado, sem nonce, nonce de outro pedido, assinado por outra chave).
- **`FacebookTests`** (nos SGBD): `EntrarExterno_FacebookLimitadoComLoginDoClassico_Entra` (associado pelo clássico com `id` = `sub`, entra pelo Limited Login); `Associar_FacebookLimitado_Responde201`; `EntrarExterno_FacebookLimitadoSemLogin_NuncaAssociaNemRegista` (conta confirmada com o email do token, auto-registo ligado: 401, sem linhas); `FacebookLimitado_Logs_SemTokenNemNonce`.

**Membros novos:** o caso `"FacebookLimitado"` do `HostApi.TokenOidc`; nenhum tipo novo na produção.

## Ficheiros a tocar

- `Api/Externos/ValidadorTokensExternos.cs`: os parâmetros do Limited Login e a escolha pela forma do token.
- `Api/Seguranca/AutenticacaoEndpoints.cs`, `LoginsExternosEndpoints.cs`, `ConvitesEndpoints.cs`: descrições do OpenAPI.
- Testes (testador): os acima e `HostApi.cs`.

## Riscos

- **Identidade (dúvida 7):** se o `sub` não for o `id`, a mesma pessoa teria dois logins «Facebook» diferentes e a segunda forma nunca entraria pela primeira; por isso a fase só começa com a confirmação escrita.
- **Segurança:** um JWT de outro fornecedor enviado como «Facebook» falha no emissor e na audiência; um token clássico nunca é JWT. **AOT:** o caminho OIDC já provado. **SGBD:** sem consultas novas.

## Etapas condicionais

- **Revisão de dados: não**, com a confirmação da dúvida 7; **sim**, se a resposta levar a `FacebookLimitado` (e então o plano refaz-se).
- **Documentação: sim.** `criar-uma-distro.md`: `limited.facebook.com` acessível e o `AppId` como audiência; `api.md`: o Limited Login com nonce.

## Decisões para o responsável

1. **Dúvida 7.** Decidido pelo responsável: o `sub` do Limited Login é tratado como o ASID do clássico. A Meta não o diz por escrito, mas o documento de descoberta (`https://limited.facebook.com/.well-known/openid-configuration/`) declara `subject_types_supported: ["pairwise"]`, e a FAQ do Limited Login diz que o ASID vem incluído no token OIDC. O documento de descoberta também confirma o emissor `https://www.facebook.com`, só RS256, e o JWKS em `https://www.facebook.com/.well-known/oauth/openid/jwks/`: a instalação precisa de chegar a `limited.facebook.com` e a `www.facebook.com`. O risco de dois logins para a mesma pessoa, se a Meta mudar, fica documentado no guia.
2. **Distinguir o token.** Recomendação: pela forma (JWT ou não), sem campo novo. Alternativa: um campo `Tipo` nos três DTO, que quebra o contrato do `Api.Contracts`.

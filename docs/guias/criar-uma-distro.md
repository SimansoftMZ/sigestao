# Criar uma distro

## O que é uma distro

Uma distro é um host que referencia os pacotes `Simansoft.SiGestao.*` e acrescenta módulos próprios. O `sigestao-pro` é feito assim, e qualquer outro implementador pode fazer o mesmo. A arquitectura está em [visão geral](../arquitectura/visao-geral.md).

A distro Comunidade, neste repositório, é a referência: copia-se a sua estrutura. Ainda não tem módulos de negócio; tem as entidades da base: a empresa, a numeração e a identidade (utilizadores, perfis e acessos).

## Licença

A distro fica sob AGPL-3.0, salvo acordo de parceiro com a Simansoft. Ver [LICENCIAMENTO.md](../../LICENCIAMENTO.md).

## Passos

1. Escolher os módulos a incluir.
2. Escolher o SGBD (ver [ADR 0028](../adr/0028-sgbd-e-azure.md)): PostgreSQL 19 ou 18, SQL Server 2025, Azure SQL Database ou Azure Database for PostgreSQL.
3. Criar os quatro projectos da distro (ver abaixo).
4. Gerar as migrações, um projecto por provedor (ver [ADR 0007](../adr/0007-migracoes.md)).
5. Configurar o SGBD e a cadeia de ligação.
6. Aplicar as migrações com `migrar`.

## Os quatro projectos

| Projecto | Papel | `IsAotCompatible` | `IsPackable` |
|---|---|---|---|
| `Simansoft.SiGestao.Comunidade.Data` | `DbContext` e modelo, derivados do `SiGestaoDbContext` | `false` | `false` |
| `Simansoft.SiGestao.Comunidade` | Host ASP.NET Core e comandos (`migrar`); projecto de arranque do `dotnet ef` | `false` | `false` |
| `Simansoft.SiGestao.Comunidade.Migrations.PostgreSql` | Migrações do PostgreSQL | `false` | `false` |
| `Simansoft.SiGestao.Comunidade.Migrations.SqlServer` | Migrações do SQL Server | `false` | `false` |

Os quatro projectos não são pacotes: só o `Core`, o `Testing` e o `SampleData` são empacotados (ver [ADR 0006](../adr/0006-pacotes-nuget.md)). A Comunidade refere o `SampleData` para o `semear`. Por isso:

- **`IsAotCompatible=false`:** a distro corre em JIT (ver [ADR 0003](../adr/0003-aot.md) e [ADR 0014](../adr/0014-composicao-do-modelo-de-dados.md)). Os analisadores de AOT e de *trimming* não correm nestes projectos, e não se anota nem suprime nenhum aviso `IL2xxx` ou `IL3xxx`.
- **Sem `[CLSCompliant]`:** o `Directory.Build.props` só põe o atributo nos projectos empacotáveis (`IsPackable` diferente de `false`), porque as regras CLS valem para a API pública dos pacotes (ver [ADR 0011](../adr/0011-interface-e-consumidores.md)). Se o atributo estivesse na distro, a migração gerada (`public partial class ... : Migration`, com `Up(MigrationBuilder)`) daria os avisos CS3009 e CS3001. O código gerado não se edita, por isso o atributo não entra.

## Fusos horários e imagens

A `Empresa` guarda o `Fuso` como identificador IANA (por exemplo, `Africa/Maputo`), e `Empresa.Hoje` usa-o para dar o dia local ([ADR 0018](../adr/0018-numeracao-de-documentos.md)). Por isso o host e a imagem têm de trazer os dados de fusos:

- **Sem `InvariantGlobalization`.** Nenhum projecto da distro o activa. Com ele, no Windows, `Africa/Maputo` não se encontra e a `Empresa` recusa o fuso.
- **Imagens Linux com tzdata.** Usa-se a variante `-extra` da imagem do .NET (por exemplo, `mcr.microsoft.com/dotnet/aspnet:<versão>-<sistema>-chiseled-extra`), e não a *chiseled* sem `-extra`, que não traz tzdata.

Ver a secção 11 da [especificação de numeração](../especificacoes/2026-11-30-numeracao-design.md).

## Ferramenta `dotnet-ef` e migrações

A versão de `dotnet-ef` fica fixada em `.config/dotnet-tools.json` (11.0.0, sem *roll-forward*). Antes do primeiro comando, restaura-se a ferramenta na raiz do repositório:

```
dotnet tool restore
```

O projecto de migrações de cada provedor refere o `Comunidade.Data` e um só provedor. A fábrica de tempo de desenho (`ComunidadeDesignTimeFactory`) recebe o nome do SGBD como primeiro argumento depois de `--` e configura o provedor com `Sgbd.Configurar`. A migração `Inicial` gera-se assim:

```
dotnet ef migrations add Inicial --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql -- PostgreSql
dotnet ef migrations add Inicial --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer -- SqlServer
```

Cada comando cria, na pasta `Migrations` do projecto de provedor:

- `<data>_Inicial.cs` e `<data>_Inicial.Designer.cs`. O dotnet-ef 11 gera a classe `_<data>_Inicial`, com o `_` à frente porque o nome começa por dígitos. As pastas `Migrations` têm `generated_code = true` no `.editorconfig`, por isso os analisadores não as tratam como código escrito à mão.
- `ComunidadeDbContextModelSnapshot.cs`.

Não se editam estes ficheiros. Se o modelo mudar, gera-se outra migração com `dotnet ef migrations add`, com outro nome. A pasta `Migrations` de cada provedor tem só o que o `dotnet ef` gerou.

A coluna `Fuso` da `Empresa` entrou numa migração seguinte, `FusoEmpresa`, com o mesmo comando e o nome trocado:

```
dotnet ef migrations add FusoEmpresa --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql -- PostgreSql
dotnet ef migrations add FusoEmpresa --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer -- SqlServer
```

As empresas que já existiam ficam com `Fuso` vazio. O `Hoje` delas lança excepção até o fuso ser definido com um identificador IANA válido.

A tabela `RegistoAuditoria` entrou numa migração seguinte, `Auditoria`, gerada com o mesmo comando e o nome trocado; ver [Auditoria](#auditoria).

## Configuração: SGBD e cadeia de ligação

O host lê duas chaves obrigatórias (as da Data Protection, opcionais, estão em [API HTTP e OpenAPI](#api-http-e-openapi)):

| Chave | Valores | Em falta ou inválida |
|---|---|---|
| `Sgbd` | `PostgreSql` ou `SqlServer` | O comando sai com código 1 e escreve em português os valores válidos |
| `ConnectionStrings:SiGestao` | Cadeia de ligação do SGBD escolhido | O comando sai com código 1 |

As fontes são, da que prevalece para a que cede:

1. Argumentos `--chave=valor`.
2. Variáveis de ambiente.
3. *User secrets*, só quando o ambiente é `Development` (`ASPNETCORE_ENVIRONMENT=Development`). Fora de `Development` não são lidos.

A cadeia de ligação nunca fica em configuração versionada nem em mensagens de erro. Para a definir por variável de ambiente (PowerShell):

```
$env:Sgbd = "PostgreSql"
$env:ConnectionStrings__SiGestao = "Host=localhost;Database=demo;Username=postgres;Password=<palavra-passe>"
```

Para a guardar em *user secrets* no desenvolvimento local:

```
dotnet user-secrets set "ConnectionStrings:SiGestao" "<cadeia>" --project src/Simansoft.SiGestao.Comunidade
```

> **Atenção:** passar a cadeia como argumento (`--ConnectionStrings:SiGestao=<cadeia>`) deixa-a visível na lista de processos do sistema operativo, para qualquer utilizador que a consulte. Serve para testes; em produção usa-se variável de ambiente ou *user secrets*.

## Email

O envio de email é opcional. Há **envio disponível** quando a instalação tem um `IEnviadorEmail`: o SMTP da base, se houver `Email:Smtp:Servidor`, ou o que a distro registar. Sem envio, os endpoints com `.ExigeEnvioEmail()` respondem 503 (ver [API HTTP](api.md#erros)), e os avisos de segurança não se enviam.

As chaves lêem-se do `IConfiguration` do builder:

| Chave | Por omissão | Notas |
|---|---|---|
| `Email:Smtp:Servidor` | — | Liga o SMTP da base (`EnviadorEmailSmtp`). Sem ela, e sem enviador da distro, não há envio |
| `Email:Smtp:Porta` | 587, ou 465 com `SslTls` | Inteiro de 1 a 65535; outro valor impede o arranque |
| `Email:Smtp:Seguranca` | `StartTls` | `Nenhuma`, `StartTls` ou `SslTls`; outro valor impede o arranque |
| `Email:Smtp:Utilizador` | — | Só se o servidor pedir autenticação |
| `Email:Smtp:PalavraPasse` | — | Segredo: só por variável de ambiente (`Email__Smtp__PalavraPasse`) ou *user secrets* em desenvolvimento |
| `Email:Remetente:Endereco` | — | Obrigatória com envio disponível |
| `Email:Remetente:Nome` | — | Nome que aparece como remetente |
| `Email:UrlCliente` | — | Base dos links nos emails; obrigatória com envio disponível |

- **Arranque.** Com envio disponível, o host não arranca sem `Email:Remetente:Endereco` ou sem `Email:UrlCliente`; a excepção diz qual chave falta. Sem envio, arranca sem elas.
- **Palavra-passe SMTP.** Nunca em configuração versionada nem em argumentos de linha de comandos.
- **Quando se decide.** O envio disponível decide-se no arranque do host, com a configuração e os registos que existem então; mudar a configuração depois não o altera.

### Trocar o `IEnviadorEmail`

A distro regista o seu `IEnviadorEmail` com `AddSingleton` ou `AddScoped`, antes ou depois do `AddSiGestao`. Em qualquer ordem, o da distro ganha ao do siGestão, que se regista com `TryAdd`. Um enviador da distro torna o envio disponível mesmo sem `Email:Smtp:Servidor`; o remetente e o `Email:UrlCliente` continuam obrigatórios.

```csharp
builder.Services.AddSingleton<IEnviadorEmail, MeuEnviadorEmail>(); // antes ou depois do AddSiGestao
```

### Entrega: SPF, DKIM e DMARC

Os emails podem ir parar ao spam. A distro configura no domínio do remetente (`Email:Remetente:Endereco`):

- **SPF:** um registo TXT do domínio com os servidores autorizados a enviar em seu nome, incluindo o do servidor SMTP.
- **DKIM:** o servidor SMTP assina os emails, e a chave pública fica num registo TXT do DNS do domínio. O siGestão não assina.
- **DMARC:** um registo TXT `_dmarc` com a política. Começa-se com `p=none` para ver os relatórios, e passa-se a `quarantine` ou `reject` quando o envio estiver validado.

### Demonstração com Mailpit

Para ver os emails sem um servidor SMTP, corre-se o Mailpit (`axllent/mailpit`; a versão é a do kit de testes, `v1.35.1`). Porta 1025 para o SMTP e 8025 para a interface web, que lista as mensagens:

```
docker run -d --name sigestao-mailpit -p 1025:1025 -p 8025:8025 axllent/mailpit:v1.35.1
$env:Email__Smtp__Servidor = "localhost"
$env:Email__Smtp__Porta = "1025"
$env:Email__Smtp__Seguranca = "Nenhuma"
$env:Email__Remetente__Endereco = "no-reply@exemplo.test"
$env:Email__UrlCliente = "https://app.exemplo.test"
```

- **Só para demonstração.** O Mailpit não tem TLS nem autenticação, e as mensagens ficam legíveis por quem chegar à porta 8025. `Seguranca=Nenhuma` nunca vai para produção, onde se usa o SMTP do fornecedor com `StartTls` ou `SslTls`.
- **Links.** Os links apontam para `Email:UrlCliente`, que a Comunidade não serve; copia-se o token da mensagem.
- **Teste.** O teste de ponta a ponta do registo (`RegistoMailpitTests`) usa este mesmo contentor; ver [testes](testes.md#mailpit-na-comunidade).

## Auto-registo

O registo público (ver [API HTTP](api.md#registo-público)) liga-se por configuração, e vem desligado:

| Chave | Por omissão | Notas |
|---|---|---|
| `Identidade:AutoRegisto` | `false` | `true` liga `POST /v1/seguranca/registo` e `POST /v1/seguranca/registo/concluir`. Desligado, as duas rotas respondem 404 e não aparecem no OpenAPI, e a entrada com um fornecedor externo não oferece o registo (responde 401 em vez de 202). Um valor que não seja `true` nem `false` impede o arranque |
| `Identidade:RegistosPorIpPorDia` | `5` | Máximo de registos concluídos por IP em 24 horas. Inteiro maior que zero; outro valor impede o arranque |

```
$env:Identidade__AutoRegisto = "true"
```

- **Arranque.** As duas chaves lêem-se no arranque, como as do `Email`: mudá-las exige reiniciar o host. A excepção diz a chave que está errada.
- **Envio de email.** O pedido do link precisa de envio disponível (ver [Email](#email)): sem ele, `registo` responde 503. A conclusão não depende do envio, mas o token só se obtém pelo link, que sai por email.
- **Limite por instância.** O limite de registos concluídos está em memória, como os outros: vale por instância e perde-se num reinício. Atrás de um proxy, o IP é o do proxy; ver [Proxy e limites de pedidos](#proxy-e-limites-de-pedidos).
- **Subir o limite.** Uma instalação onde, por exemplo, um gabinete de contabilidade registe empresas de clientes a partir da mesma rede sobe `Identidade:RegistosPorIpPorDia`, ou cria as empresas pelo administrador da instalação.
- **Data Protection.** O token do link é protegido pela Data Protection, e vale a regra das chaves partilhadas de [API HTTP e OpenAPI](#api-http-e-openapi).

## Formas de entrar

A palavra-passe está sempre disponível. As outras formas ligam-se por configuração, e vêm desligadas. As chaves lêem-se no arranque, como as do `Email`, e cada uma está descrita na secção 4 da [especificação de passkeys e fornecedores externos](../especificacoes/2026-11-30-passkeys-externos-design.md#4-configuração):

| Chave | Valores | Liga |
|---|---|---|
| `Identidade:Passkeys:Dominio` | Nome DNS em minúsculas, o RP ID, por exemplo `exemplo.co.mz` | As chaves de acesso (passkeys); precisa de `Origens` |
| `Identidade:Passkeys:Origens` | Lista de origens (`:0`, `:1`, …) | As chaves de acesso; obrigatória com `Dominio` |
| `Identidade:Externos:Google:ClientIds` | Lista de client IDs | Entrada com Google |
| `Identidade:Externos:Apple:ClientIds` | Lista de bundle IDs e Services IDs | Entrada com Apple |
| `Identidade:Externos:Microsoft:ClientId` | GUID | Entrada com Microsoft |
| `Identidade:Externos:Microsoft:Inquilinos` | Lista de GUID | Inquilinos aceites; vazia ou ausente, qualquer inquilino, incluindo contas pessoais |
| `Identidade:Externos:Facebook:AppId` | Só dígitos | Entrada com Facebook; precisa de `AppSecret` |
| `Identidade:Externos:Facebook:AppSecret` | Segredo | Idem; ver abaixo |
| `Identidade:Externos:Facebook:VersaoGraph` | `v<dígitos>.<dígitos>`; por omissão `v27.0` | Versão da Graph API dos pedidos ao Facebook; opcional. Só se lê com o `AppId` e o `AppSecret` configurados |

Regras de validação, todas no arranque:

- **Valor inválido impede o arranque.** A excepção diz a chave, por exemplo «O valor de Identidade:Passkeys:Dominio tem de ser um nome DNS em minúsculas.».
- **Lista vazia conta como ausente.** Uma lista sem elementos equivale a não a ter. Uma lista escrita como valor único, sem `:0`, ou com um elemento vazio, é erro.
- **`Dominio`** tem de ser um nome DNS em minúsculas.
- **`Origens`** só existem com `Dominio`, e não podem ficar vazias com ele. Cada origem é:
  - `https://host[:porta]` canónica: sem barra final, caminho ou query, sem a porta 443 (que é a omissão), com o host em minúsculas e sem utilizador (`utilizador@`). O host tem de ser o `Dominio` ou um subdomínio dele; ou
  - `android:apk-key-hash:` seguido de base64url.
- **GUID** no formato D, com hífenes, em `Microsoft:ClientId` e em cada `Inquilinos`. Inquilinos sem `ClientId` é erro.
- **Facebook:** `AppId` e `AppSecret` vêm os dois ou nenhum. Com eles, o `VersaoGraph`, se existir, tem de ser `v<dígitos>.<dígitos>`; fora desse formato, o arranque falha com a chave na mensagem.

**Chaves de acesso.** `Identidade:Passkeys:Dominio` é o RP ID: o domínio em que o cliente cria e usa as chaves. `Identidade:Passkeys:Origens` lista as origens que o servidor aceita nas cerimónias; uma origem fora da lista responde 400 «A chave de acesso não foi aceite.» no registo e 401 na entrada; nos dois casos fica um aviso no log, sem a origem. Na entrada, um `Dominio` que não é o do navegador ou da app faz a asserção falhar, e o log diz «asserção recusada». Para o navegador e a app aceitarem o domínio, este publica a associação: `assetlinks.json` para Android e, em iOS, o domínio associado da app.

**Várias instâncias.** Os estados de uso único das chaves de acesso, o do registo e o da entrada, ficam em memória, por instância: um estado usado numa instância pode voltar a ser usado noutra, nos 5 minutos da validade. As chaves da Data Protection têm de ser partilhadas por todas as instâncias (ver [API HTTP e OpenAPI](#api-http-e-openapi)); senão, um estado emitido por uma instância responde 400 (registo) ou 401 (entrada) noutra.

**`AppSecret` fora da configuração versionada.** Nunca no `appsettings`, nem como argumento da linha de comandos. Define-se por variável de ambiente, como o `Email:Smtp:PalavraPasse`, ou em *user secrets* no desenvolvimento. A API não o devolve (nem o `GET metodos`), e o `ToString` das opções não o mostra.

```
$env:Identidade__Externos__Facebook__AppId = "123456789012345"
$env:Identidade__Externos__Facebook__AppSecret = "<segredo>"
```

**Fornecedores externos (Google, Apple e Microsoft).** Os client IDs são os que a instalação aceita: um ID token com outro `aud`, ou com um emissor que não seja o do fornecedor, é recusado. O nonce que o cliente pede antes do login (ver [API HTTP](api.md#nonce-de-fornecedor-externo)) só existe se houver pelo menos um fornecedor configurado.

- **Microsoft e inquilinos.** `Identidade:Externos:Microsoft:Inquilinos` é a lista de GUID dos inquilinos aceites, e cada token traz o seu `tid`. Com a lista vazia ou ausente, aceita-se qualquer inquilino, incluindo as contas pessoais da Microsoft. Com inquilinos, só esses; um `tid` fora da lista é recusado.
- **Metadados e chaves.** O servidor tem de chegar, por HTTPS, aos metadados `https://accounts.google.com/.well-known/openid-configuration`, `https://appleid.apple.com/.well-known/openid-configuration` e `https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration`, e às chaves (`jwks_uri`) que eles indicam. Sem isso, nenhum token desses fornecedores se valida: a resposta é 503, com um aviso no log que diz o fornecedor e o tipo do erro, sem o URI. Com o Facebook configurado, somam-se os metadados do Limited Login e as chaves do Facebook, ver [Facebook Limited Login](#facebook-limited-login-ios). A palavra-passe e as chaves de acesso não dependem disto.
- **Cliente HTTP `Simansoft.SiGestao.Externos`.** `AddSiGestao` regista este cliente nomeado para esses pedidos. É aqui que a distro configura proxy ou handler. Só se aceitam endereços `https`: um endereço `http` faz a validação falhar. Este cliente tem timeout de 10 segundos e limite de 256 KiB por resposta, e esses valores valem também para os metadados e as chaves OIDC dos outros fornecedores. Não escreve logs de pedidos: o URI do Facebook leva o token.
- **Nota.** A entrada com fornecedor (fase seguinte) vai ler também a afirmação opcional `xms_edov` da Microsoft. Esta fase não a lê.

Exemplo de proxy de saída no cliente nomeado:

```csharp
builder.Services.AddHttpClient("Simansoft.SiGestao.Externos")
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { Proxy = new WebProxy("http://proxy.exemplo.test:8080") });
```

### Facebook clássico

- **Rede de saída.** O servidor tem de chegar por HTTPS a `graph.facebook.com`, que é onde a validação do token faz `debug_token` e `/me`, na versão configurada. Sem essa saída, o login com o token clássico do Facebook responde 503 «O fornecedor não respondeu. Tente de novo dentro de momentos.», e a associação e o convite com esse token também. O aviso no log diz o tipo do erro, sem o URI. O Limited Login não usa o Graph.
- **Versão.** Por omissão, `v27.0`. Subir a versão não exige nova versão do pacote: basta `Identidade:Externos:Facebook:VersaoGraph`.
- **Cliente HTTP.** Os pedidos ao Graph usam o cliente `Simansoft.SiGestao.Externos` acima, com timeout de 10 segundos e limite de 256 KiB por resposta.

**Par `AppId`/`AppSecret` errado.** Um segredo errado, ou um `AppId` de outra app, faz o Graph recusar o `debug_token`. A instalação responde então 401 a todos os logins com o token clássico do Facebook. Cada pedido deixa um aviso com o estado HTTP e o código que o Graph devolve, sem a mensagem: é esse aviso que mostra que foi o Graph a recusar, e não o token. Para verificar o par antes de pôr a app em produção:

1. Obtenha um token de utilizador da própria app, por exemplo no Graph API Explorer da app. É um token de teste: use-o e deixe-o expirar.
2. Peça o `debug_token` com o par lido das variáveis de ambiente acima, para o segredo não ficar escrito no terminal:

   ```
   $uri = "https://graph.facebook.com/<VersaoGraph>/debug_token?input_token=<token-de-teste>&access_token=$($env:Identidade__Externos__Facebook__AppId)|$($env:Identidade__Externos__Facebook__AppSecret)"
   Invoke-RestMethod $uri
   ```

   Use a `VersaoGraph` da instalação (por omissão, `v27.0`).

3. Com o token de teste, `data.is_valid` tem de ser `true` e `data.app_id` tem de ser o `AppId` configurado. Uma resposta de erro, sem `data`, quer dizer que o `AppSecret` ou o `AppId` não estão certos: corrija a variável e repita.

### Facebook Limited Login (iOS)

O ID token do Limited Login entra pelos mesmos três caminhos do token clássico (associação, entrada com login associado e convite). Com `Identidade:Externos:Facebook` configurado, o pedido distingue o token pela forma: um JWT compacto segue o OIDC; qualquer outro texto segue o `debug_token` do clássico. O cliente não envia nenhum campo novo.

- **Metadados e chaves.** O servidor tem de chegar por HTTPS a `https://limited.facebook.com/.well-known/openid-configuration/` (com a barra final, como a Meta publica) e às chaves que esse documento indica, em `https://www.facebook.com/.well-known/oauth/openid/jwks/`. Sem isso, nenhum ID token do Limited Login se valida, e a resposta é 503, com um aviso no log, e não 401.
- **Validação.** O emissor é `https://www.facebook.com`, só se aceita RS256, e a audiência é o `AppId`. O nonce é o da API, em claro ou em SHA-256, de uso único, como nos outros fornecedores OIDC.
- **Nunca associa nem regista.** O Facebook não garante o email, por isso o Limited Login nunca regista uma conta nem associa sozinho a uma conta existente: só se associa a uma conta autenticada ou ao aceitar um convite.
- **Mesma identidade do clássico.** O `sub` do Limited Login é tratado como o `id` do clássico, com âmbito da app. Por isso as duas formas dão o mesmo login «Facebook», e quem associou pelo clássico entra também pelo Limited Login.
- **Risco que fica (decisão do responsável, dúvida 7).** A Meta não garante por escrito que o `sub` do Limited Login seja o `id` do clássico. O documento de descoberta declara `subject_types_supported: ["pairwise"]`, e a FAQ do Limited Login diz que o ASID vem incluído no token OIDC. Se a Meta mudar isso, a mesma pessoa ficaria com dois logins «Facebook» diferentes, e o Limited Login nunca entraria pela conta do clássico. Ver [o plano da fase](../planos/2026-12-21-facebook-limitado.md).

## API HTTP e OpenAPI

A Comunidade serve a API de `/v1/seguranca` ([API HTTP](api.md)) com estas chamadas no host. As três primeiras são as da API; a última serve o documento OpenAPI:

```csharp
builder.Services.AddSiGestao<ComunidadeDbContext>();  // regista o contexto também como SiGestaoDbContext

var app = builder.Build();
app.UseSiGestao();                                    // autenticação, tratamento do pedido e autorização
app.MapSiGestao();                                    // o grupo /v1; lança se UseSiGestao() não foi chamado antes
app.MapOpenApi().AllowAnonymous();                    // /openapi/v1.json; público na Comunidade
```

Uma distro própria faz o mesmo com o seu contexto. O host sem argumentos arranca e serve a API em HTTP. O HTTPS é da distro:

- **HTTPS obrigatório.** A API só se serve por HTTPS: o token de acesso vai no cabeçalho `Authorization`, e o de renovação no corpo do `renovar`. O host não impõe HTTPS nem redirecciona; a terminação TLS fica no proxy ou no Kestrel, por conta da distro.
- **Nome da aplicação.** A Data Protection leva um nome, com `SetApplicationName`, configurável em `ProteccaoDados:Aplicacao` (ou `ProteccaoDados__Aplicacao` por variável de ambiente). Por omissão é `Simansoft.SiGestao.Comunidade`, igual em todas as Comunidades; um valor vazio conta como ausente. O nome tem de ser o mesmo em todas as instâncias de uma instalação, e distinto entre instalações e entre ambientes (por exemplo, produção e testes com bases copiadas). Senão, um token de uma instalação vale na outra quando partilham o local das chaves. Uma distro própria define o seu nome com a mesma regra.
- **Pasta das chaves.** Os tokens são protegidos por chaves guardadas em `ProteccaoDados:Pasta` (ou `ProteccaoDados__Pasta` por variável de ambiente). Sem a chave, as chaves ficam no local por omissão, que não é partilhado entre instâncias; em produção, todas as instâncias apontam para a mesma pasta, persistente.
- **Caminho absoluto.** Usa-se um caminho absoluto. Um caminho relativo resolve-se contra o directório de trabalho do processo, que num serviço pode ser outro.
- **Proteger a pasta.** Quem lê as chaves forja tokens. Em produção:
  - permissões só para a conta que corre o serviço e para os administradores do servidor; nenhuma para os outros utilizadores;
  - fora do directório publicado da aplicação e de qualquer pasta que o servidor web sirva;
  - com cópia de segurança: perder as chaves termina todas as sessões.
- **Sem cifra em repouso.** As chaves ficam sem cifra; a protecção é a das permissões e a cópia de segurança.

### Proxy e limites de pedidos

Os limites de pedidos por IP (ver [API HTTP](api.md#limites-de-pedidos)) usam o IP da ligação. Atrás de um proxy, esse IP é o do proxy: todos os clientes contam como um só, e os 60 pedidos de autenticação por minuto e as 20 falhas de entrada por hora passam a valer para a instalação inteira. Por isso, uma distro atrás de um proxy:

- chama `UseForwardedHeaders` **antes** do `UseSiGestao()`, para o IP do pedido ser o do cliente;
- aceita o `X-Forwarded-For` só dos proxies que controla. Com a lista vazia, o middleware confiaria em qualquer origem, por isso **sem proxies configurados não se chama `UseForwardedHeaders`**;
- limpa `KnownProxies` e `KnownIPNetworks`, para não ficar a confiança por omissão no loopback, e põe `ForwardLimit` a `null`.

```csharp
var encaminhados = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = null };
encaminhados.KnownProxies.Clear();
encaminhados.KnownIPNetworks.Clear();
encaminhados.KnownProxies.Add(IPAddress.Parse("10.0.0.5"));   // só os proxies que controla
app.UseForwardedHeaders(encaminhados);
app.UseSiGestao();
```

A Comunidade faz isto com `ProxiesConfiaveis`: uma entrada por endereço IPv4 ou IPv6, sem redes CIDR, por exemplo `ProxiesConfiaveis:0=10.0.0.5` (ou `ProxiesConfiaveis__0=10.0.0.5` por variável de ambiente). Um endereço inválido impede o arranque, com a chave na mensagem. Sem a chave, o `X-Forwarded-For` ignora-se.

O IP gravado na auditoria é o mesmo endereço que os limites usam, mas completo: em IPv6 não se grava o /64. Sem `UseForwardedHeaders` atrás de um proxy, fica gravado o IP do proxy, e os registos já gravados não se corrigem, porque a auditoria só acrescenta (ver [Auditoria](#auditoria)).

**CAPTCHA.** A distro regista a sua verificação como `IFiltroCaptcha` (um `IEndpointFilter`), por exemplo com `builder.Services.AddScoped<IFiltroCaptcha, MeuFiltroCaptcha>()`. `entrar` passa por ele antes do corpo do endpoint, e a sua recusa é a resposta do filtro; a entrada com chave de acesso não passa por ele. Sem filtro registado, não corre nada.

**Limites em memória.** Os contadores vivem em cada instância: uma distro com várias instâncias atrás de um balanceador tem limites por instância, e os contadores perdem-se num reinício.

## Aplicar as migrações: `migrar`

```
dotnet run --project src/Simansoft.SiGestao.Comunidade -- migrar
```

O comando `migrar` aplica as migrações pendentes com `MigrateAsync`, que usa o bloqueio de migração do EF Core: dois `migrar` em simultâneo não se misturam. O EF Core recusa também um modelo com alterações ainda sem migração. Escreve «Migrações aplicadas.» e sai com código 0; em erro, sai com código diferente de zero.

Sem argumentos, o executável arranca o host web, que serve a API de `/v1/seguranca` e o OpenAPI (ver [API HTTP e OpenAPI](#api-http-e-openapi)); ainda não tem endpoints de negócio. Um argumento que não seja `migrar`, `semear`, `criar-administrador` nem comece por `--` sai com erro e lista os comandos válidos (`Comandos válidos: migrar, semear, criar-administrador.`), sem arrancar o host.

## Semear um cenário: `semear`

```
dotnet run --project src/Simansoft.SiGestao.Comunidade -- semear --cenario Demonstracao
```

O comando `semear` aplica um cenário (ver [testes](testes.md#dados-fictícios)) a uma base sem empresas nem utilizadores. A opção também se escreve `--cenario=Demonstracao`, e a chave `cenario` pode vir de variável de ambiente, como o `Sgbd`. Em sucesso escreve «Cenário Demonstracao aplicado.» e sai com 0.

Um cenário com utilizadores, como o `Demonstracao`, lê antes de ligar à base a palavra-passe que esses utilizadores vão ter, pela entrada padrão. Lê-se como a do `criar-administrador`: num terminal, pede-a duas vezes, sem eco; redireccionada, lê-se uma linha. As formas de a redireccionar e o que não se faz estão na secção [criar-administrador](#criar-o-primeiro-administrador-criar-administrador), e valem aqui do mesmo modo. Todos os utilizadores do cenário ficam com essa palavra-passe, e nenhum a tem de mudar no primeiro acesso; por isso o `Demonstracao` serve só para bases de demonstração, nunca para uma base real. Um cenário sem utilizadores não lê a entrada.

Recusa, com código 1 e mensagem em português, nestes casos, por esta ordem:

- **Cenário em falta ou inexistente:** escreve os cenários disponíveis e não liga à base.
- **Palavra-passe em falta** (cenário com utilizadores): «Indique a palavra-passe pela entrada padrão; não se aceita como argumento.», ou «As palavras-passe não coincidem.» num terminal. Não liga à base.
- **Migrações pendentes:** manda correr `migrar` primeiro.
- **Palavra-passe que não cumpre as regras do host:** as do `criar-administrador`; a mensagem vem do validador.
- **Base com empresas:** o `semear` só corre numa base sem empresas, e não altera nada.
- **Base com utilizadores:** «A base já tem utilizadores; o semear só corre numa base vazia.», e não altera nada. É o caso de uma base com o administrador criado pelo `criar-administrador`; o `semear` só corre numa base nova.

Dois `semear` ao mesmo tempo na mesma base: a transacção serializável faz o SGBD recusar um deles (falha de serialização no PostgreSQL, *deadlock* no SQL Server). Esse sai com excepção não tratada e código diferente de zero, e não grava nada. A base fica só com os dados de um dos dois.

## Criar o primeiro administrador: `criar-administrador`

```
dotnet run --project src/Simansoft.SiGestao.Comunidade -- criar-administrador --email admin@exemplo.test --nome "Administrador"
```

O comando cria o administrador da instalação, activo e sem obrigação de mudar a palavra-passe no primeiro acesso. Só corre uma vez, por quem tem acesso à base: os administradores seguintes criam-se pela API.

A palavra-passe não se passa como argumento. Lê-se só da entrada padrão:

- **Terminal:** o comando pede a palavra-passe e a sua repetição, sem eco. Se as duas não coincidirem, recusa com «As palavras-passe não coincidem.».
- **Entrada redireccionada** (ficheiro ou *pipe*): lê-se uma linha, a partir de um ficheiro com permissões restritas e gravado em UTF-8. Um BOM no início do ficheiro é ignorado. Em Linux ou macOS:

  ```
  dotnet run --project src/Simansoft.SiGestao.Comunidade -- criar-administrador --email admin@exemplo.test --nome "Administrador" < /caminho/seguro/palavra-passe.txt
  ```

  No PowerShell 7, alinhe primeiro as codificações do *pipe* e da consola em UTF-8. Sem isso, os caracteres fora do ASCII (acentos, por exemplo) podem chegar alterados e a palavra-passe gravada deixa de ser a do ficheiro. O Windows PowerShell 5.1 não serve para palavras-passe com esses caracteres.

  ```
  $OutputEncoding = [Console]::InputEncoding = [System.Text.UTF8Encoding]::new($false)
  Get-Content -Encoding utf8 C:\segredos\palavra-passe.txt | dotnet run --project src/Simansoft.SiGestao.Comunidade -- criar-administrador --email admin@exemplo.test --nome "Administrador"
  ```

- **Não se usa `echo "<palavra-passe>" | dotnet run ...`:** a palavra-passe fica no histórico do terminal.
- **Nunca como argumento:** um argumento com a palavra-passe (por exemplo `--palavra-passe=...`) é ignorado, e fica visível na lista de processos. O comando não o usa.

Recusa, com código 1, mensagem em português e nada gravado, nestes casos, por esta ordem:

1. **Argumento com formato inválido** (por exemplo `-chave=valor`, com um só hífen): «Argumento inválido; use --chave=valor.», sem repetir o argumento. **Sgbd ou cadeia de ligação em falta:** como nos outros comandos (ver [configuração](#configuração-sgbd-e-cadeia-de-ligação)).
2. **Email ou nome em falta, vazios, ou com um valor que começa por `-` ou `/`** (uma opção sem valor toma a opção seguinte): «Indique o email com --email.» ou «Indique o nome com --nome.».
3. **Email inválido:** a mensagem do `Utilizador`, sem a referência técnica ao parâmetro.
4. **Palavra-passe vazia**, ou não repetida da mesma forma num terminal: «Indique a palavra-passe pela entrada padrão; não se aceita como argumento.», ou «As palavras-passe não coincidem.».
5. **Palavra-passe que não cumpre as regras do host:** no mínimo 12 caracteres, sem exigência de maiúsculas, números ou símbolos. A mensagem vem do validador.
6. **Migrações pendentes:** «Há migrações pendentes; corra primeiro o comando migrar.». Ver [`migrar`](#aplicar-as-migrações-migrar).
7. **Administrador da instalação activo já existente:** «Já existe um administrador da instalação activo; os seguintes criam-se pela API.».

Em sucesso escreve «Administrador da instalação criado: <email>.» e sai com 0. A palavra-passe não aparece em nenhuma mensagem.

O primeiro acesso faz-se pelo endpoint `entrar` (`POST /v1/seguranca/autenticacao/entrar`, com `email` e `palavraPasse` no corpo JSON). A resposta traz os tokens. Com o token de acesso, `GET /v1/seguranca/eu` devolve `administradorInstalacao` verdadeiro e `mudarPalavraPasse` falso.

## Cenários próprios

Um cenário próprio deriva de `Cenario` (namespace `Simansoft.SiGestao.SampleData.Cenarios`). Tem um `Nome` único e cria instâncias novas em cada chamada. As séries são opcionais: `CriarSeries(Empresa)` devolve as séries de uma empresa como `SerieFicticia`, e por omissão não devolve nenhuma.

Os utilizadores, os perfis, os acessos e os convites também são opcionais, e por omissão não há nenhum:

- `CriarUtilizadores()` devolve os `UtilizadorFicticio` (nome, email e, se for o caso, `AdministradorInstalacao`). Não têm palavra-passe: o `semear` pede-a e aplica-a a todos. Todos ficam com o email confirmado, porque são contas fictícias.
- `CriarPerfis(Empresa)` devolve os `PerfilFicticio` (nome e permissões) de uma empresa. O perfil Administrador não entra aqui: cada empresa com acessos tem-no implícito.
- `CriarAcessos(Empresa)` devolve os `AcessoFicticio` (email e perfil) de uma empresa. O perfil é «Administrador» ou um nome de `CriarPerfis`.
- `CriarConvites(Empresa)` devolve os `ConviteFicticio` (email e perfil) de uma empresa, com o mesmo perfil dos acessos. O convite fica `Pendente` com validade de 7 dias a partir do `semear`, e o autor é o primeiro Administrador da empresa. O email do convite não pode ser de uma conta que já exista.

Regras que o `semear` aplica, e que recusam o cenário sem gravar nada:

- Cada empresa com acessos tem de ter pelo menos um acesso «Administrador». O primeiro deles é o autor dos restantes; sem ele, lança `InvalidOperationException`.
- Os emails dos acessos têm de existir em `CriarUtilizadores()`, e os nomes de perfil têm de existir em `CriarPerfis` ou ser «Administrador»; senão, lança `InvalidOperationException`.
- Os convites usam o `GestorConvites.ConvidarAsync`. Um convite para uma conta confirmada que já existe lança `InvalidOperationException`, com a mensagem «Um convite do cenário na empresa … é para uma conta que já existe.»; um perfil desconhecido também lança `InvalidOperationException`.
- As permissões dos perfis são validadas contra o catálogo da distro, que o `AddPermissoes()` regista.

```csharp
public override IReadOnlyList<UtilizadorFicticio> CriarUtilizadores() =>
[
    new("Ana Mucavele", "loja.admin@exemplo.test"),
    new("Tomás Chissano", "loja.vendas@exemplo.test"),
];

public override IReadOnlyList<PerfilFicticio> CriarPerfis(Empresa empresa) =>
    [new PerfilFicticio("Vendas", ["Acessos.Gerir"])];

public override IReadOnlyList<AcessoFicticio> CriarAcessos(Empresa empresa) =>
[
    new AcessoFicticio("loja.admin@exemplo.test", "Administrador"),
    new AcessoFicticio("loja.vendas@exemplo.test", "Vendas"),
];
```

```csharp
public sealed class Lojas : Cenario
{
    public override string Nome => "Lojas";

    public override IReadOnlyList<Empresa> CriarEmpresas()
    {
        var gerador = new GeradorDadosFicticios(7);
        return
        [
            new Empresa("Loja de Chimoio, Lda", "MZ", "400000010", "Africa/Maputo"),
            .. Enumerable.Range(0, 5).Select(_ => gerador.GerarEmpresa()),
        ];
    }
}
```

Depois acrescenta-se à lista de cenários do `Comandos` da distro: `Cenario[] cenarios = [new Demonstracao(), new Lojas()];`.

Para incluir as empresas do `Demonstracao`, junta-se `new Demonstracao().CriarEmpresas()` à lista. Os NUIT têm de ser distintos entre as duas fontes: um NUIT repetido faz o índice único recusar a gravação. Um teste como o `DemonstracaoTests` (NUIT distintos) apanha o caso.

Quem junta o `Demonstracao` delega também o `CriarSeries`. O `Demonstracao` só dá séries às suas 23 empresas, que reconhece pelo país e pelo NUIT, e devolve uma lista vazia para qualquer outra; por isso o cenário próprio decide as séries das suas:

```csharp
public override IReadOnlyList<SerieFicticia> CriarSeries(Empresa empresa) => empresa.NumeroFiscal switch
{
    "400000010" => [new SerieFicticia("FT", "A")],
    _ => new Demonstracao().CriarSeries(empresa),
};
```

O mesmo vale para os utilizadores e os acessos: os acessos das empresas do `Demonstracao` referem os utilizadores dele (`admin.<nuit>@exemplo.test`, `operador.<nuit>@exemplo.test`, `contabilista@exemplo.test`). Quem junta essas empresas tem de incluir também os utilizadores, os perfis e os acessos do `Demonstracao` nos seus métodos, e os emails não se podem repetir.

## Opções do contexto

O construtor do contexto da distro recebe as opções, a `EmpresaActual` e o `ContextoAuditoria`, e passa-os à base. O `ContextoAuditoria` é obrigatório, e o `AddSiGestao` regista-o por âmbito; a distro não o cria:

```csharp
public MeuContexto(DbContextOptions<MeuContexto> opcoes, EmpresaActual empresaActual, ContextoAuditoria contextoAuditoria)
    : base(opcoes, empresaActual, contextoAuditoria) { }
```

As opções do contexto acrescentam-se em dois sítios, e o `OnConfiguring` do `SiGestaoDbContext` está selado: a distro não o pode sobrepor. O `IsolamentoInterceptor` é sempre acrescentado por ele, quer as opções venham do host quer da fábrica.

- **No host, por `AddDbContext`.** O `Comandos.RegistarServicos` regista a `EmpresaActual` (âmbito por pedido), o contexto com `Sgbd.Configurar` no lambda das opções, o `TimeProvider.System` (singleton) e o `Numerador` (âmbito por pedido). A distro acrescenta as suas opções no mesmo lambda, e uma distro própria regista o `TimeProvider.System` e o `Numerador` do mesmo modo:

  ```csharp
  builder.Services.AddDbContext<ComunidadeDbContext>(o =>
  {
      Sgbd.Configurar(o, sgbd, cadeia);
      o.EnableDetailedErrors(); // exemplo de opção da distro
  });
  ```

- **Na fábrica de tempo de desenho, por `DbContextOptionsBuilder`.** A `ComunidadeDesignTimeFactory` cria um `DbContextOptionsBuilder<ComunidadeDbContext>`, chama `Sgbd.Configurar` com uma cadeia fictícia (sem segredo, porque o `dotnet ef` não liga à base) e passa `opcoes.Options` ao contexto. As opções acrescentadas aqui só se aplicam ao `dotnet ef`.

Não se chama `UseNpgsql` ou `UseSqlServer` à parte: o `Sgbd.Configurar` já escolhe o provedor e o projecto de migrações, e dois provedores no mesmo contexto dão erro.

## Repetição automática

Uma distro que ligue `EnableRetryOnFailure` tem de pôr a transacção dentro de `CreateExecutionStrategy().ExecuteAsync`, porque a estratégia com repetição não aceita transacções abertas pelo utilizador fora dela. A transacção em que se numera, e a chamada ao `Semeador.SemearAsync`, ficam dentro do corpo, que se repete por inteiro; por isso os contextos criam-se dentro do corpo. Um `semear` com repetição automática, em que `catalogo` é o `CatalogoPermissoes` do host e `calcularHash` é a função que o `semear` do host passa (nula num cenário sem utilizadores):

```csharp
var auditoria = ambito.ServiceProvider.GetRequiredService<ContextoAuditoria>(); // o do âmbito do comando
auditoria.Origem = OrigemAuditoria.Comando;
var estrategia = contexto.Database.CreateExecutionStrategy();
await estrategia.ExecuteAsync(() => Semeador.SemearAsync(actual => new ComunidadeDbContext(opcoes, actual, auditoria), cenario, catalogo, calcularHash));
```

## Auditoria

A tabela `RegistoAuditoria` guarda quem fez o quê e quando. Só se acrescenta: nunca se altera nem se apaga (ADR 0024).

Cada `SaveChanges` do `SiGestaoDbContext` acrescenta, na mesma transacção, um registo por entidade auditada criada, alterada ou eliminada. O registo leva:

- `Accao` (`Criacao`, `Alteracao` ou `Eliminacao`), `Entidade` (o nome da tabela) e `EntidadeId`.
- `EmpresaId`: o da entidade de empresa, ou o `Id` da `Empresa`. `AfectadoId`: o do `Utilizador`, ou o valor da propriedade marcada com `AfectaUtilizador()` (na eliminação, o original).
- `Dados`: por campo, `antes` e `depois`. Criação só leva `depois`, eliminação só `antes`, e uma alteração só os campos que mudaram. Os campos de tipos complexos saem como `Complexo.Campo`. `Id`, `Versao` e `EmpresaId` de topo não entram.
- `Momento`, um por gravação; `Correlacao`, a do `ContextoAuditoria` da operação, que pode juntar várias gravações; e `Versao` 1.
- `AutorId`, `Ip` e `Origem` copiam-se do `ContextoAuditoria`. Preenche-os o `UseSiGestao`, em cada pedido que chega ao tratamento: origem `Api`, o IP do pedido e o autor só com a sessão validada (ver [tratamento do pedido](api.md#tratamento-do-pedido)). Os comandos da Comunidade põem a origem `Comando`, sem autor nem IP. Um âmbito novo no mesmo pedido chama `ContextoAuditoria.CopiarDe` antes de gravar (ver [convenções](convencoes.md#modelo-de-dados)). Sem isso, e num *worker*, que não usa `UseSiGestao`, a origem fica `Sistema`, sem autor nem IP.

Os dependentes que estejam no contexto quando se grava um `Remove` também ficam registados: como `Eliminacao` os que caem em cascata, como `Alteracao` os que ficam com a referência a nulo. O `CascadeChanges()` marca-os antes das regras, mesmo com `CascadeTiming.Never` na distro.

As marcas seguintes dizem à auditoria o que fazer com cada parte do modelo. As entidades da base já vêm marcadas; a distro e os módulos marcam as suas, na configuração de cada entidade:

- `ForaDaAuditoria()`: a entidade ou a propriedade não entra na auditoria. Usa-se em contadores e datas de última utilização.
- `OcultoNaAuditoria()`: a propriedade é um segredo. A auditoria regista que mudou, sem o valor. Existe para propriedades e para propriedades de tipos complexos.
- `AfectaUtilizador()`: a propriedade `Guid` ou `Guid?` que diz o utilizador afectado pela alteração, como o `UtilizadorId` de um acesso. Com outro tipo, lança `InvalidOperationException`.

```csharp
modelBuilder.Entity<Terminal>(t => // uma entidade da distro
{
    t.Property(x => x.ChaveSecreta).HasMaxLength(500).OcultoNaAuditoria();
    t.Property(x => x.UltimaUtilizacaoEm).ForaDaAuditoria();
    t.Property(x => x.UtilizadorId).AfectaUtilizador();
});
```

**Gravações falhadas.** Uma regra recusada, um conflito de `Versao`, um erro da base ou um cancelamento não deixam registos no contexto: os registos ainda por gravar saem dele no fim do `SaveChanges`, e a nova tentativa grava um só. Com `acceptAllChangesOnSuccess: false`, a gravação seguinte volta a capturar. Os registos alterados ou eliminados não saem, porque a regra os recusa.

**Tipos recusados.** A captura lança `NotSupportedException` no `SaveChanges`, com a entidade e a propriedade na mensagem, antes de a base receber a gravação:

- um tipo sem escrita conhecida (fora de texto, `char`, `bool`, inteiros, `float`, `double`, `decimal`, `Guid`, datas, horas, `TimeSpan` e nulo);
- uma colecção primitiva;
- uma propriedade com valor gerado pela base, incluindo `HasDefaultValue`, porque na criação o valor ainda não existe quando se captura; a recusa vale para todas as acções;
- uma colecção complexa ou uma complexa opcional.

Nos três primeiros casos, `ForaDaAuditoria()` ou `OcultoNaAuditoria()` na propriedade evitam a recusa. No último não há marca para a propriedade: não se usam, e uma complexa opcional pode passar a obrigatória. Uma entidade inteira com `ForaDaAuditoria()` nunca é recusada, mas também não fica auditada.

**Garantias.** Por omissão, o `SaveChanges` abre a sua própria transacção, e é aí que o registo e a alteração ficam juntos. Com `AutoTransactionBehavior.Never` essa garantia deixa de valer. No SQL Server com MARS o EF não usa savepoints: dentro de uma transacção do chamador, depois de uma gravação falhada, faz-se `Rollback` e não `Commit`, senão pode ficar só uma parte.

**Cascatas só da base.** Uma eliminação em cascata feita só pela base, quando o dependente não foi carregado, não regista o dependente. Por exemplo, `PerfilPermissao` tem `DeleteBehavior.Cascade`: apagar um perfil sem carregar as suas permissões deixa estas sem registo.

**Escritas em lote.** Numa entidade auditada, o `IsolamentoInterceptor` só deixa passar o `ExecuteUpdate` que atribui apenas a `Versao` (regra A8, [ADR 0024](../adr/0024-auditoria.md)). O `ExecuteDelete` é sempre recusado, e qualquer outro `ExecuteUpdate` também, com `InvalidOperationException` «Numa entidade auditada, em lote só se actualiza a Versao; leia as linhas e grave pelo SaveChanges.». Para alterar ou apagar uma linha auditada há duas alternativas:

- lê-la com `AsTracking` e grava-a pelo `SaveChanges`, que a captura regista;
- marcar a entidade com `ForaDaAuditoria()`, se ela não tem de ficar registada; a escrita em lote então passa, como nas entidades fora da auditoria.

As regras seguintes valem para todas as entidades:

- um tipo que não herda de `Entidade` também precisa da marca `ForaDaAuditoria()` para se escrever em lote, embora a captura nunca o registe;
- um tipo base ou uma interface que cubra alguma entidade auditada é recusado, e uma projecção (`Select`, `Join`, ...) também;
- um seletor que passe por uma navegação ou por um tipo `owned` é recusado como forma não reconhecida, também nas entidades fora da auditoria.

Limites: SQL escrito à mão (`FromSql`, `ExecuteSql`) escapa ao interceptor. Um `ExecuteDelete` numa entidade fora da auditoria, com cascata da base para dependentes auditados, apaga-os sem registo. Atenção: uma relação obrigatória declarada com `HasOne` sem `OnDelete`, fora de `ReferenciaDeEmpresa`, fica em `Cascade` por omissão do EF; declara o `OnDelete` à mão quando não se quer essa cascata.

**Eventos de um módulo.** Um acto que a alteração da entidade não diz por si, como quem redefiniu uma palavra-passe a partir de que empresa, regista-se com `GestorAuditoria.Registar`. O evento fica na mesma gravação da alteração a que pertence, com o mesmo `Momento` e a mesma `Correlacao`:

```csharp
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;

public static class GestorFacturas
{
    // Chamado depois das alterações da operação e antes do SaveChanges.
    public static void RegistarAnulacao(MeuContexto contexto, Guid utilizadorId, string motivo) =>
        GestorAuditoria.Registar(contexto, "Factura.Anulada", utilizadorId, contexto.EmpresaActualId, ("motivo", motivo));
}
```

- **Forma.** O código é `Area.Evento`: dois segmentos de letras (A–Z e a–z), cada um começado por maiúscula, separados por um ponto, até 100 caracteres. O código vai em `Accao`; `Entidade` e `EntidadeId` ficam nulos. Os pares (nome, valor) vão para `Dados` como objecto JSON, e sem pares fica `{}`.
- **Ordem.** Regista-se depois do `GestorAcessos` e do `Numerador` da mesma operação. Os dois recusam um contexto com alterações pendentes, e um evento pendente conta como uma delas.
- **Recusas.** Tudo se valida antes de acrescentar, por isso uma recusa não deixa nada pendente:
  - `ArgumentException`: o código não tem a forma `Area.Evento`;
  - `InvalidOperationException`: a empresa não é a `EmpresaActualId`. Um evento não vai para a auditoria de outra empresa; uma empresa nula passa sempre;
  - `NotSupportedException`: um valor é de um tipo sem escrita, como `byte[]`. A mensagem não traz o valor.
- **Sem segredos.** Os dados não levam palavras-passe, hashes, carimbos, tokens nem chaves. O serviço não os reconhece, e um registo não se apaga.
- **Repetir.** Uma gravação falhada, ou que não aceita as alterações, larga o evento. Quem repete a operação regista-o de novo, porque a gravação seguinte não o leva.

## Testes

```
dotnet test tests/Simansoft.SiGestao.Comunidade.Tests
```

Os testes de `migrar` sobem contentores com Docker; os de modelo (`HasPendingModelChanges` e `VerificadorModelo`) não precisam de Docker. O kit de testes está descrito em [testes](testes.md).

# Testes

## Tipos de teste

- **Unitários:** xUnit v3, sem infra-estrutura.
- **Integração:** Testcontainers, com SGBD real em Docker (ver [Integração](#integração-com-testcontainers)).

Não se usa SQLite nem provedor em memória como substituto do SGBD. A escolha de SGBD está em [ADR 0028](../adr/0028-sgbd-e-azure.md), que substitui o ADR 0004.

Em máquinas ARM64 a imagem `mssql/server` não arranca em Docker; o kit usa então o contentor do Azure SQL Database. Ver [Integração](#integração-com-testcontainers).

## Como correr

| Acção | Comando |
|---|---|
| Compilar | `dotnet build` |
| Testar | `dotnet test --no-build --coverlet` |
| Verificar formatação | `dotnet format --verify-no-changes` |

## Integração com Testcontainers

Os testes de integração arrancam o SGBD num contentor e exigem Docker ([ADR 0010](../adr/0010-testes.md)). Os unitários não precisam de Docker: os contentores só arrancam quando um teste os pede. A exceção é a instância externa de SQL Server, descrita [mais abaixo](#instância-externa-de-sql-server).

As imagens são as do Nível 1 do [ADR 0028](../adr/0028-sgbd-e-azure.md), testadas no CI ([ADR 0027](../adr/0027-ci-multiplataforma.md)):

| SGBD | Imagem | Onde |
|---|---|---|
| PostgreSQL 19 | `postgres:19` | Por omissão, em todas as linhas do CI excepto `azure` |
| PostgreSQL 18 (Azure Database for PostgreSQL) | `postgres:18` | Linha `azure` do CI |
| SQL Server 2025 | `mcr.microsoft.com/mssql/server:2025-latest` | Por omissão, excepto ARM64 |
| Azure SQL Database | `mcr.microsoft.com/mssql/azure-sql-db-server@sha256:2d19877a3d2e3fa1bc189a047513649490dde56e01072c41975c8522f1ae5601` | ARM64 (sozinho) e linha `azure` do CI |

Em ARM64 o kit troca o SQL Server pelo contentor do Azure SQL Database sozinho. É uma pré-visualização: a imagem só tem a etiqueta `latest`, e por isso fixa-se por digest. O motor não é o SQL Server 2025; uma falha que só aparece localmente em ARM64 investiga-se contra o CI Linux, que é a referência para o SQL Server.

Se o contentor não arrancar, ou se não se quer usar a imagem (ver a licença no ADR 0028), corre-se só o PostgreSQL:

```
dotnet test --no-build --filter-not-trait "Sgbd=SqlServer"
```

**Variáveis de imagem** (lidas pelo `ContentoresSgbd`; em branco é o mesmo que não definida):

- `SIGESTAO_TESTES_IMAGEM_POSTGRESQL`: a imagem do PostgreSQL; por omissão, `postgres:19`.
- `SIGESTAO_TESTES_IMAGEM_SQLSERVER`: a imagem do SQL Server; por omissão, a imagem da arquitectura (SQL Server 2025 em x64, Azure SQL Database em ARM64).

```
$env:SIGESTAO_TESTES_IMAGEM_POSTGRESQL = 'postgres:18'
dotnet test --no-build --filter-trait "Sgbd=PostgreSql"
```

A instância externa (`SIGESTAO_TESTES_SQLSERVER`) tem precedência sobre a imagem de SQL Server.

**Criação de bases no Azure SQL Database.** O motor falha `CREATE DATABASE` quando há criações em simultâneo logo depois de arrancar. Por isso, quando é o kit a arrancar o contentor, `NovaBase()` cria a base ele próprio, uma de cada vez, com ADO.NET (`CREATE DATABASE` numa ligação à `master`), e só depois a devolve; o teste cria as tabelas com `EnsureCreatedAsync`. Com a instância externa, o kit não contacta o motor em `NovaBase()`. Quem apontar `SIGESTAO_TESTES_SQLSERVER` a um motor do Azure SQL Database acabado de arrancar pode ver o erro 42019 nas primeiras criações.

**Ligações no PostgreSQL.** A cadeia de `NovaBase()` leva `Pooling=false`. O Npgsql cria um pool por cadeia de ligação e guarda as ligações livres até 300 s; como cada base tem a sua cadeia, com pool o número de ligações no servidor crescia com o número de bases do processo de testes. Sem pool, o servidor só tem as ligações em uso. O custo é uma ligação nova por cada operação do EF, o que torna os testes PostgreSQL um pouco mais lentos. O contentor arranca com `max_connections=500` (o limite por omissão é 100), como margem para testes com muitas ligações em simultâneo.

**Memória do SQL Server.** Cada base aberta prende memória que o motor não liberta: cerca de 36 MB por base, medido na imagem do Azure SQL Database em ARM64. Com uma base por teste, o contentor chegou a 12,7 GiB dos 15,4 GB do Docker, e noutra execução o Docker deixou de responder com o contentor em 11,87 GiB. Por isso o `Core.Tests` apaga a base de SQL Server no fim do teste que a criou: o atributo de assembly `ApagarBasesAttribute` chama `EnsureDeleted`. No `Core.Tests` completo, numa máquina Windows ARM64, o pico passou de 12,7 para 2,1 GiB e a duração de 31 para cerca de 15 min. Uma base partilhada por vários testes cria-se com `BaseTeste.CriarAsync(contentores, sgbd, partilhada: true)` e fica até ao fim. Não se usa limite de memória (`MSSQL_MEMORY_LIMIT_MB` ou o do contentor): com 4096 MB, os testes falharam com o erro 701 a cerca de 97 bases; o limite só muda o número de bases a que falha. O PostgreSQL não apaga: não tem o problema de memória, e na única prova feita com os dois o Docker bloqueou por disco (causa não apurada).

**Testes em série.** Nas máquinas de desenvolvimento, os projectos com contentores correm-se um de cada vez, com `--max-parallel-test-modules 1`, como o CI em Linux (ADR 0027).

**Como actualizar o digest do Azure SQL Database.** Não é automático. Com um digest novo, muda-se em três sítios: `ImagemSqlServerPorOmissao` em `src/Simansoft.SiGestao.Testing/Contentores/ContentoresSgbd.cs`, a linha `azure` (`imagem-sqlserver`) em `.github/workflows/ci.yml`, e o literal do teste `ImagemSqlServerPorOmissao_Arquitectura_DevolveImagemEsperada` em `tests/Simansoft.SiGestao.Testing.Tests/Contentores/ContentoresTests.cs`. Depois corre-se o CI; se a linha `azure` ficar vermelha por causa da imagem, o PR que actualiza o digest resolve-o.

As linhas de `Theory` por SGBD do projecto `tests/Simansoft.SiGestao.Testing.Tests` (em `Sgbds.cs`) levam o trait `Sgbd`, que o filtro usa.

## Matriz do CI

O job «Compilar e testar» corre em quatro linhas: uma por sistema, com o nome «Compilar e testar (`<linha>`)» ([ADR 0027](../adr/0027-ci-multiplataforma.md) e [ADR 0028](../adr/0028-sgbd-e-azure.md)). Cada uma tem o seu alcance:

| Linha | Runner | Testes | Contentores | SQL Server |
|---|---|---|---|---|
| `ubuntu-latest` | `ubuntu-latest` | Todos | Sim (Testcontainers): `postgres:19`, `mssql/server:2025-latest` e Mailpit | Contentor `mssql/server:2025-latest` |
| `windows-latest` | `windows-latest` | Sem `Sgbd=PostgreSql` nem `Contentor=Mailpit` | Não | SQL Server LocalDB da imagem (`MSSQLLocalDB`) |
| `macos-26-intel` | `macos-26-intel` (x64) | Sem `Sgbd=PostgreSql`, `Sgbd=SqlServer` nem `Contentor=Mailpit` | Não | Não |
| `azure` | `ubuntu-latest` | Todos | Sim: `postgres:18`, o contentor do Azure SQL Database, por digest, e Mailpit | Contentor do Azure SQL Database |

O runner de macOS é `macos-26-intel` porque o `macos-latest` (arm64) não arrancou por falta de capacidade ([ADR 0027](../adr/0027-ci-multiplataforma.md)). Volta-se ao `macos-latest` quando a capacidade normalizar; até lá, o macOS em arm64 não tem prova no CI.

A linha `azure` testa o código contra o motor do Azure em pré-visualização e contra o PostgreSQL 18, que é a versão do Azure Database for PostgreSQL em disponibilidade geral. Não substitui a validação num Azure real.

A formatação (`dotnet format --verify-no-changes`) e o artefacto de cobertura correm só na linha `ubuntu-latest`; a linha `azure` salta-as.

O check obrigatório da `main` é o agregador «Compilar e testar», que só passa se as quatro linhas passarem. Só o artefacto de cobertura de Linux é carregado.

No Windows, o LocalDB prova a ligação do `Microsoft.Data.SqlClient` pela sua DLL nativa. A versão do motor vem da imagem do runner, que o repositório não fixa (na primeira execução, 17.0, o motor do SQL Server 2025); não é a referência para o SQL Server, que continua a ser o contentor de Linux.

Para reproduzir localmente o alcance de macOS (sem contentores nem SQL Server), usa-se o filtro da tabela:

```
dotnet test --no-build --filter-not-trait "Sgbd=PostgreSql" --filter-not-trait "Sgbd=SqlServer" --filter-not-trait "Contentor=Mailpit"
```

Os testes com o trait `Contentor=Mailpit` precisam de Docker, por isso saem também do Windows e do macOS (ver a secção do Mailpit abaixo).

## Instância externa de SQL Server

A variável de ambiente `SIGESTAO_TESTES_SQLSERVER` leva a cadeia de ligação de uma instância de SQL Server que já existe. Com a variável preenchida, o kit não arranca contentor de SQL Server: os testes `Sgbd=SqlServer` usam a instância, e o kit cria uma base com nome único (`t` seguido de um GUID) por cada `NovaBase()`. Em branco é o mesmo que não definida, e é assim que o CI de Linux e macOS a deixa.

No PowerShell, com o LocalDB:

```
$env:SIGESTAO_TESTES_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=true'
dotnet test --no-build --filter-trait "Sgbd=SqlServer"
```

Regras desta instância:

- **Sem palavra-passe versionada.** A cadeia leva só o que não é segredo; com autenticação integrada não há palavra-passe. Nunca se põe um segredo na variável em ficheiros versionados.
- **Bases que ficam.** O kit não apaga as bases da instância externa. O `Core.Tests` apaga as que cria, menos as partilhadas (ver [memória do SQL Server](#integração-com-testcontainers)); as dos outros projectos ficam. No runner a instância é descartável; localmente apagam-se à mão.
- **Certificado.** O kit força `TrustServerCertificate=true` também na instância externa. É código de testes; não se usa a cadeia para produção.
- **Windows ARM64.** O .NET arm64 não consegue ligar ao LocalDB (erro 56: falta o `SQLUserInstance.dll` para arm64). Num Windows ARM64 usa-se o Docker, com o contentor do Azure SQL Database (ver acima).

Se o LocalDB der timeouts com muitos testes em paralelo, o arranque explícito da instância evita a espera do primeiro pedido; o último recurso é limitar o paralelismo só nos testes de Windows.

## Kit `Simansoft.SiGestao.Testing`

O kit (`src/Simansoft.SiGestao.Testing`) dá os contentores e a verificação do modelo. Não refere o xUnit: as classes de teste são de quem o usa.

**Contentores** (`Contentores/`):

- `ContentoresSgbd` é a fixture de assembly: `[assembly: AssemblyFixture(typeof(ContentoresSgbd))]` no projecto de testes, e os testes pedem-na no construtor. `ObterAsync(sgbd, cancelamento)` devolve o contentor do SGBD (`ContentoresSgbd.PostgreSql` ou `ContentoresSgbd.SqlServer`) e arranca-o no primeiro pedido; os seguintes partilham-no. Um nome desconhecido lança `ArgumentException` logo na chamada. `DisposeAsync` pára os contentores criados.
- `ContentorSgbd`, devolvido por `ObterAsync`: `NovaBase()` devolve a cadeia de ligação para uma base com nome único, que cada classe de teste usa. `Configurar(opcoes, cadeia)` põe o provedor do SGBD nas opções do contexto. A base cria-se com `EnsureCreatedAsync` ou `MigrateAsync`. A exceção é a criação da própria base no contentor do Azure SQL Database, feita pelo kit com `CREATE DATABASE` em ADO.NET (ver [Integração](#integração-com-testcontainers)); o modelo não escreve SQL.

```csharp
var contentor = await contentores.ObterAsync(ContentoresSgbd.PostgreSql, ct);
var opcoes = contentor.Configurar(new DbContextOptionsBuilder<MeuContexto>(), contentor.NovaBase());
await using var contexto = new MeuContexto(opcoes.Options);
await contexto.Database.EnsureCreatedAsync(ct);
```

**Mailpit** (`Contentores/ContentorMailpit`) é o servidor SMTP de teste, fixture de assembly como o `ContentoresSgbd` (`[assembly: AssemblyFixture(typeof(ContentorMailpit))]`). Usa a imagem `axllent/mailpit` numa etiqueta fixa (`v1.35.1`, multi-arquitectura). `IniciarAsync(ct)` arranca-o no primeiro pedido; `Servidor` e `PortaSmtp` dão o endereço SMTP do contentor, e `LerMensagensAsync(ct)` devolve as mensagens recebidas (`MensagemMailpit`: remetente, destinatários, assunto, texto e HTML) pela API HTTP do Mailpit.

Os testes que o usam têm o trait `Contentor=Mailpit`, na classe. Correm no `ubuntu-latest` e no `azure`, e saem do `windows-latest` e do `macos-26-intel` pelos filtros do CI (ver [matriz do CI](#matriz-do-ci)).

**Dados** (`Dados/VerificadorModelo`): `Verificar(IModel)` devolve uma mensagem por violação das regras abaixo, que vêm do ADR 0028 (que substitui o 0004); não verifica as outras regras do ADR, como as datas em UTC, que se aplicam por convenção no `SiGestaoDbContext`). Lista vazia quer dizer modelo conforme. Passa-se o modelo de desenho, porque o `DbContext.Model` de execução pode não ter anotações como `HasDefaultValueSql`:

```csharp
var modelo = contexto.GetService<IDesignTimeModel>().Model;
Assert.Empty(VerificadorModelo.Verificar(modelo));
```

Regras verificadas:

- nomes de tabela, coluna, chave, índice e chave estrangeira com mais de 30 caracteres; uma tabela longa conta como uma só violação, porque os nomes derivados dela não se verificam;
- `decimal` (também `decimal?` e tipos com conversor para `decimal`) sem `HasPrecision`;
- `string` (também `enum` guardado como texto) sem `HasMaxLength` e sem `.TextoLivre()`;
- `string` em chave, índice ou chave estrangeira sem `HasMaxLength`, mesmo com `.TextoLivre()`;
- entidade de empresa (`EntidadeDeEmpresa`) sem o filtro «Empresa»;
- chave estrangeira entre duas entidades de empresa que não tem o `EmpresaId` dos dois lados, na mesma posição da chave referida (ADR 0025);
- `SetNull` numa chave estrangeira que tem o `EmpresaId` (ADR 0025);
- construções de um SGBD: `HasColumnType`, `HasDefaultValueSql`, `HasComputedColumnSql` e `IsRowVersion`.

**Relógio** (`src/Simansoft.SiGestao.Testing/RelogioFixo.cs`): `RelogioFixo` é um `TimeProvider` público que devolve sempre a hora dada, para testar o dia local de uma empresa (`Empresa.Hoje`):

```csharp
var relogio = new RelogioFixo(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero));
var empresa = new Empresa("Loja de Chimoio, Lda", "MZ", "400000010", "Africa/Maputo");
Assert.Equal(new DateOnly(2027, 1, 1), empresa.Hoje(relogio));
```

**Passkeys** (`Passkeys/AutenticadorPasskeyFalso`): autenticador de passkeys em software (ES256, atestação `none`), para testar o `PasskeyHandler<TUser>` do ASP.NET Core Identity sem dispositivo real. Só para testes. `CriarCredencial(opcoesCriacaoJson)` devolve a resposta de registo a partir das opções de criação do handler, e `CriarAssercao(opcoesPedidoJson)` a resposta de autenticação a partir das opções de pedido; passam-se ao handler tal como vêm. A asserção exige uma credencial criada antes na mesma instância, senão lança `InvalidOperationException`.

```csharp
using var autenticador = new AutenticadorPasskeyFalso("https://sigestao.test");
autenticador.Contador = 7;

var respostaCriacao = autenticador.CriarCredencial(opcoesCriacao); // JSON de MakeCreationOptionsAsync
// ... PerformAttestationAsync com respostaCriacao; guardar a credencial no store

var respostaAssercao = autenticador.CriarAssercao(opcoesPedido); // JSON de MakeRequestOptionsAsync(null, ...)
// ... PerformAssertionAsync com respostaAssercao
```

- **Contador.** `Contador` (`long`, de 0 a `uint.MaxValue`) escreve-se tal qual em cada operação seguinte, sem incremento automático; fora do intervalo lança `ArgumentOutOfRangeException`.
- **Flags.** `ElegivelCopia` (`BE`) e `Copiada` (`BS`) são configuráveis e não se validam combinações, para o teste produzir também as inválidas. `UP` e `UV` ficam sempre ligadas.
- **Uma instância por credencial.** Para outro autenticador, cria-se outra instância. Liberta-se com `using` (a chave privada fica só na instância).
- **Não é seguro entre threads.** Usa-se a instância a partir de uma thread de cada vez.

**Externos** (`Externos/EmissorOidcFalso`): `EmissorOidcFalso` emite ID tokens RS256 e serve, por um `HttpMessageHandler`, os metadados, o JWKS e o Graph do Facebook, para testar a validação de tokens sem chamar nenhum fornecedor real. Nenhum teste chama um fornecedor real (Google, Apple, Microsoft ou Facebook): os pedidos vão para o handler, e uma URL que não esteja na lista responde 404. Os testes estão em `tests/Simansoft.SiGestao.Testing.Tests/Externos/EmissorOidcFalsoTests.cs` e correm sem Docker nem rede.

- **Emissores.** `EmissorGoogle` (`https://accounts.google.com`), `EmissorApple` (`https://appleid.apple.com`) e `EmissorFacebookLimitado` (`https://www.facebook.com`) são constantes. `EmissorMicrosoft(Guid inquilino)` devolve `https://login.microsoftonline.com/{inquilino}/v2.0`. Cada instância tem uma chave RSA 2048 com `kid` aleatório; o emissor é `IDisposable` e liberta a chave no `Dispose`.
- **`EmitirToken(emissor, audiencia, sujeito, afirmacoes?, emitidoEm?)`.** Devolve um JWT RS256 com `iss`, `aud` e `sub`, e `iat` e `nbf` iguais a `emitidoEm` (por omissão, a hora do `TimeProvider` recebido no construtor). O `exp` é uma hora depois. As `afirmacoes` (`nonce`, `email_verified`, `tid`, `oid`, ...) juntam-se tal como vêm; o `tid` e o `oid` não se põem sozinhos. Para testar um token expirado, passa-se um `emitidoEm` de duas horas atrás.
- **`CriarHandler()`.** Devolve um handler novo por chamada, ligado ao estado do emissor (chave e tokens do Facebook). As URLs servidas são:

| URL | Resposta |
|---|---|
| `https://accounts.google.com/.well-known/openid-configuration` | Metadados com `issuer` da Google |
| `https://appleid.apple.com/.well-known/openid-configuration` | Metadados com `issuer` da Apple |
| `https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration` | Metadados com `issuer` `https://login.microsoftonline.com/{tenantid}/v2.0`, como o real; o validador põe o `ValidIssuer` com `EmissorMicrosoft(inquilino)` |
| `https://limited.facebook.com/.well-known/openid-configuration` (com ou sem `/` final) | Metadados do Facebook Limited Login |
| `jwks_uri` de cada emissor (`https://jwks.exemplo.test/keys`) | JWKS com a chave pública (`kty`, `use`, `kid`, `alg`, `n`, `e`) |
| `https://graph.facebook.com/<versão>/debug_token` e `/me` | Graph falso, descrito abaixo |

Qualquer outra URL responde 404. Uma URL de metadados diferente da lista dá 404, e o teste falha logo.

- **Graph do Facebook.** `AppIdFacebook` é `1234567890` (numérico, como a configuração exige), e `SegredoFacebook` é aleatório por instância; nenhum segredo fica escrito no código. Ambos são `{ get; init; }`: um teste que precise de outro valor passa-os no inicializador, `new EmissorOidcFalso { AppIdFacebook = "…" }`. `EmitirTokenFacebook(id, nome?, email?, appId?, emitidoEm?, semEmitidoEm?, idNoMe?)` devolve um token opaco, guardado no emissor, que o Graph falso aceita:
  - `debug_token?input_token=…&access_token=<AppIdFacebook>|<SegredoFacebook>`: com o `access_token` errado, responde 400. Com um token conhecido, 200 e `data` com `app_id`, `is_valid`, `user_id`, `issued_at` (sai com `semEmitidoEm`) e `expires_at`. Um token desconhecido dá `is_valid` falso. O `appId` serve para testar um token de outra app.
  - `me?fields=…&access_token=…&appsecret_proof=…`: a prova é o HMAC-SHA256 do token com o `SegredoFacebook`, em hexadecimal minúsculo. Sem prova ou com prova errada, 400 com o `error` do Graph. Senão, 200 com `id` (o `idNoMe`, se indicado), `name` e `email`; os valores nulos ficam de fora.

- **No `HostApi`.** Cada host de `Api.Tests` cria um `EmissorOidcFalso` (com o relógio do sistema) e liga-o ao cliente nomeado `Simansoft.SiGestao.Externos` (`ValidadorTokensExternos.NomeCliente`) com `ConfigurePrimaryHttpMessageHandler(emissor.CriarHandler)`. O emissor fica em `host.Emissor` e liberta-se no `DisposeAsync` do host, por isso nenhum teste de endpoint chega à rede. O validador dos testes unitários monta o mesmo cliente à mão, com um `ServiceCollection`.

Exemplo, com o `ConfigurationManager` do Microsoft.IdentityModel:

```csharp
using var emissor = new EmissorOidcFalso();
var gestor = new ConfigurationManager<OpenIdConnectConfiguration>(
    "https://accounts.google.com/.well-known/openid-configuration",
    new OpenIdConnectConfigurationRetriever(),
    new HttpDocumentRetriever(new HttpClient(emissor.CriarHandler())));
var configuracao = await gestor.GetConfigurationAsync(ct);

var token = emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "cliente-teste", "utilizador-1");
var resultado = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
{
    ValidIssuer = EmissorOidcFalso.EmissorGoogle,
    ValidAudience = "cliente-teste",
    IssuerSigningKeys = configuracao.SigningKeys,
});
Assert.True(resultado.IsValid);
```

## Concorrência do numerador

O `NumeradorConcorrenciaTests` prova, na base real de cada SGBD, que o numerador não repete nem salta números com escritas em simultâneo. Usa o `BaseTeste` (`tests/Simansoft.SiGestao.Core.Tests/Dados/`), que cria as empresas A (`Africa/Maputo`) e B (`Europe/Lisbon`) numa base com nome único.

- **Colecção sem paralelismo.** A classe pertence à colecção `NumeradorConcorrenciaTests`, com `DisableParallelization = true`. O teste das 50 tarefas usa 50 ligações numa base, por isso corre sozinho; no xUnit v3, a colecção corre depois das restantes.
- **Prazo.** Os testes têm `Timeout = 300_000` (300 s), que cobre o arranque do contentor; a parte concorrente demora segundos.
- **Série B no prazo.** `NumerarAsync_SerieAComTransaccaoAberta_SerieBNumeraNoPrazo` deixa a transacção da série A aberta e exige que a série B numere em 5 s (`WaitAsync`). Se o prazo passar, o teste falha com a mensagem «A série B não numerou em 5 s com a transacção da série A aberta.»
- **Bloqueio da série.** `NumerarAsync_MesmaSerieComTransaccaoAberta_SegundaEsperaPeloCommit` deixa aberta a transacção da primeira numeração e exige que a segunda, na mesma série, não termine em 2 s. Depois do commit da primeira, a segunda tem 10 s para receber o número seguinte. Prova o bloqueio sem depender de as tarefas se sobreporem, incluindo no Azure SQL Database, com RCSI e *optimized locking*.
- **Numeração presa.** Quando um destes prazos passa, o teste cancela a numeração presa, com um `CancellationTokenSource` próprio, e espera por ela no máximo 30 s antes de falhar. Assim os contextos e as transacções libertam-se sem comandos em curso, e a mensagem da falha não se perde.
- **Interceptores.** `BaseTeste.Abrir(empresa, params IInterceptor[] interceptores)` aceita interceptores do EF. O `NumeradorTests` usa-os para simular uma gravação que falha (`FalhaNaGravacao`).
- **LocalDB.** Se o teste der timeout de ligação no LocalDB, aplica-se o arranque explícito da instância descrito em [Instância externa de SQL Server](#instância-externa-de-sql-server).

## API HTTP (`Api.Tests`)

O `tests/Simansoft.SiGestao.Api.Tests` testa os endpoints num host mínimo sobre o `TestServer` (`Microsoft.AspNetCore.TestHost`). Não sobe a Comunidade nem usa o `Mvc.Testing`: cada teste monta o seu host com `AddSiGestao<ContextoApiTeste>()`, `UseSiGestao()` e `MapSiGestao()`.

- **`Sgbds`:** as linhas de `Theory` por SGBD, como no `Core.Tests`. `Sgbds.Todos` dá PostgreSQL e SQL Server; `Sgbds.Com(...)` cruza-as com outros valores. As linhas levam o trait `Sgbd`. A fixture `ContentoresSgbd` declara-se no próprio `Sgbds.cs`.
- **`ContextoApiTeste`:** o contexto da distro de teste. Tem só o construtor com as opções, a `EmpresaActual` e o `ContextoAuditoria`.
- **`HostApi`:** o host de um teste, `IAsyncDisposable`. `CriarAsync(contentores, sgbd, configurar?, repeticao = false, baseNova = false, email = false)` monta-o com `AddSiGestao<ContextoApiTeste>()`, `UseSiGestao()` e `MapSiGestao()`, e arranca-o. Regista a permissão de teste `Teste.Ler` (`AddPermissoes`) e o `ContadorComandos`.
  - `configurar` regista serviços a mais. Os `IInterceptor` registados nele juntam-se às opções do contexto: é assim que um teste arma o `AntesDeGravar` ou o `FalhaGravacao`.
  - `repeticao` liga `EnableRetryOnFailure` no provedor, como o `AbrirComRepeticao` do `SemearTests`. Sem ele, o contexto configura-se com `ContentorSgbd.Configurar`.
  - `baseNova` usa uma base só deste host, em vez da partilhada. Serve a um teste que conta administradores activos (o bloqueio do último administrador).
  - `email` liga o envio em memória: junta à configuração `Email:Remetente:Endereco` (`no-reply@exemplo.test`) e `Email:UrlCliente` (`https://app.exemplo.test`), regista um `EnviadorEmailMemoria` como `IEnviadorEmail` e expõe-no em `Email`. Sem ele, `Email` é nulo e os endpoints com `.ExigeEnvioEmail()` respondem 503.
  Expõe:
  - `Cliente`, o `HttpClient` do `TestServer`; `Servicos`, para resolver serviços; `Relogio`, `Logs` e `Comandos`;
  - `CriarUtilizadorAsync(palavraPasse?, administradorInstalacao = false, nome?)`, pelo `UserManager`, com email único `<guid>@exemplo.test`; sem palavra-passe indicada, usa `PalavraPasseDeTeste`; sem nome, «Utilizador de teste»;
  - `GravarUtilizadorAsync()`, pelo contexto e sem palavra-passe, para o utilizador que nunca a definiu;
  - `EntrarAsync`, `RenovarAsync`, `ObterTokensAsync(utilizador, palavraPasse?)` (entra e devolve os tokens) e `LerUtilizadorAsync` (contexto novo, sem tracking);
  - `PedidoAsync(metodo, rota, tokenAcesso?, empresa?, corpo?)`, que envia o pedido com o token e o `X-Empresa` (um ou mais valores) quando indicados;
  - `CriarEmpresaAsync(administradorId)`, que grava uma empresa sem empresa activa e, numa transacção, o perfil Administrador e o acesso desse utilizador; `DarAcessoAsync(empresaId, autorId, utilizadorId, permissoes...)`, que dá um perfil novo com essas permissões, pelo `GestorAcessos`;
  - `CorpoDarAcesso(email?, perfilId)` e `CorpoMudarAcesso(perfilId, versao)`, os corpos de `POST` e `PUT` de `/v1/seguranca/acessos`; o email pode ser nulo para testar a validação;
  - `DarAcessoComPerfilAsync(empresaId, autorId, utilizadorId, perfilId)`, que dá acesso com um perfil que já existe, pelo `GestorAcessos`, numa transacção;
  - `PerfilAdministradorAsync(empresaId)`, que lê o perfil Administrador da empresa, e `InstantaneoDosAcessosAsync(empresaId)`, uma linha `id|utilizador|perfil|versao` por acesso, para provar que nada mudou;
  - `DesactivarAsync`, pelo `GestorAcessos`, numa transacção; `LigarMudarPalavraPasseAsync(id)` e `ConfirmarEmailAsync(id)`, que gravam pelo `SaveChanges` através de `AlterarNaBaseAsync<T>(id, alterar, empresa)`, sem mexer no carimbo; a `Versao` da entidade sobe;
  - `CorpoConvidar(email?, perfilId)`, o corpo de `POST /v1/seguranca/convites`; o email pode ser nulo para testar a validação;
  - `LerConvitesAsync(empresaId)`, num contexto novo e sem tracking, por `Id`, para provar o estado de cada convite e que nada mudou;
  - `ConferirProblemaAsync`, que confere o estado, o `application/problem+json` e o `detail` exacto.
- **Endpoints de prova:** o `HostApi` mapeia-os depois do `MapSiGestao()`, porque a distro de teste não tem endpoints com exigências. No grupo `/v1`: `GET /v1/teste/autenticado` (sem metadados, só autenticação), `GET /v1/teste/empresa` (`.ExigeEmpresa()`, devolve o `Id` da `EmpresaActual`), `GET /v1/teste/permissao` (`.ExigePermissao("Teste.Ler")`) e `GET /v1/teste/instalacao` (`.ExigeAdministradorInstalacao()`). Fora do grupo: `GET /teste-fora` (`.ExigeEmpresa()`), que prova que um endpoint fora do `/v1` com exigência exige autenticação. Também `GET /v1/teste/publico`, anónimo e com `RequireRateLimiting("publico")`, para o limite de 10 por minuto.
- **`ContadorComandos`:** `DbCommandInterceptor` que conta os comandos enviados à base (leitor, escalar e sem resultado, síncronos e assíncronos). `Total` lê a contagem e `Zerar()` a põe a zero. Serve para provar quantas consultas um pedido faz antes do endpoint: uma sem `X-Empresa`, duas com ele (ver [Tratamento do pedido](api.md#tratamento-do-pedido)).
- **Base partilhada:** cada SGBD tem uma base para todo o assembly, criada uma vez com `EnsureCreatedAsync`. O `HostApi` guarda-a num dicionário estático de `Lazy<Task>`. Cada teste tem o seu host e os seus utilizadores, com emails únicos, e nenhum teste conta linhas globais. Um teste que precisa de uma base só sua usa `baseNova: true`. As listas da base partilhada conferem-se por «contém» e pela ordem relativa, nunca pelo total.

- **`AntesDeGravar`:** `SaveChangesInterceptor` que corre uma acção uma só vez, antes do `SaveChanges`, quando há uma entidade armada no estado dado: `Armar<T>(estado, accao)`. A acção recebe o contexto e pode gravar um rival por outra ligação, ou lançar uma excepção. Desarma-se antes de correr, porque a acção grava por outro contexto, que também passa pelo interceptor. `CorridasTests.cs` usa-o para provocar a corrida no ponto exacto antes da gravação: o teste é determinista, sem paralelismo nem tempos.
- **`FalhaGravacao`:** `SaveChangesInterceptor` que lança `DbUpdateException` no `SavingChangesAsync` quando há um `T` `Added`: `Armar<T>()` e `Desarmar()`. Prova o ramo da excepção que não é de concorrência, em `InstalacaoTests` com `repeticao`: a excepção sobe e nada fica gravado.
- **`FalhaNoCommit`:** `DbTransactionInterceptor` que lança a excepção armada com `Armar(excepcao)` uma só vez, em `TransactionCommittingAsync`, antes de a base confirmar; a transacção desfaz-se no `Dispose`. Ao contrário do `FalhaGravacao`, que falha no `SaveChanges`, falha no commit, o ponto onde a repetição (`repeticao: true`) actua. Usa-se com `configurar: s => s.AddSingleton<IInterceptor>(falha)`. O teste da #108 (`Convidar_RepeticaoDepoisDoCommitFalhado_UmSoPendente`) arma uma `TimeoutException`, e no PostgreSQL uma `NpgsqlException` que a leva dentro, que o provedor reconhece como transitória. Se a detecção de transitórias de um provedor mudar, o teste deixa de provar a repetição e falha por outro motivo. `Armada` diz se a excepção ainda não rebentou: depois do pedido, `Assert.False(falha.Armada)` prova que o commit a consumiu.
- **`GravarNoFim`** (`GravarNoFim.cs`): `IStartupFilter` que, depois de cada endpoint, chama o `SaveChangesAsync` do contexto do pedido, no mesmo âmbito. É a «operação seguinte do mesmo pedido», que leva o que o endpoint deixou por gravar. Sem ele, o teste nunca vê a gravação seguinte e não prova que uma recusa não deixa nada por gravar. Regista-se pelo `configurar`: `var fim = new GravarNoFim(); await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IStartupFilter>(fim));`. Depois do pedido, `fim.ExigirSemFalha()` falha se essa gravação lançou, porque a resposta já pode ter partido e a excepção não chega ao cliente.
- **`RelogioAjustavel`:** um `TimeProvider` cujo `Agora` o teste ajusta, e que começa na hora actual. É o relógio que a validade dos tokens usa (o handler bearer e o `renovar` lêem o `TimeProvider` do contentor). O `RelogioFixo` do kit não serve, porque não avança. Os testes do bloqueio comparam com o relógio real, que o `RelogioAjustavel` não altera.
- **`LogsCapturados`:** um `ILoggerProvider` com nível `Trace`, que guarda a mensagem formatada e a excepção de cada registo. O teste do fluxo completo exige que haja registos, para não passar com a captura desligada, e confere que nenhuma palavra-passe, token ou hash aparece neles.
- **Interruptor do JSON:** o `.csproj` tem `JsonSerializerIsReflectionEnabledByDefault=false`. Se o servidor serializar um tipo sem source generator, falha já em JIT, e não só em AOT. Os pedidos enviam-se com `JsonContent.Create(pedido, SiGestaoJsonContext.Default.PedidoEntrar)`, o que confirma também os nomes em camelCase.
- **Envio de email:** `EnviadorEmailMemoria` (raiz de `Api.Tests`) é o `IEnviadorEmail` de teste: guarda as mensagens em `Mensagens`, e `EsperarAsync(ct)` espera pela próxima. As fases seguintes reutilizam-no. Os testes de `Email/` não têm trait e correm sem Docker.
- **Recuperação e avisos** (`Api.Tests/Seguranca/RecuperacaoTests.cs` e `AvisosSegurancaTests.cs`): correm nos SGBD, com `email = true`. O link lê-se do `Texto` da mensagem enviada, com o padrão `https://app.exemplo.test/palavra-passe/redefinir?...` e os parâmetros já desfeitos, como na confirmação do email (fase 5). A conta de teste recebe o email confirmado com `ConfirmarEmailAsync`. `EsperarSemMensagemNovaAsync` confere que a fila não envia nada: é o que prova que as contas que não recebem o link ficam sem mensagem. Os testes de modelo dos avisos estão em `Email/ModelosEmailTests.cs`, sem base.
- **Convites e aviso de acesso** (`Api.Tests/Seguranca/ConvitesTests.cs` e `AvisosSegurancaTests.cs`): correm nos SGBD, com `email = true`, salvo indicação. O link e o token lêem-se do `Texto` da mensagem; o token valida-se com `ConvitesEndpoints.PropositoToken` e devolve o `Id` do convite. O limite de envio gasta-se com `TentarEnvioAutenticado` e a chave `{empresa:N}:{email}`, em vez de fazer três pedidos. O OpenAPI das quatro rotas confere-se em `LimitesIpTests`, sem base (`Documento_Convites_Documenta`), e o da aceitação em `Documento_AceitarConvite_Documenta`.
- **Aceitação do convite** (`Api.Tests/Seguranca/ConvitesAceitarTests.cs`, a parte `partial` de `ConvitesTests`): correm nos SGBD, com `email = true`. O token tira-se da mensagem de `POST convites`, e os testes de corrida (`Aceitar_CorridaNoIndice_Responde409`) armam o `AntesDeGravar` no ponto exacto da gravação. Quem avança o `RelogioAjustavel` renova os tokens pelo `AvancarAsync`, porque a Data Protection usa o relógio do sistema.
- **Unitários no mesmo projecto:** `SiGestaoExtensionsTests` não tem trait `Sgbd`, por isso corre também em `windows-latest` e `macos-26-intel`.
- **`IpTeste`** (`IpTeste.cs`): `Usar(WebApplication)` põe um middleware que, com o cabeçalho `X-Ip-Teste`, define o `RemoteIpAddress`, que o `TestServer` deixa nulo. O `HostApi` chama-o antes do `UseSiGestao()`, e `EntrarAsync` e `RenovarAsync` aceitam `ip` para o enviar. Um host sem base (como o do `EnvioEmailTests`) põe o mesmo middleware à mão. Para dar um IP a outros pedidos, põe-se o cabeçalho no cliente, `host.Cliente.DefaultRequestHeaders.Add(IpTeste.Cabecalho, "203.0.113.21")`, e `Remove` com o mesmo nome volta a nulo; para um só pedido, `pedido.Headers.Add(IpTeste.Cabecalho, ip)`. Sem o cabeçalho, o IP fica nulo nos registos.
- **IP distinto por teste.** Os limites contam por IP, e os testes correm no mesmo SGBD e no mesmo processo. Um teste que faça mais de 20 entradas falhadas ou mais de 60 pedidos de autenticação no minuto usa um IP só seu, com `ip`, senão contamina os outros.
- **Limites** (`Api.Tests/Limites/`): `ChaveIpTests` e `ContadorReservasTests` são unitários, com o `RelogioAjustavel`; `LimitesPedidosTests` testa as partições por email e o registo de chaves de acesso por utilizador (`TentarRegistoChaveAcesso`); `LimitesIpTests` (sem base) prova o 429 e o `Retry-After` de `entrar`, `renovar`, `metodos` e `publico` (também `convites/aceitar`), e o OpenAPI; `LimitesIpTests` também prova que `recuperar` e `redefinir` partilham o limite `publico`, e que `metodos` tem contador próprio (não gasta o de `autenticacao`). O limite do corpo prova-se em `LimitesIpTests` com o host Kestrel (`ConstruirAsync(kestrel: true)`, com `UseUrls` em vez do `UseTestServer`), porque o `TestServer` ignora o limite do corpo: 413 nos três grupos anónimos, com `Content-Length` e `chunked`, e 400 num corpo no limite. `ChavesAcessoTests` prova as 30 tentativas por hora nos SGBD; `FalhasEntradaTests` (nos SGBD) prova a reserva antes da verificação, o CAPTCHA e a devolução do lugar. As políticas do .NET usam o relógio do sistema: os testes provam o 429 e o `Retry-After`, não a libertação da janela. A libertação prova-se no `ContadorReservas`, com o `RelogioAjustavel`.

O `tests/Simansoft.SiGestao.Api.Contracts.Tests` tem o mesmo interruptor do JSON e testa a ida e volta de cada DTO pelo `SiGestaoJsonContext`, com as propriedades em camelCase.

Os testes de integração têm o trait `Sgbd` e correm nas linhas de SGBD da [matriz do CI](#matriz-do-ci).

## Documentação OpenAPI

O `tests/Simansoft.SiGestao.Comunidade.Tests` confere a documentação da API no documento que a Comunidade serve. Os testes sem base correm em todas as linhas do CI; os que precisam de base têm o trait `Sgbd`.

- **`HostComunidade`:** o host da Comunidade de um teste. `CriarAsync(configuracao?, mapearExtra?, contentRootPath?, sgbd?, cadeiaLigacao?)` monta-o com `WebApplication.CreateBuilder`, `UseTestServer()` e `Comandos.ConstruirHost`, e arranca-o. Por omissão, o SGBD é o PostgreSQL com uma cadeia fictícia (`Host=ficticio;Database=x`), que não liga à base. `mapearExtra` acrescenta endpoints de prova depois do `MapSiGestao()`; `contentRootPath` põe a pasta do conteúdo, para testar a `ProteccaoDados:Pasta`. `LerDocumentoAsync()` devolve o `/openapi/v1.json` como `JsonDocument`.
- **`VerificarDocumentacao(JsonDocument)`:** devolve a lista de falhas, vazia se o documento está completo. Em cada operação confere o resumo, a descrição, uma etiqueta «Módulo — Recurso», uma resposta 2xx e as respostas que o endpoint e o pipeline podem dar. Cada 4xx tem `application/problem+json`, e cada descrição de resposta é diferente da frase inglesa do estado (`ReasonPhrases`).
- **Proxies:** `ComandosTests` prova o `ProxiesConfiaveis` com `mapearExtra`, um endpoint que devolve o IP do pedido, e um `TestServer.SendAsync` com `X-Forwarded-For`: o proxy listado conta, outra origem não, e sem lista vale a origem. Um valor inválido lança `InvalidOperationException` com a chave.
- **Endpoint sem documentação:** `Documento_EndpointSemDocumentacao_VerificacaoFalha` acrescenta um `MapGet` sem metadados e exige que a verificação falhe; é a prova de que o teste apanha o que deve.
- **Interruptor do JSON:** o `.csproj` tem `JsonSerializerIsReflectionEnabledByDefault=false`, como o `Api.Tests`. Um esquema sem source generator falha já em JIT, por isso o documento prova que todos os esquemas vêm dos source generators.

## Mailpit na Comunidade

`tests/Simansoft.SiGestao.Comunidade.Tests/RegistoMailpitTests.cs` é a prova de ponta a ponta do critério 4 do auto-registo: numa base só migrada, com o `ContentorMailpit` como `Email:Smtp`, o `POST /v1/seguranca/registo` entrega o link, e o `POST /v1/seguranca/registo/concluir` com o token desse link devolve tokens que servem para `GET /v1/seguranca/eu`. Tem o trait `Contentor=Mailpit`, e corre no `ubuntu-latest` e no `azure` (ver [matriz do CI](#matriz-do-ci)).

- **Email único.** Cada linha do `Theory` (um por SGBD) usa um email com `Guid`, porque o Mailpit é partilhado. A mensagem procura-se por destinatário, com nova leitura a cada 200 ms até 30 s, porque a fila envia em segundo plano.
- **Sem segredos na saída.** O token tira-se do texto da mensagem; o teste não escreve token, palavra-passe nem email na saída. O `Seguranca=Nenhuma` só existe na configuração do teste.
- **Limite de pedidos.** O host faz só dois pedidos `publico` (o limite é de 10 por minuto e por IP), e o relógio não avança, para o JWT não expirar.

## Registos de auditoria

Os registos de um teste lêem-se sem o filtro «Empresa», porque os de utilizadores não têm empresa e os de outra empresa ficariam de fora:

```csharp
var registos = await contexto.Set<RegistoAuditoria>()
    .IgnoreQueryFilters()
    .AsNoTracking()
    .Where(r => r.Correlacao == auditoria.Correlacao)
    .ToListAsync(ct);
```

- **Pela correlação.** `Correlacao` é a do `ContextoAuditoria` que o teste criou, e junta os registos de todas as gravações dessa operação. Para uma entidade só, filtra-se também pelo `EntidadeId`.
- **No `HostApi`.** `LerRegistosAsync(filtro)` faz a mesma leitura, num contexto novo e sem tracking, e devolve uma lista: `await host.LerRegistosAsync(r => r.Correlacao == correlacao)`. Os testes de `Api.Tests` usam-no em vez do bloco acima.
- **Os dados pelo JSON.** `Dados` é texto, e comparar o texto depende da formatação. Compara-se com `JsonNode.DeepEquals(JsonNode.Parse(registo.Dados), JsonNode.Parse(esperado))`.

## Nomes

Os testes chamam-se `Metodo_Cenario_Resultado`. Cada teste verifica um só comportamento.

## Dados fictícios

O `Simansoft.SiGestao.SampleData` gera dados fictícios para os testes e para as demonstrações. Refere só o `Core`.

- **`GeradorDadosFicticios`:** gera empresas a partir de uma semente (`int`). A mesma semente dá as mesmas empresas, pela mesma ordem. Os nomes vêm de listas no código, o país é `MZ` e o NUIT tem 9 algarismos, único dentro do gerador. Não usa o Bogus.
- **`Cenario`** (pasta `Cenarios/`): conjunto de dados com nome. `CriarEmpresas()` devolve instâncias novas em cada chamada, e `CriarSeries(Empresa)` as séries de cada empresa (por omissão, nenhuma). Também pode dar utilizadores (`CriarUtilizadores()`, sem palavra-passe), perfis (`CriarPerfis(Empresa)`, sem o Administrador), acessos (`CriarAcessos(Empresa)`) e convites (`CriarConvites(Empresa)`), por omissão nenhum. Há o cenário `Demonstracao`: três empresas fixas, fáceis de reconhecer numa demonstração, e vinte geradas com a semente 42. São 23 empresas e 26 séries: `FT A` e `NC A` nas três fixas, e `FT A` nas vinte geradas. O `Demonstracao` só dá séries a estas 23 empresas, que reconhece pelo país e pelo NUIT; qualquer outra não recebe nenhuma. A `FT A` da primeira fixa (`400000001`) continua do 1234, com última data 2026-06-30; por isso a próxima factura de 2026 dessa série é a `FT A2026/1235`.
- **Utilizadores do `Demonstracao`:** 28 contas com emails únicos em `@exemplo.test`, todas com o email confirmado: `admin@exemplo.test` (administrador da instalação), e, nas três fixas, `admin.<nuit>@` e `operador.<nuit>@`; `contabilista@exemplo.test`, que tem acesso às três fixas; e `admin.<nuit>@` em cada empresa gerada. Os nomes vêm de um `GeradorDadosFicticios(42)` próprio, pedidos sempre pela mesma ordem, por isso são os mesmos em todas as execuções. Ficam 29 perfis (um Administrador por empresa, 23, mais «IT» e «Consulta» nas fixas) e 29 acessos.
- **Convite do `Demonstracao`:** um convite `Pendente` para `convidado@exemplo.test`, com o perfil «Consulta», só na primeira empresa fixa (`400000001`). Foi criado pelo `GestorConvites` em nome do `admin.400000001@exemplo.test`, com validade de 7 dias a partir do `semear`. A conta `convidado@exemplo.test` não existe, por isso o convite é novo e não dá acesso logo.
- **`Semeador`:** grava um cenário numa base sem empresas nem utilizadores. Recebe o `CatalogoPermissoes` da distro e uma função `calcularHash` (obrigatória se o cenário tem utilizadores), que devolve o hash da palavra-passe com sal novo em cada chamada: a palavra-passe nunca entra no `SampleData`. Os hashes calculam-se antes da transacção, para que o PBKDF2 não segure bloqueios. As empresas gravam-se com um contexto sem empresa activa, e as séries, perfis e acessos de cada empresa com um contexto próprio, com essa empresa activa. Tudo corre na mesma ligação e na mesma transacção serializável, por isso grava-se por inteiro ou não se grava. Recusa uma base que já tenha empresas ou utilizadores.

**Testes.** O `tests/Simansoft.SiGestao.SampleData.Tests` são unitários e correm sem Docker:

```
dotnet test tests/Simansoft.SiGestao.SampleData.Tests
```

Cobrem a semente (o primeiro NUIT da semente 42 está fixado no teste), os NUIT válidos e únicos, e as empresas, as séries, os utilizadores, os perfis e os acessos do `Demonstracao`. O `SemearTests.cs` do `Comunidade.Tests` corre o `semear` nos dois SGBD e precisa de Docker, como os testes de `migrar`; grava o `Demonstracao` por inteiro, confere os acessos por NUIT, confere que os utilizadores têm o email confirmado e que o convite pendente fica com o autor e a validade certos, e confirma que a palavra-passe não aparece na saída nem no erro. Um convite do cenário para uma conta que já existe, ou com um perfil desconhecido, faz o `semear` falhar sem gravar nada.

**Montar uma demonstração.** Com PostgreSQL 19 num contentor:

```
docker run -d --name sigestao-demo -e POSTGRES_PASSWORD=<palavra-passe> -p 5432:5432 postgres:19
$env:Sgbd = "PostgreSql"
$env:ConnectionStrings__SiGestao = "Host=localhost;Database=demo;Username=postgres;Password=<palavra-passe>"
dotnet run --project src/Simansoft.SiGestao.Comunidade -- migrar
dotnet run --project src/Simansoft.SiGestao.Comunidade -- semear --cenario Demonstracao
```

O `migrar` cria a base `demo` se ela não existir. Se o `migrar` falhar logo após o arranque, espera uns segundos: o PostgreSQL ainda não aceita ligações. Com SQL Server, usa-se `$env:Sgbd = "SqlServer"` e a cadeia desse SGBD.

O `semear --cenario Demonstracao` cria 28 contas, todas com a mesma palavra-passe e o email confirmado, e um convite pendente para `convidado@exemplo.test` (ver [dados fictícios](#dados-fictícios)). A palavra-passe o comando pede antes de ligar à base (duas vezes, sem eco, num terminal). Com entrada redireccionada, passa-se a palavra-passe pela entrada padrão, como se indica em [criar uma distro](criar-uma-distro.md#semear-um-cenário-semear). A conta `admin@exemplo.test` entra com ela no endpoint `POST /v1/seguranca/autenticacao/entrar`. Não se usa esta palavra-passe fora de uma demonstração.

Para repetir a demonstração, apaga-se o contentor (`docker rm -f sigestao-demo`) e arranca-se outro. Um `semear` numa base com empresas é recusado.

## Sem instalar nada

Abra o repositório no Codespaces ou num devcontainer: o ambiente já traz o que é preciso para compilar e testar.

## Cobertura

O comando abaixo escreve o relatório em `TestResults/`:

```
dotnet test --no-build --coverlet --coverlet-output-format cobertura
```

# Testes

## Tipos de teste

- **Unitários:** xUnit v3, sem infra-estrutura.
- **Integração:** Testcontainers, com SGBD real em Docker (ver [Integração](#integração-com-testcontainers)).

Não se usa SQLite nem provedor em memória como substituto do SGBD. A escolha de SGBD está em [ADR 0004](../adr/0004-sgbd.md).

Em máquinas ARM64 a imagem do SQL Server não arranca em Docker; ver [Integração](#integração-com-testcontainers).

## Como correr

| Acção | Comando |
|---|---|
| Compilar | `dotnet build` |
| Testar | `dotnet test --no-build --coverlet` |
| Verificar formatação | `dotnet format --verify-no-changes` |

## Integração com Testcontainers

Os testes de integração arrancam o SGBD num contentor e exigem Docker ([ADR 0010](../adr/0010-testes.md)). Os unitários não precisam de Docker: os contentores só arrancam quando um teste os pede. A exceção é a instância externa de SQL Server, descrita [mais abaixo](#instância-externa-de-sql-server).

As imagens são as do Nível 1 do [ADR 0004](../adr/0004-sgbd.md), testadas no CI ([ADR 0027](../adr/0027-ci-multiplataforma.md)):

| SGBD | Imagem | Onde |
|---|---|---|
| PostgreSQL 19 | `postgres:19` | Sempre |
| SQL Server 2025 | `mcr.microsoft.com/mssql/server:2025-latest` | Sempre, excepto ARM64 |
| SQL Server 2019 (substituto) | `mcr.microsoft.com/azure-sql-edge` | ARM64 |

Em ARM64 o kit troca o SQL Server pelo Azure SQL Edge sozinho. O Azure SQL Edge é o motor 15.0, ao nível do SQL Server 2019, e está descontinuado: pode divergir do SQL Server 2025. Uma falha que só aparece localmente em ARM64 investiga-se contra o CI Linux, que é a referência para o SQL Server.

Se o Azure SQL Edge não arrancar, corre-se só o PostgreSQL:

```
dotnet test --no-build --filter-not-trait "Sgbd=SqlServer"
```

As linhas de `Theory` por SGBD do projecto `tests/Simansoft.SiGestao.Testing.Tests` (em `Sgbds.cs`) levam o trait `Sgbd`, que o filtro usa.

## Matriz do CI

O job «Compilar e testar» corre em três sistemas ([ADR 0027](../adr/0027-ci-multiplataforma.md)). Cada um tem o seu alcance:

| Sistema | Testes | Contentores | SQL Server |
|---|---|---|---|
| `ubuntu-latest` | Todos | Sim (Testcontainers) | Contentor `mssql/server:2025-latest` |
| `windows-latest` | Sem `Sgbd=PostgreSql` | Não | SQL Server LocalDB da imagem (`MSSQLLocalDB`) |
| `macos-26-intel` (x64) | Sem `Sgbd=PostgreSql` nem `Sgbd=SqlServer` | Não | Não |

O runner de macOS é `macos-26-intel` porque o `macos-latest` (arm64) não arrancou por falta de capacidade ([ADR 0027](../adr/0027-ci-multiplataforma.md)). Volta-se ao `macos-latest` quando a capacidade normalizar; até lá, o macOS em arm64 não tem prova no CI.

O check obrigatório da `main` é o agregador «Compilar e testar», que só passa se os três passarem. Só o artefacto de cobertura de Linux é carregado.

No Windows, o LocalDB prova a ligação do `Microsoft.Data.SqlClient` pela sua DLL nativa. A versão do motor vem da imagem do runner, que o repositório não fixa (na primeira execução, 17.0, o motor do SQL Server 2025); não é a referência para o SQL Server, que continua a ser o contentor de Linux.

Para reproduzir localmente o alcance de macOS (sem contentores nem SQL Server), usa-se o filtro da tabela:

```
dotnet test --no-build --filter-not-trait "Sgbd=PostgreSql" --filter-not-trait "Sgbd=SqlServer"
```

## Instância externa de SQL Server

A variável de ambiente `SIGESTAO_TESTES_SQLSERVER` leva a cadeia de ligação de uma instância de SQL Server que já existe. Com a variável preenchida, o kit não arranca contentor de SQL Server: os testes `Sgbd=SqlServer` usam a instância, e o kit cria uma base com nome único (`t` seguido de um GUID) por cada `NovaBase()`. Em branco é o mesmo que não definida, e é assim que o CI de Linux e macOS a deixa.

No PowerShell, com o LocalDB:

```
$env:SIGESTAO_TESTES_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=true'
dotnet test --no-build --filter-trait "Sgbd=SqlServer"
```

Regras desta instância:

- **Sem palavra-passe versionada.** A cadeia leva só o que não é segredo; com autenticação integrada não há palavra-passe. Nunca se põe um segredo na variável em ficheiros versionados.
- **Bases que ficam.** As bases criadas na instância não são apagadas pelo kit. No runner a instância é descartável; localmente apagam-se à mão.
- **Certificado.** O kit força `TrustServerCertificate=true` também na instância externa. É código de testes; não se usa a cadeia para produção.
- **Windows ARM64.** O .NET arm64 não consegue ligar ao LocalDB (erro 56: falta o `SQLUserInstance.dll` para arm64). Num Windows ARM64 usa-se o Docker, com o contentor (Azure SQL Edge, ver acima).

Se o LocalDB der timeouts com muitos testes em paralelo, o arranque explícito da instância evita a espera do primeiro pedido; o último recurso é limitar o paralelismo só nos testes de Windows.

## Kit `Simansoft.SiGestao.Testing`

O kit (`src/Simansoft.SiGestao.Testing`) dá os contentores e a verificação do modelo. Não refere o xUnit: as classes de teste são de quem o usa.

**Contentores** (`Contentores/`):

- `ContentoresSgbd` é a fixture de assembly: `[assembly: AssemblyFixture(typeof(ContentoresSgbd))]` no projecto de testes, e os testes pedem-na no construtor. `ObterAsync(sgbd, cancelamento)` devolve o contentor do SGBD (`ContentoresSgbd.PostgreSql` ou `ContentoresSgbd.SqlServer`) e arranca-o no primeiro pedido; os seguintes partilham-no. Um nome desconhecido lança `ArgumentException` logo na chamada. `DisposeAsync` pára os contentores criados.
- `ContentorSgbd`, devolvido por `ObterAsync`: `NovaBase()` devolve a cadeia de ligação para uma base com nome único, que cada classe de teste usa. `Configurar(opcoes, cadeia)` põe o provedor do SGBD nas opções do contexto. A base cria-se com `EnsureCreatedAsync` ou `MigrateAsync`, sem SQL escrito à mão.

```csharp
var contentor = await contentores.ObterAsync(ContentoresSgbd.PostgreSql, ct);
var opcoes = contentor.Configurar(new DbContextOptionsBuilder<MeuContexto>(), contentor.NovaBase());
await using var contexto = new MeuContexto(opcoes.Options);
await contexto.Database.EnsureCreatedAsync(ct);
```

**Dados** (`Dados/VerificadorModelo`): `Verificar(IModel)` devolve uma mensagem por violação das regras abaixo, que vêm do ADR 0004 (não verifica as outras regras do ADR, como as datas em UTC, que se aplicam por convenção no `SiGestaoDbContext`). Lista vazia quer dizer modelo conforme. Passa-se o modelo de desenho, porque o `DbContext.Model` de execução pode não ter anotações como `HasDefaultValueSql`:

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

## Nomes

Os testes chamam-se `Metodo_Cenario_Resultado`. Cada teste verifica um só comportamento.

## Dados fictícios

Um gerador com semente fixa e dados moçambicanos (NUIT, províncias, nomes), num kit de testes reutilizável pelas distros e por ambientes de demonstração. Entra na Fase 1.

## Sem instalar nada

Abra o repositório no Codespaces ou num devcontainer: o ambiente já traz o que é preciso para compilar e testar.

## Cobertura

O comando abaixo escreve o relatório em `TestResults/`:

```
dotnet test --no-build --coverlet --coverlet-output-format cobertura
```

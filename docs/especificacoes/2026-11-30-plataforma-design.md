# siGestão — Plataforma (Fase 1): desenho

- **Estado:** aprovada pelo responsável em 2026-11-30, incluindo o isolamento entre empresas (D12, secção 8) reforçado depois da revisão do pull request; a escrita na `Empresa` fica para o sub-projecto 3. As referências entre entidades de empresa (D17, secção 8) foram aprovadas em 2026-12-01
- **Data:** 2026-11-30
- **Âmbito:** divisão da Fase 1 em sub-projectos e desenho do primeiro, «Dados e distro», no repositório `sigestao`

## 1. Objectivo

A Fase 1 dá à base o que todos os módulos de negócio vão usar: dados isolados por empresa, identidade e acessos, numeração de documentos e auditoria, com uma distro de referência testada em todos os SGBD do Nível 1. Esta especificação divide a fase em quatro sub-projectos e desenha o primeiro.

O primeiro sub-projecto, **Dados e distro**, cria o primeiro `DbContext` da base, com os dados isolados por empresa, migrações para PostgreSQL 19 e SQL Server 2025 testadas em cada pull request, cenários de dados fictícios partilhados pelos testes automáticos e pelas demonstrações manuais, e um kit que monta bases de teste.

## 2. Divisão da Fase 1

Cada sub-projecto tem especificação, plano e pull request próprios. A ordem segue as dependências.

| Ordem | Sub-projecto | Conteúdo | Depende de |
|---|---|---|---|
| 1 | **Dados e distro** (esta especificação) | Multi-empresa, distro Comunidade, matriz de SGBD no CI, kit de dados fictícios | — |
| 2 | **Numeração de documentos** | `Serie` e sequência com bloqueio (ADR 0008), testada com escritas em simultâneo nos dois SGBD | 1 |
| 3 | **Identidade e acessos** | Utilizadores, autenticação e permissões por empresa; primeira API HTTP com OpenAPI; a empresa actual passa a vir do utilizador autenticado | 1 |
| 4 | **Auditoria** | Quem fez o quê e quando | 1 e 3 (precisa do utilizador) |

Os cenários de dados fictícios crescem com cada sub-projecto: utilizadores no 3, séries no 2, e assim por diante.

## 3. Âmbito do sub-projecto 1

### Dentro

- Regras de dados comuns no `Core`: `Id` em `Guid` versão 7, `Versao` para detectar alterações em simultâneo, `DateTime` em UTC na escrita e na leitura.
- Multi-empresa: entidade `Empresa`, filtro global com o nome «Empresa», empresa actual por pedido, escrita das entidades de empresa protegida contra outras empresas e referências entre entidades de empresa garantidas pela base de dados (D17).
- Distro Comunidade: host ASP.NET Core mínimo, `ComunidadeDbContext`, a migração `Inicial` em cada provedor e os comandos `migrar` e `semear`.
- Testes de integração com Testcontainers no job «Compilar e testar», contra PostgreSQL 19 e SQL Server 2025.
- Dados fictícios (`SampleData`): gerador com semente fixa, cenários em código e semeador, usados pelos testes automáticos e para montar demonstrações.
- Kit de testes (`Testing`): contentores de SGBD reutilizáveis e verificação automática das regras do modelo.
- ADR 0014 a 0017, glossário e `ROADMAP.md`.

### Fora

- Numeração, identidade e auditoria (sub-projectos 2 a 4).
- Endpoints HTTP de negócio.
- Medição do custo de arranque sem modelo compilado (ADR 0003). O modelo deste sub-projecto tem uma só entidade; mede-se quando houver um módulo de negócio (Fase 2).
- SQL Server 2022 e versões anteriores; PostgreSQL anterior ao 19 (D9).
- Nível 2 (MySQL, Oracle).
- Morada, contactos e logótipo da empresa; entram com o módulo que os usar.
- Deploy para ambientes de clientes e publicação no nuget.org.

## 4. Decisões

| ID | Tema | Decisão | ADR |
|---|---|---|---|
| D1 | Divisão | A Fase 1 tem quatro sub-projectos, pela ordem da secção 2. | — |
| D2 | Composição do modelo | O `Core` tem um `SiGestaoDbContext` abstracto com as regras comuns e a `Empresa`. Cada módulo expõe `AddXxx(this ModelBuilder modelBuilder, SiGestaoDbContext contexto)`. A distro tem o seu `DbContext`, que herda do `SiGestaoDbContext` e chama os módulos que inclui. A composição é feita em tempo de compilação (ADR 0005). | 0014 |
| D3 | AOT no acesso a dados | O construtor do `SiGestaoDbContext` leva `[RequiresUnreferencedCode]` e `[RequiresDynamicCode]`, o que passa o requisito do `DbContext` do EF a quem o chama, sem supressões. O filtro aplica-se entidade a entidade com um método genérico anotado. É proibido montar filtros com `Expression.Lambda`. Os projectos da distro declaram `IsAotCompatible=false` (ADR 0003). | 0014 |
| D4 | Tipos base | `Entidade`: `Id` (`Guid` v7, gerado pela aplicação) e `Versao` (`int`, token de concorrência). `EntidadeDeEmpresa`: acrescenta `EmpresaId`, que não muda depois de criado e também é token de concorrência. | 0014 |
| D5 | Nomes de tabelas | A tabela tem o nome da entidade, no singular. Os contextos não declaram propriedades `DbSet` e usam `Set<T>()`. | 0014 |
| D6 | `DateTime` | Há um conversor em todas as propriedades `DateTime` e `DateTime?`, por convenção. Na escrita, um `Kind` que não seja UTC dá excepção; na leitura, o `Kind` é sempre UTC. | 0014 |
| D7 | Empresa | `Nome`, `Pais` (ISO 3166-1 alfa-2) e `NumeroFiscal`; o par `(Pais, NumeroFiscal)` é único. O número fiscal valida-se por país; nesta fase só `MZ` tem regra própria (NUIT, D8), e os outros países aceitam 1 a 20 letras e algarismos, guardados em maiúsculas (secção 7). | — |
| D8 | NUIT | Exactamente 9 algarismos. `000000000` fica reservado ao consumidor final e não pode ser o número fiscal de uma empresa. Não há dígito de controlo conhecido; se a Autoridade Tributária publicar um, acrescenta-se num só sítio. | — |
| D9 | Versões de SGBD | O Nível 1 testa-se na última versão estável de cada SGBD, que hoje é o PostgreSQL 19 e o SQL Server 2025 (ADR 0004, emendado em 2026-11-30). Só essas versões são suportadas: o SQL Server 2022 e as versões anteriores deixam de o ser, e a prova pendente desde os ADR 0004 e 0007 passa a fazer-se no SQL Server 2025. | 0004 e 0016 |
| D10 | Integração no CI | Os testes de integração correm dentro do job «Compilar e testar», contra os dois SGBD, com Testcontainers. O nome do check obrigatório não muda e as definições do repositório ficam como estão. | 0016 |
| D11 | ARM64 local | Em ARM64 o kit troca sozinho o SQL Server pelo Azure SQL Edge. A referência para o SQL Server é o CI. | 0016 |
| D12 | Isolamento entre empresas | Há uma empresa actual por âmbito, definida uma só vez; mudar de empresa exige um `DbContext` novo. Sem empresa activa, nada é visível. A escrita noutra empresa é recusada, tanto no `SaveChanges` (incluindo entidades anexadas sem consulta) como nas escritas em lote. A leitura entre empresas só é possível de forma explícita. | 0015 |
| D13 | Host Comunidade | ASP.NET Core sem endpoints de negócio. Escolhe o SGBD pela configuração e é o projecto de arranque do `dotnet ef`. Tem dois comandos: `migrar` (aplica as migrações) e `semear --cenario <Nome>` (aplica um cenário a uma base vazia). | — |
| D14 | Kit de testes | O `Testing` tem os contentores de SGBD e a verificação do modelo. Não depende do xUnit. | — |
| D15 | Licenças de dependências | Acrescenta-se a PostgreSQL License à lista das licenças aceites, porque o Npgsql (único provedor EF Core para PostgreSQL) a usa. | 0017 (substitui 0001) |
| D16 | Dados fictícios | Os dados fictícios vivem num projecto próprio, `SampleData`, que só depende do `Core`. Organizam-se em cenários em código, que juntam registos fixos e volume gerado com semente fixa. Os testes automáticos e as demonstrações manuais usam os mesmos cenários. O executável da distro não leva o Testcontainers. Concretiza o kit do ADR 0010 (gerador com semente fixa e dados moçambicanos, reutilizável pelas distros e por ambientes de demonstração), repartido por `SampleData` e `Testing`. | — |
| D17 | Referências entre empresas | Todas as entidades de empresa têm a chave alternativa `(EmpresaId, Id)`, que substitui o índice em `EmpresaId`. Uma chave estrangeira entre entidades de empresa inclui o `EmpresaId` e aponta para essa chave, pelo que a base de dados recusa uma referência a outra empresa. Estas chaves estrangeiras não usam `SET NULL`. | 0025 |

## 5. Projectos e pacotes

Nomes segundo o ADR 0013.

| Projecto | Tipo | Pacote NuGet | Conteúdo |
|---|---|---|---|
| `src/Simansoft.SiGestao.Core` (existe) | Biblioteca, `IsAotCompatible=true` | Sim | `SiGestaoDbContext`, `Entidade`, `EntidadeDeEmpresa`, `Empresa`, `EmpresaActual`, `NumeroFiscal`, conversor UTC, `EntidadeDeEmpresa<T>()` e `TextoLivre()` como extensões do EF Core. Passa a depender de `Microsoft.EntityFrameworkCore.Relational`, sem provedor. |
| `src/Simansoft.SiGestao.SampleData` | Biblioteca, `IsAotCompatible=true` | Sim | `GeradorDadosFicticios`, cenários (`Cenarios/`) e `Semeador`. Só depende do `Core`. |
| `src/Simansoft.SiGestao.Testing` | Biblioteca, `IsAotCompatible=true` | Sim | Contentores de SGBD e `VerificadorModelo`. Depende do `Core`, de `Testcontainers.PostgreSql`, de `Testcontainers.MsSql` e dos dois provedores. |
| `src/Simansoft.SiGestao.Comunidade` | Host ASP.NET Core, JIT, `IsAotCompatible=false` | Não | `ComunidadeDbContext`, escolha do SGBD, fábrica de tempo de desenho e comandos `migrar` e `semear`. Refere o `SampleData`, não o `Testing`. |
| `src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql` | Biblioteca, JIT, `IsAotCompatible=false` | Não | Migrações para PostgreSQL (ADR 0007). |
| `src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer` | Biblioteca, JIT, `IsAotCompatible=false` | Não | Migrações para SQL Server (ADR 0007). |
| `tests/Simansoft.SiGestao.Core.Tests` (existe) | Testes | — | Ver secção 10. |
| `tests/Simansoft.SiGestao.SampleData.Tests` | Testes | — | Ver secção 10. |
| `tests/Simansoft.SiGestao.Testing.Tests` | Testes | — | Ver secção 10. |
| `tests/Simansoft.SiGestao.Comunidade.Tests` | Testes | — | Testa a distro como um todo, incluindo os dois projectos de migrações. Os projectos de migrações não têm projecto de testes próprio: é a excepção à regra «um `*.Tests` por projecto de produção». |

- Os projectos da distro têm `IsPackable=false`: a distro não se publica.
- A Comunidade refere a base por referências de projecto, porque vive no mesmo repositório. As outras distros consomem pacotes publicados (ADR 0006).
- Pacotes novos em `Directory.Packages.props`, todos na versão estável mais recente compatível com o EF Core 11: `Microsoft.EntityFrameworkCore.Relational`, `Microsoft.EntityFrameworkCore.Design`, `Microsoft.EntityFrameworkCore.SqlServer`, `Npgsql.EntityFrameworkCore.PostgreSQL`, `Testcontainers.PostgreSql` e `Testcontainers.MsSql`. Licenças: MIT, excepto o Npgsql, que tem a PostgreSQL License (D15). As dependências transitivas do Testcontainers (BouncyCastle.Cryptography, Docker.DotNet.Enhanced, SSH.NET, SharpZipLib) são MIT.
- A ferramenta `dotnet-ef` fica fixada num manifesto local (`.config/dotnet-tools.json`).

## 6. Composição do modelo e AOT

### Composição (D2)

```csharp
// Core
public abstract class SiGestaoDbContext : DbContext
{
    // Construtor anotado (D3); recebe DbContextOptions e EmpresaActual.
    // Configura a Empresa e as convenções (UTC); no SaveChanges trata de Id, Versao e isolamento.
}

// Módulo (exemplo da Fase 2)
public static ModelBuilder AddVendas(this ModelBuilder modelBuilder, SiGestaoDbContext contexto)
{
    modelBuilder.EntidadeDeEmpresa<Factura>(contexto); // Entity<T>, filtro «Empresa», FK e índice
    modelBuilder.ApplyConfiguration(new FacturaConfiguration());
    return modelBuilder;
}

// Distro
public sealed class ComunidadeDbContext : SiGestaoDbContext
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        // modelBuilder.AddVendas(this);  — nesta fase não há módulos
    }
}
```

- O contexto passa-se como parâmetro porque o filtro precisa da instância: o EF substitui-a, em cada query, pelo contexto que a executa (secção 14).
- Não se usa `ApplyConfigurationsFromAssembly`, que assenta em reflexão. Cada configuração aplica-se com `ApplyConfiguration(new XxxConfiguration())`.
- Não se usa `DbContext` pooling. Um contexto reutilizado ficaria com a `EmpresaActual` de outro pedido.

### AOT (D3)

| Construção | Numa biblioteca com `IsAotCompatible=true` |
|---|---|
| Configurações de entidade, convenções (`HaveConversion`), queries, `ExecuteUpdate`, filtros com nome e `IgnoreQueryFilters(["Empresa"])` | Sem avisos |
| Construtor de uma classe derivada de `DbContext` | IL2026 e IL3050. Resolve-se anotando o construtor com `[RequiresUnreferencedCode]` e `[RequiresDynamicCode]`: o requisito passa a quem chama |
| Método genérico que chama `ModelBuilder.Entity<T>()` | IL2091. Resolve-se dando ao `T` o mesmo `[DynamicallyAccessedMembers]` que o EF exige |
| Filtro montado num ciclo sobre o modelo com `Expression.Lambda` | IL3050. Proibido |

Os avisos que o construtor anotado provoca aparecem no host, que corre em JIT pelo ADR 0003; por isso a distro declara `IsAotCompatible=false`. Nenhum aviso `IL2xxx` ou `IL3xxx` se suprime.

## 7. Modelo de dados

### Tipos base (D4)

| Tipo | Membros | Regra |
|---|---|---|
| `Entidade` (abstracta) | `Guid Id` | Versão 7, gerada pela aplicação com `Guid.CreateVersion7()` quando o objecto é criado; nunca pelo SGBD |
| | `int Versao` | Começa em 1 na inserção e sobe 1 em cada alteração gravada. É token de concorrência gerido pela aplicação (ADR 0004); um conflito dá `DbUpdateConcurrencyException`. Quem usar `ExecuteUpdate` incrementa-a no mesmo comando |
| `EntidadeDeEmpresa : Entidade` | `Guid EmpresaId` | Chave estrangeira para `Empresa`, sem eliminação em cascata. Com o `Id`, forma a chave alternativa `(EmpresaId, Id)`, que serve de índice ao `EmpresaId` e de destino às referências de outras entidades de empresa (secção 8). Não muda depois de criada. É também token de concorrência, para entrar no predicado de cada `UPDATE` e `DELETE` (secção 8) |

`EntidadeDeEmpresa<T>(contexto)` regista a entidade, o filtro «Empresa», a chave estrangeira, a chave alternativa `AK_{Tabela}_Empresa` e o `EmpresaId` como token de concorrência.

### `Empresa`

É uma `Entidade` sem filtro, porque é ela o inquilino. Tabela `Empresa`.

| Coluna | Tipo | Regra |
|---|---|---|
| `Id` | `Guid` | Chave primária |
| `Nome` | `string(200)` | Obrigatório |
| `Pais` | `string(2)` | Obrigatório; duas letras maiúsculas (ISO 3166-1 alfa-2) |
| `NumeroFiscal` | `string(20)` | Obrigatório; válido segundo `NumeroFiscal.EValido(pais, numero)` |
| `Versao` | `int` | Concorrência |

Índice único `(Pais, NumeroFiscal)`. A `Empresa` valida-se quando é criada e quando é alterada; um valor inválido dá `ArgumentException` com mensagem em português.

### Número fiscal (D7, D8)

`NumeroFiscal.EValido(pais, numero)` decide num único `switch` por país:

| País | Regra |
|---|---|
| `MZ` | Exactamente 9 algarismos, diferente de `000000000` |
| Outro | 1 a 20 letras e algarismos ASCII, sem espaços nem outros caracteres |

Um número nulo é inválido. A `Empresa` guarda o número fiscal em maiúsculas, para o índice único `(Pais, NumeroFiscal)` se comportar igual em qualquer collation (ADR 0004); decidido pelo responsável na revisão da implementação, em 2026-12-01. Para acrescentar um país, junta-se um caso ao `switch` e os testes correspondentes.

### Regras que a base aplica sozinha

- **`DateTime` (D6):** um conversor por convenção em `ConfigureConventions`. Corrige o `Kind` `Unspecified` que o SQL Server devolve (ADR 0004) e comporta-se igual nos dois SGBD.
- **Nomes (D5):** tabelas com o nome da entidade, no singular, através de `Set<T>()`, sem propriedades `DbSet`.
- **Texto livre:** uma `string` sem tamanho máximo tem de ser marcada com `.TextoLivre()`. A marca documenta a excepção do ADR 0004 e é o que o `VerificadorModelo` aceita.

## 8. Isolamento entre empresas (D12)

- **Empresa actual:** `EmpresaActual` é um serviço com âmbito por pedido que guarda o `Id` da empresa activa (`Guid?`). Define-se no máximo uma vez por âmbito; definir outra empresa no mesmo âmbito dá excepção. Neste sub-projecto define-se em código, nos testes; no sub-projecto 3 passa a vir do utilizador autenticado.
- **Mudar de empresa:** exige um âmbito novo e, com ele, um `DbContext` novo. Um contexto que mudasse de empresa devolveria, por exemplo em `Find`, entidades da empresa anterior já presentes no `ChangeTracker`, sem passar pelo filtro.
- **Leitura:** todas as `EntidadeDeEmpresa` têm o filtro com nome «Empresa», `EmpresaId == contexto.EmpresaActualId`. Sem empresa activa, as queries não devolvem nada.
- **Escrita** (`SaveChanges`):
  - uma entidade nova sem `EmpresaId` recebe a empresa activa;
  - sem empresa activa, a gravação de uma `EntidadeDeEmpresa` dá excepção;
  - uma entidade nova, alterada ou eliminada cujo `EmpresaId` difere da empresa activa dá excepção;
  - mudar o `EmpresaId` de uma entidade existente dá excepção;
  - o `EmpresaId` é token de concorrência, por isso cada `UPDATE` e `DELETE` inclui o `EmpresaId` original no predicado. Uma entidade anexada sem consulta, com o `Id` de uma linha de outra empresa e o `EmpresaId` da empresa activa, não altera nem apaga essa linha: dá `DbUpdateConcurrencyException`.
- **Escritas em lote** (`ExecuteUpdate`, `ExecuteDelete`): não passam pelo `SaveChanges`, mas o filtro limita-as às linhas da empresa activa. Um interceptor de queries (`IQueryExpressionInterceptor`) registado pelo `SiGestaoDbContext` recusa, antes de ir à base:
  - um `ExecuteUpdate` que atribua `EmpresaId`;
  - qualquer escrita em lote que ignore o filtro «Empresa» (`IgnoreQueryFilters()` sem nomes, ou com «Empresa» na lista).
- **Entre empresas:** a leitura de dados de várias empresas só é possível ignorando o filtro «Empresa» com `AsNoTracking`, explícitos na query, para nenhuma entidade de outra empresa ficar no `ChangeTracker` (um `Find` posterior devolvê-la-ia sem filtro). O interceptor recusa qualquer query com tracking que ignore o filtro «Empresa», seja qual for a raiz: uma `EntidadeDeEmpresa` pode vir de um `Include`, de um `Join`, de um `SelectMany` ou de uma projecção a partir de uma entidade sem filtro, como a `Empresa`. Para escrever noutra empresa, usa-se um âmbito novo com essa empresa activa.
- **Referências entre entidades de empresa** (D17, ADR 0025):
  - Uma chave estrangeira de uma entidade de empresa para outra é composta: `(EmpresaId, XId)` aponta para a chave alternativa `(EmpresaId, Id)` da entidade referida.
  - Configura-se com `ReferenciaDeEmpresa`, que lhe dá o nome `FK_{Tabela}_{Referencia}` e ao seu índice o nome `IX_{Tabela}_{Referencia}`.
  - A base recusa uma referência a uma linha de outra empresa, no `SaveChanges` e no `ExecuteUpdate`, com o mesmo erro que dá para um `Id` que não existe.
  - Numa navegação, o EF copia o `EmpresaId` da entidade referida, e a regra de escrita acima recusa uma entidade de outra empresa antes de ir à base.
  - Estas chaves usam `Restrict`, `Cascade` ou `ClientSetNull`, nunca `SetNull`. Para esvaziar uma referência quando se apaga a entidade referida, o módulo carrega antes os dependentes.
  - O módulo que recebe o `Id` de uma referência lê-a com o filtro antes de gravar, para responder em português.
- **`Empresa`:** não tem filtro, e as regras de escrita acima não se lhe aplicam. **Pendente para o sub-projecto 3:** quem pode ver, alterar e apagar uma `Empresa`. Neste sub-projecto não há API, e só o semeador e os testes gravam empresas.

As mensagens de excepção são em português e não incluem dados de outra empresa.

## 9. Distro Comunidade, dados fictícios e kit de testes

### Host Comunidade (D13)

- O SGBD escolhe-se pela chave de configuração `Sgbd` (`PostgreSql` ou `SqlServer`), e a cadeia de ligação vem de `ConnectionStrings:SiGestao`. A cadeia de ligação nunca fica em configuração versionada; usa-se variável de ambiente ou *user secrets*.
- A fábrica de tempo de desenho escolhe o provedor pelo primeiro argumento, como na prova do ADR 0007:

```
dotnet ef migrations add Inicial --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql -- PostgreSql
dotnet ef migrations add Inicial --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer -- SqlServer
```

- **Comandos do executável:**
  - `migrar` aplica as migrações pendentes do SGBD configurado, com `MigrateAsync` (que impede duas migrações em simultâneo).
  - `semear --cenario <Nome>` aplica um cenário (secção seguinte). Recusa, com mensagem em português, se houver migrações pendentes, se a base já tiver alguma empresa ou se o nome do cenário não existir; neste último caso lista os cenários disponíveis.
  - Sem argumentos, arranca o host web, que ainda não tem endpoints de negócio.
  - Em erro, o código de saída é diferente de zero. Os comandos lêem `args` directamente, sem biblioteca de linha de comando.
- **Montar uma demonstração** (o guia de testes terá o texto final):

```
docker run -d --name sigestao-demo -e POSTGRES_PASSWORD=<palavra-passe> -p 5432:5432 postgres:19
$env:Sgbd = "PostgreSql"
$env:ConnectionStrings__SiGestao = "Host=localhost;Database=demo;Username=postgres;Password=<palavra-passe>"
dotnet run --project src/Simansoft.SiGestao.Comunidade -- migrar
dotnet run --project src/Simansoft.SiGestao.Comunidade -- semear --cenario Demonstracao
```

### Dados fictícios `Simansoft.SiGestao.SampleData` (D16)

- **Gerador** (`GeradorDadosFicticios`): recebe uma `Semente` (`int`) e usa `System.Random(semente)` com listas embutidas no código. A mesma semente dá os mesmos dados em qualquer máquina. Não usa o Bogus, que assenta em reflexão, não tem dados de Moçambique e seria mais uma dependência. Nesta fase gera empresas:
  - nome moçambicano plausível, a partir de apelidos, lugares e formas jurídicas («Lda», «SA», «& Filhos»);
  - `Pais = "MZ"`;
  - NUIT válido, único dentro do gerador e nunca `000000000`.
- **Cenários** (`Cenario`, em `Cenarios/`): um cenário é um conjunto de dados fictícios com nome, reproduzível, escrito em código. Junta registos fixos, escritos à mão para serem fáceis de reconhecer numa demonstração, com volume gerado pela semente. Nesta fase há o cenário `Demonstracao`: três empresas fixas e vinte geradas com a semente 42.
- **Semeador** (`Semeador`): aplica um cenário a uma base de qualquer distro, recebendo uma fábrica de contextos derivados de `SiGestaoDbContext`. Recusa se a base já tiver alguma empresa. Grava as empresas com um contexto sem empresa activa e os dados de cada empresa com um contexto próprio, com essa empresa activa (ADR 0015). Todos os contextos partilham a mesma ligação e a mesma transacção (`Database.UseTransaction`), por isso o cenário grava-se por inteiro ou não se grava.
- Os testes de integração usam os mesmos cenários, por isso uma demonstração e um teste vêem os mesmos dados.
- Cada sub-projecto acrescenta ao cenário `Demonstracao` os dados das suas entidades: séries no 2, utilizadores no 3. As distros compõem cenários próprios a partir dos da base, como compõem o `DbContext`.

### Kit de testes `Simansoft.SiGestao.Testing` (D14)

- **Contentores:** um tipo por SGBD (`postgres:19` e `mcr.microsoft.com/mssql/server:2025-latest`). Cada um arranca o contentor, cria bases novas e configura as `DbContextOptions` do provedor. Em ARM64, o de SQL Server usa o Azure SQL Edge (`mcr.microsoft.com/azure-sql-edge`) sem configuração (D11). O arranque e a paragem são assíncronos (`IAsyncDisposable`), para servirem qualquer framework de testes.
- **`VerificadorModelo.Verificar(IModel)`:** devolve a lista das violações destas regras:
  - identificadores (tabelas, colunas, chaves, índices, chaves estrangeiras) com mais de 30 caracteres;
  - `decimal` sem precisão;
  - `string` sem tamanho máximo e sem `.TextoLivre()`;
  - `EntidadeDeEmpresa` sem o filtro «Empresa»;
  - chave estrangeira entre duas `EntidadeDeEmpresa` que não inclua o `EmpresaId` dos dois lados;
  - `SetNull` numa chave estrangeira que inclua o `EmpresaId`;
  - `HasColumnType`, `HasDefaultValueSql`, `HasComputedColumnSql` ou `rowversion`.

  As distros correm-no nos seus próprios testes.

## 10. Estratégia de testes

### Por projecto

| Projecto | Tipo | O que prova |
|---|---|---|
| `Core.Tests` | Unitários | `NumeroFiscal.EValido` por país; validação da `Empresa` na criação e na alteração; `Id` em Guid versão 7; o conversor UTC recusa `Local` e `Unspecified` |
| `Core.Tests` | Integração, nos dois SGBD | Filtro: duas empresas, cada uma vê só os seus dados; sem empresa activa nada é visível; `IgnoreQueryFilters(["Empresa"])` com `AsNoTracking` lê tudo e deixa o `ChangeTracker` vazio; a mesma leitura com tracking é recusada, também com raiz sem filtro (`Set<Empresa>().IgnoreQueryFilters().SelectMany(…)` sobre uma entidade de empresa). Escrita: os casos recusados, a atribuição automática e a entidade anexada com o `Id` de outra empresa (`DbUpdateConcurrencyException`, linha intacta). Empresa actual: uma segunda definição no mesmo âmbito dá excepção. Escritas em lote: `ExecuteDelete` só apaga linhas da empresa activa; `ExecuteUpdate` que atribua `EmpresaId` e escritas em lote que ignorem o filtro «Empresa» são recusados. `Versao`: começa em 1 e sobe em cada alteração gravada; conflito dá `DbUpdateConcurrencyException`. `DateTime` lido com `Kind` UTC. Índice único `(Pais, NumeroFiscal)`. Referências: a base recusa uma chave estrangeira para uma linha de outra empresa, no `SaveChanges` e no `ExecuteUpdate`; uma referência opcional nula grava; o `ClientSetNull` com os dependentes carregados deixa o `EmpresaId` intacto. Usa um `DbContext` de teste derivado do `SiGestaoDbContext`, com uma entidade de teste que tem `DateTime`, e cria a base com `EnsureCreatedAsync` |
| `SampleData.Tests` | Unitários | A semente 42 dá sempre os mesmos valores (fixados no teste); sementes diferentes dão dados diferentes; NUIT válidos e únicos; o cenário `Demonstracao` tem as três empresas fixas e vinte geradas, iguais em cada execução |
| `Testing.Tests` | Unitários | Para cada regra do `VerificadorModelo`, um modelo que a viola é detectado |
| `Comunidade.Tests` | Integração, nos dois SGBD | `migrar` aplica a migração `Inicial` numa base vazia; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações no `ComunidadeDbContext`; `semear --cenario Demonstracao` grava o cenário e as empresas lêem-se; `semear` recusa uma base com empresas, uma base com migrações pendentes e um cenário que não existe |

Os nomes seguem `Metodo_Cenario_Resultado` (guia de testes).

### Matriz de SGBD no CI (D9, D10)

- Os testes de integração estão no mesmo `dotnet test` que os unitários. O `ci.yml` não muda: o job «Compilar e testar» passa a correr os testes contra PostgreSQL 19 e SQL Server 2025 em cada pull request e em cada push para a `main`.
- Há um contentor por SGBD em cada execução (fixture de assembly do xUnit v3) e cada classe de testes usa uma base própria nesse contentor.
- **Prova no SQL Server 2025:** a migração `Inicial` da Comunidade, aplicada pelo `Comunidade.Tests` no SQL Server 2025 do runner `ubuntu-latest` (amd64), fecha a pendência dos ADR 0004 e 0007, que deixaram o SQL Server por verificar. O resultado (versão do motor e do EF Core, e tempo do job) regista-se como evidência no ADR 0016.
- Os testes de integração correm sempre nos dois SGBD, também localmente; precisam de Docker (ADR 0010).
- Em ARM64, o PostgreSQL 19 corre nativo e o SQL Server é substituído pelo Azure SQL Edge (motor 15.0, nível do SQL Server 2019). O CI é a referência para o SQL Server 2025.

## 11. Documentação

**Neste pull request:** esta especificação; ADR 0014 (composição do modelo de dados), 0015 (isolamento entre empresas), 0016 (testes de integração no CI) e 0017 (licenciamento, que substitui o 0001); glossário com os termos novos; `ROADMAP.md` com os sub-projectos; lista de licenças em `AGENTS.md` e `CONTRIBUTING.md`. O ADR 0025 (referências entre entidades de empresa, D17) entrou depois, num pull request próprio.

**Na implementação** (etapa do `documentador`):
- `docs/arquitectura/visao-geral.md`: composição do modelo;
- `docs/guias/convencoes.md`: tabelas no singular, `Set<T>()`, `.TextoLivre()`;
- `docs/guias/testes.md`: testes de integração, versões de SGBD, ARM64, cenários e como montar uma demonstração;
- `docs/guias/criar-uma-distro.md`: os comandos `dotnet ef` reais;
- evidência do CI no ADR 0016;
- o comentário de `InformacaoProduto.Licenca`, que cita o ADR 0001, passa a citar o ADR 0017.

## 12. Critérios de aceitação

1. `dotnet build` passa com avisos como erros, e não há nenhuma supressão de avisos `IL2xxx` ou `IL3xxx` (`UnconditionalSuppressMessage`, `NoWarn` ou `#pragma` com IL).
2. `Core`, `SampleData` e `Testing` têm `IsAotCompatible=true`; os três projectos da distro têm `IsAotCompatible=false` e `IsPackable=false`; o host Comunidade não refere o `Testing` nem o Testcontainers.
3. `dotnet test --no-build --coverlet` passa num ambiente x64 com Docker (por exemplo, o Codespaces) e no CI. No CI, o log do job «Compilar e testar» mostra os contentores `postgres:19` e `mssql/server:2025-latest` e os testes de integração executados contra ambos.
4. A migração `Inicial` da Comunidade aplica-se numa base vazia em PostgreSQL 19 e em SQL Server 2025, e `HasPendingModelChanges()` é falso nos dois.
5. Existem testes, verdes nos dois SGBD, que provam:
   - sem empresa activa nada é visível;
   - cada empresa vê só os seus dados;
   - os casos de escrita recusada no `SaveChanges`, incluindo a entidade anexada com o `Id` de outra empresa;
   - uma segunda empresa definida no mesmo âmbito é recusada;
   - `ExecuteDelete` só apaga linhas da empresa activa, e `ExecuteUpdate` que atribua `EmpresaId` ou escrita em lote que ignore o filtro «Empresa» são recusados antes de ir à base;
   - `IgnoreQueryFilters(["Empresa"])` com `AsNoTracking` lê todas as empresas; qualquer query com tracking que ignore o filtro «Empresa» é recusada, incluindo uma com raiz sem filtro;
   - o conflito de `Versao` dá excepção;
   - o `DateTime` lido tem `Kind` UTC;
   - o `(Pais, NumeroFiscal)` duplicado é recusado;
   - uma referência a uma linha de outra empresa é recusada pela base, no `SaveChanges` e no `ExecuteUpdate`.
6. Existem testes que provam que `NumeroFiscal.EValido` aceita 9 algarismos e recusa `000000000`, letras e outros tamanhos para `MZ`, e aceita 1 a 20 letras e algarismos ASCII para outro país, que a `Empresa` guarda em maiúsculas; e que um `DateTime` que não seja UTC é recusado na escrita.
7. O gerador com a semente 42 produz os valores fixados no teste, os NUIT gerados são válidos e únicos, e o cenário `Demonstracao` é igual em cada execução.
8. Num PostgreSQL 19 e num SQL Server 2025 vazios, `migrar` seguido de `semear --cenario Demonstracao` deixa a base com as 23 empresas do cenário; um segundo `semear` é recusado e não altera a base.
9. Cada regra do `VerificadorModelo` tem um teste que falha quando a regra é violada, e o modelo da Comunidade não tem violações.
10. `dotnet format --verify-no-changes` passa.
11. Em Windows ARM64, `dotnet test` corre os testes de integração (PostgreSQL 19 e Azure SQL Edge) sem configuração.
12. Os ADR 0014 a 0017 e 0025 estão aceites; o ADR 0001 está marcado como substituído; o glossário tem os termos novos; os guias da secção 11 estão actualizados.
13. Nenhuma definição do repositório no GitHub foi alterada e nenhum pacote foi publicado.

## 13. Riscos

| Risco | Mitigação |
|---|---|
| Guid v7 como chave primária em cluster fragmenta índices no SQL Server, que ordena os `uniqueidentifier` pelos últimos bytes | Aceite por agora: o ADR 0008 fixa o Guid v7 e um índice não agrupado seria configuração específica do SQL Server (ADR 0004). Medir com volume real na Fase 2 e reavaliar por ADR, se preciso |
| O Azure SQL Edge (motor 2019, descontinuado) diverge do SQL Server 2025 | O CI é a referência; uma falha só local em ARM64 investiga-se contra o CI antes de mudar código |
| A estratégia de espera do contentor de SQL Server do Testcontainers usa o `sqlcmd`, que o Azure SQL Edge não tem | O kit usa, para o Azure SQL Edge, uma espera por ligação aceite. Se não bastar, o plano diz como correr localmente só contra PostgreSQL |
| Um NUIT gerado pode coincidir com um real | Os dados fictícios só se usam em testes e demonstrações, com nomes inventados; nunca se misturam com dados reais |
| O Testcontainers ou os provedores têm API anotada como incompatível com AOT, o que dá avisos no `Testing` | O requisito passa com anotações, como no `SiGestaoDbContext`; nunca se suprime |
| O SQL Server 2025 pesa ~2 GB de memória e alonga o job | O runner `ubuntu-latest` tem 16 GB. O tempo do job regista-se no ADR 0016; se passar dos 10 minutos, reavalia-se a matriz (D10) |
| Quem usar `ExecuteUpdate` esquece-se de incrementar a `Versao` | Regra escrita no ADR 0014 e nas convenções; o `guardiao-dados` verifica-a |
| O interceptor de escritas em lote depende da forma da árvore de expressão do EF, que pode mudar numa versão nova | Os testes de integração das recusas falham se o interceptor deixar de as ver; reavalia-se em cada actualização do EF Core |
| O `semear` corre por engano contra uma base real | Recusa se a base tiver alguma empresa; o guia diz que é só para demonstrações e testes |
| O algoritmo do `System.Random(semente)` muda numa versão futura do .NET e altera os dados gerados | O teste com valores fixos para a semente 42 detecta-o; actualizam-se os valores na mesma alteração |

## 14. Evidência

Provas exploratórias de 2026-11-30, em código descartável fora do repositório: Windows 11 em ARM64, SDK 11.0.100, `Microsoft.EntityFrameworkCore` 11.0.0.

**AOT numa biblioteca com `IsAotCompatible=true`** (avisos como avisos, para os ver todos):

| Construção | Resultado |
|---|---|
| `IEntityTypeConfiguration<T>` com `ApplyConfiguration`, `HaveConversion<T>()` em `ConfigureConventions`, `Where`/`ToListAsync`, `ExecuteUpdateAsync` com `SetProperty`, `HasQueryFilter("Empresa", …)` e `IgnoreQueryFilters(["Empresa"])` | Sem avisos |
| Classe derivada de `DbContext` com construtor sem anotações | IL2026 e IL3050 em `DbContext(DbContextOptions)` («EF Core isn't fully compatible with trimming/NativeAOT») |
| O mesmo construtor com `[RequiresUnreferencedCode]` e `[RequiresDynamicCode]` | Sem avisos na biblioteca; IL2026 no host, em `AddDbContext` |
| `FiltrarEmpresa<T>(this ModelBuilder, contexto)` a chamar `Entity<T>()` | IL2091; desaparece com `[DynamicallyAccessedMembers]` no `T` (construtores, campos, propriedades e interfaces, públicos e não públicos) |
| Filtro montado num ciclo sobre `GetEntityTypes()` com `Expression.Property` e `Expression.Lambda` | IL3050 em `Expression.Lambda(Expression, params ParameterExpression[])` |

**Filtro aplicado num método auxiliar que recebe o contexto** (provedor em memória do EF Core 11.0.0, que partilha com os provedores relacionais a parametrização dos filtros; os testes de integração confirmam-no nos dois SGBD): com três registos (um da empresa A, dois da B), o contexto com a empresa A viu 1, o da B viu 2, o contexto sem empresa viu 0 e `IgnoreQueryFilters(["Empresa"])` viu 3. O modelo construído pelo primeiro contexto, que fica na cache, usou em cada query a empresa do contexto que a executou.

**Interceptor de escritas em lote** (Npgsql 11.0.0, com uma cadeia de ligação para uma porta fechada, para provar que a recusa acontece antes de ir à base): um `IQueryExpressionInterceptor` viu, em `QueryCompilationStarting`, o `ExecuteUpdate` e o `ExecuteDelete` na árvore de expressão. Recusou o `SetProperty` sobre `EmpresaId` e o `ExecuteDelete` com `IgnoreQueryFilters(["Empresa"])` sem abrir ligação. Um `ExecuteUpdate` sobre outra propriedade passou e só falhou ao ligar. O filtro «Empresa» ainda não está na árvore nesse momento. Numa leitura com `IgnoreQueryFilters(["Empresa"])`, o interceptor recusou a versão com tracking e deixou passar a versão com `AsNoTracking`, que só falhou ao ligar.

**Referências entre entidades de empresa** (ADR 0025). Prova de 2026-12-01: EF Core 11.0.0, Npgsql 11.0.0, PostgreSQL 19.0 e Azure SQL Edge 15.0.2000.1574 (ARM64). Usou um modelo com `Cliente`, `Factura` (referência obrigatória, `Restrict`), `Perfil`, `PerfilPermissao` (`Cascade`) e `Convite` (referência opcional, `ClientSetNull` e `SetNull`), com a chave alternativa `(EmpresaId, Id)` em todas as entidades de empresa.

- **DDL.** O DDL tem a mesma forma nos dois SGBD:
  - a chave alternativa sai como `CONSTRAINT "AK_Factura_Empresa" UNIQUE ("EmpresaId", "Id")`;
  - a referência sai como `FOREIGN KEY ("EmpresaId", "ClienteId") REFERENCES "Cliente" ("EmpresaId", "Id")`;
  - o EF não cria outro índice só em `EmpresaId`.

  Os nomes por omissão passam dos 30 caracteres: `FK_ContadorSerieComprido_Cliente_EmpresaId_ClienteId` tem 52 e `IX_PerfilPermissao_EmpresaId_PerfilId` tem 37. Os nomes dados à mão cabem: `FK_Factura_Cliente` (18), `IX_Factura_Cliente` (18) e `AK_PerfilPermissao_Empresa` (26). O EF não deu nenhum aviso.
- **Escrita.**
  - Uma `Factura` da empresa A com o `ClienteId` de um `Cliente` da B é recusada: no PostgreSQL com 23503 em `FK_Factura_Cliente`, no SQL Server com um conflito na mesma chave. O mesmo acontece num `ExecuteUpdate` que mude o `ClienteId` para o cliente da B.
  - Com um cliente da A, a factura grava.
  - Com a navegação para o cliente da B, lido com `AsNoTracking`, o `DetectChanges` copiou para a factura o `EmpresaId` da B.
  - O Npgsql omite, por omissão, o detalhe com os valores da chave.
- **Referência opcional.** Um `Convite` com `PerfilId` nulo grava nos dois SGBD.
- **Eliminação.**
  - `Cascade`: apagar um `Perfil` sem carregar as permissões apaga-as na base, nos dois SGBD.
  - `ClientSetNull` sem os convites carregados: a base recusa apagar o perfil.
  - `ClientSetNull` com os convites carregados: o EF pôs a nulo só o `PerfilId`, deixou o `EmpresaId` intacto e fez o `UPDATE` antes do `DELETE`.
  - `SetNull`: o SQL Server recusa criar a chave estrangeira (erro 1761, «one or more referencing columns are not nullable»). O PostgreSQL cria-a, mas falha ao apagar com 23502, porque executa `SET "EmpresaId" = NULL, "PerfilId" = NULL`.

**Imagens** (`docker manifest inspect`, 2026-11-30): existem `postgres:17`, `postgres:18`, `postgres:19`, `mcr.microsoft.com/mssql/server:2022-latest` e `mcr.microsoft.com/mssql/server:2025-latest`.

**Licenças** (nuspec no NuGet, 2026-11-30): `Npgsql` e `Npgsql.EntityFrameworkCore.PostgreSQL` 11.0.0 com a PostgreSQL License; `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.SqlServer` e `Microsoft.Data.SqlClient` com a MIT, mas este último traz o `Microsoft.Data.SqlClient.SNI.runtime`, de licença proprietária da Microsoft, admitido pela excepção nominal do ADR 0026; `Testcontainers`, `Testcontainers.PostgreSql` e `Testcontainers.MsSql` 4.17.0 e as suas dependências directas (BouncyCastle.Cryptography 2.7.0, Docker.DotNet.Enhanced 4.3.3, Docker.DotNet.Enhanced.X509 4.3.3, SSH.NET 2026.0.0, SharpZipLib 1.4.2) com a MIT.

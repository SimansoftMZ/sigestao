# ADR 0014 — Composição do modelo de dados

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

Há um só modelo de dados e cada módulo contribui com a sua parte (ADR `0007-migracoes.md`). Os módulos compõem-se em tempo de compilação (ADR `0005-monolito-modular.md`). As bibliotecas são compatíveis com AOT e os hosts com EF Core correm em JIT (ADR `0003-aot.md`). O filtro por empresa (ADR `0008-regras-de-dados.md`) e as regras de portabilidade (ADR `0004-sgbd.md`) têm de valer para todas as entidades, venham de que módulo vierem.

## Decisão

**Composição.**

- O `Simansoft.SiGestao.Core` tem um `SiGestaoDbContext` abstracto. Configura a `Empresa` e as convenções comuns, trata no `SaveChanges` do `Id`, da `Versao` e do isolamento entre empresas, e regista o interceptor que guarda as escritas em lote (ADR `0015-isolamento-entre-empresas.md`).
- Cada módulo expõe `AddXxx(this ModelBuilder modelBuilder, SiGestaoDbContext contexto)`. As entidades de empresa registam-se com `modelBuilder.EntidadeDeEmpresa<T>(contexto)`, que põe o filtro «Empresa», a chave estrangeira para `Empresa`, o índice e o `EmpresaId` como token de concorrência. As configurações aplicam-se uma a uma com `ApplyConfiguration(new XxxConfiguration())`; não se usa `ApplyConfigurationsFromAssembly`.
- Cada distro tem o seu `DbContext`, que herda do `SiGestaoDbContext`, chama `base.OnModelCreating` e os `AddXxx` dos módulos que inclui.
- Não se usa `DbContext` pooling.

**Tipos base.**

- `Entidade`: `Id` em `Guid` versão 7, gerado pela aplicação com `Guid.CreateVersion7()` quando o objecto é criado, e `Versao` (`int`), token de concorrência que começa em 1 na inserção e sobe 1 em cada alteração gravada. Quem usar `ExecuteUpdate` incrementa a `Versao` no mesmo comando e nunca atribui `EmpresaId`.
- `EntidadeDeEmpresa : Entidade`: acrescenta `EmpresaId`, chave estrangeira sem eliminação em cascata, que não muda depois de criada e que é também token de concorrência.

**Convenções.**

- A tabela tem o nome da entidade, no singular. Os contextos não declaram propriedades `DbSet` e usam `Set<T>()`.
- Todas as propriedades `DateTime` e `DateTime?` têm um conversor: na escrita, um `Kind` que não seja UTC dá excepção; na leitura, o `Kind` é sempre UTC.
- Uma `string` sem tamanho máximo marca-se com `.TextoLivre()`, a excepção prevista no ADR 0004.

**AOT.**

- O construtor do `SiGestaoDbContext` leva `[RequiresUnreferencedCode]` e `[RequiresDynamicCode]`, para o requisito do construtor do `DbContext` do EF passar a quem o chama.
- O parâmetro `T` de `EntidadeDeEmpresa<T>` leva o `[DynamicallyAccessedMembers]` que `ModelBuilder.Entity<T>()` exige.
- Não se montam filtros com `Expression.Lambda`.
- Os projectos da distro (host e migrações) correm só em JIT e declaram `IsAotCompatible=false`.
- Nenhum aviso `IL2xxx` ou `IL3xxx` se suprime.

## Alternativas consideradas

- **Um `DbContext` concreto no `Core`, com módulos registados por DI:** rejeitada; compõe o modelo em execução, contra o ADR 0005, e o EF guarda o modelo em cache por tipo, o que obriga a uma chave de cache própria quando o conjunto de módulos varia.
- **Um `DbContext` por módulo:** rejeitada; contraria o modelo único do ADR 0007.
- **`DbContext` só na distro, sem classe base:** rejeitada; cada distro teria de repetir o filtro e as regras de dados.
- **Filtro aplicado num ciclo sobre todas as entidades do modelo:** rejeitada; montar a expressão com `Expression.Lambda` dá IL3050.

## Consequências

- Um módulo que registe uma entidade de empresa sem `EntidadeDeEmpresa<T>` fica sem filtro. O `VerificadorModelo` do kit `Simansoft.SiGestao.Testing` detecta-o, e as distros correm-no nos seus testes.
- O contexto tem de ser passado aos módulos, porque o filtro precisa da instância; o EF substitui-a, em cada query, pelo contexto que a executa.
- Quem usar `ExecuteUpdate` tem de incrementar a `Versao`; o `guardiao-dados` verifica-o.
- Reavaliar quando o EF Core gerar modelo compilado com filtros globais (ADR 0003).

## Evidência

Provas de 2026-11-30 (Windows 11 ARM64, SDK 11.0.100, EF Core 11.0.0), descritas na secção 14 de `docs/especificacoes/2026-11-30-plataforma-design.md`:

- numa biblioteca com `IsAotCompatible=true`, configurações de entidade, convenções, queries, `ExecuteUpdate` e filtros com nome não dão avisos;
- o construtor de um `DbContext` dá IL2026 e IL3050, que passam para o host quando o construtor é anotado;
- `Entity<T>()` num método genérico dá IL2091, resolvido com `[DynamicallyAccessedMembers]`;
- `Expression.Lambda` dá IL3050;
- um filtro definido num método auxiliar que recebe o contexto usou, em cada query, a empresa do contexto que a executou, mesmo com o modelo em cache.

# ADR 0015 — Isolamento entre empresas

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O ADR `0008-regras-de-dados.md` decidiu o multi-empresa por filtro global, porque no V1 o filtro manual se repetia em cada query e arriscava fuga de dados entre empresas. Faltava dizer de onde vem a empresa, o que acontece quando não há nenhuma e como se protege a escrita. O filtro global só se aplica às queries: não protege os comandos do `SaveChanges`, as escritas em lote (`ExecuteUpdate`, `ExecuteDelete`) nem as entidades que o `ChangeTracker` já tem.

## Decisão

- **Empresa actual.** `EmpresaActual` é um serviço com âmbito por pedido que guarda o `Id` da empresa activa (`Guid?`). Define-se no máximo uma vez por âmbito; definir outra empresa no mesmo âmbito dá excepção. Até haver identidade, define-se em código; a especificação da identidade e acessos diz como passa a vir do utilizador autenticado.
- **Mudar de empresa** exige um âmbito novo e, com ele, um `DbContext` novo.
- **Leitura.** Todas as `EntidadeDeEmpresa` têm o filtro com nome «Empresa», `EmpresaId == contexto.EmpresaActualId`. Sem empresa activa, as queries não devolvem nada.
- **Escrita.** No `SaveChanges`:
  - uma entidade nova sem `EmpresaId` recebe a empresa activa;
  - sem empresa activa, a gravação de uma `EntidadeDeEmpresa` dá excepção;
  - uma entidade nova, alterada ou eliminada cujo `EmpresaId` difere da empresa activa dá excepção;
  - mudar o `EmpresaId` de uma entidade existente dá excepção;
  - o `EmpresaId` é token de concorrência, por isso cada `UPDATE` e `DELETE` inclui o `EmpresaId` original no predicado. Uma entidade anexada sem consulta, com o `Id` de uma linha de outra empresa, não altera nem apaga essa linha: dá `DbUpdateConcurrencyException`.
- **Ignorar o filtro «Empresa»** quer dizer usar `IgnoreQueryFilters()` sem nomes, ou com «Empresa» na lista.
- **Escritas em lote.** O filtro limita `ExecuteUpdate` e `ExecuteDelete` às linhas da empresa activa. Um interceptor de queries (`IQueryExpressionInterceptor`) registado pelo `SiGestaoDbContext` recusa, antes de ir à base, um `ExecuteUpdate` que atribua `EmpresaId` e qualquer escrita em lote que ignore o filtro «Empresa».
- **Entre empresas.** A leitura de dados de várias empresas só é possível ignorando o filtro «Empresa» com `AsNoTracking`, escritos na query: assim nenhuma entidade de outra empresa fica no `ChangeTracker`, onde um `Find` posterior a devolveria sem filtro. O mesmo interceptor recusa qualquer query com tracking que ignore o filtro «Empresa», seja qual for a raiz: uma `EntidadeDeEmpresa` pode vir de um `Include`, de um `Join`, de um `SelectMany` ou de uma projecção a partir de uma entidade sem filtro. Para escrever noutra empresa, usa-se um âmbito novo com essa empresa activa.
- **`Empresa`.** Não tem filtro, porque é ela o inquilino.
- As mensagens de excepção são em português e não incluem dados de outra empresa.

## Alternativas consideradas

- **Excepção na leitura sem empresa activa:** rejeitada; um filtro do EF não lança excepções e um interceptor só para isso acrescenta código sem proteger mais do que «nada é visível».
- **Mudar a empresa activa no mesmo contexto:** rejeitada; o `ChangeTracker` devolveria, por exemplo em `Find`, entidades da empresa anterior sem passar pelo filtro.
- **Proibir `ExecuteUpdate` e `ExecuteDelete` em entidades de empresa:** rejeitada; a numeração de documentos precisa de actualizar a sequência num só comando (ADR 0008).
- **Uma base de dados por empresa:** rejeitada pelo ADR 0008.
- **Modo de administrador que escreve em qualquer empresa:** rejeitada; ainda não há caso de uso, e um âmbito por empresa cobre os que se conhecem.

## Consequências

- Uma operação que precise de todas as empresas fica visível na revisão, porque tem de usar `IgnoreQueryFilters(["Empresa"])`, e só pode ler.
- Tarefas em segundo plano e o semeador de dados fictícios criam um âmbito, e um contexto, por empresa.
- O interceptor depende da forma da árvore de expressão do EF; os testes das recusas detectam uma mudança numa versão nova.
- O isolamento prova-se com testes de integração nos dois SGBD do Nível 1.
- Quem pode ver, alterar e apagar uma `Empresa` decide-se na especificação da identidade e acessos. Até lá, a `Empresa` não tem protecção de escrita por empresa activa.

## Evidência

Provas de 2026-11-30 (EF Core 11.0.0), descritas na secção 14 de `docs/especificacoes/2026-11-30-plataforma-design.md`: o filtro usa, em cada query, a empresa do contexto que a executa; e um `IQueryExpressionInterceptor` vê o `ExecuteUpdate` e o `ExecuteDelete` antes de abrir ligação, o que lhe permite recusar o `SetProperty` sobre `EmpresaId` e as escritas em lote com `IgnoreQueryFilters`; e distingue uma leitura com `IgnoreQueryFilters` e tracking, que recusa, da mesma leitura com `AsNoTracking`, que deixa passar.

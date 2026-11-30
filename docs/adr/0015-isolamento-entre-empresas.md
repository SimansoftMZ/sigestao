# ADR 0015 — Isolamento entre empresas

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O ADR `0008-regras-de-dados.md` decidiu o multi-empresa por filtro global, porque no V1 o filtro manual se repetia em cada query e arriscava fuga de dados entre empresas. Faltava dizer de onde vem a empresa, o que acontece quando não há nenhuma e como se protege a escrita.

## Decisão

- **Empresa actual.** `EmpresaActual` é um serviço com âmbito por pedido que guarda o `Id` da empresa activa (`Guid?`). Até haver identidade, define-se em código; a especificação da identidade e acessos diz como passa a vir do utilizador autenticado.
- **Leitura.** Todas as `EntidadeDeEmpresa` têm o filtro com nome «Empresa», `EmpresaId == contexto.EmpresaActualId`. Sem empresa activa, as queries não devolvem nada.
- **Escrita.** No `SaveChanges`:
  - uma entidade nova sem `EmpresaId` recebe a empresa activa;
  - sem empresa activa, a gravação de uma `EntidadeDeEmpresa` dá excepção;
  - um `EmpresaId` diferente da empresa activa dá excepção;
  - mudar o `EmpresaId` de uma entidade existente dá excepção.
- **Entre empresas.** A leitura de dados de várias empresas só é possível com `IgnoreQueryFilters(["Empresa"])`, escrito na query. Para escrever noutra empresa, muda-se a empresa activa.
- **`Empresa`.** Não tem filtro, porque é ela o inquilino.
- As mensagens de excepção são em português e não incluem dados de outra empresa.

## Alternativas consideradas

- **Excepção na leitura sem empresa activa:** rejeitada; um filtro do EF não lança excepções e um interceptor só para isso acrescenta código sem proteger mais do que «nada é visível».
- **Uma base de dados por empresa:** rejeitada pelo ADR 0008.
- **Modo de administrador que escreve em qualquer empresa:** rejeitada; ainda não há caso de uso, e mudar a empresa activa cobre os que se conhecem.

## Consequências

- Uma operação que precise de todas as empresas fica visível na revisão, porque tem de usar `IgnoreQueryFilters(["Empresa"])`.
- Tarefas em segundo plano têm de definir a empresa activa antes de tocar em dados de empresa.
- O isolamento prova-se com testes de integração nos dois SGBD do Nível 1.
- Quem pode ver que empresas decide-se na especificação da identidade e acessos.

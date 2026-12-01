# ADR 0024 — Auditoria

- **Estado:** aceite
- **Data:** 2026-12-01

## Contexto

A especificação da plataforma reservou o sub-projecto 4 para a Auditoria: quem fez o quê e quando. O ADR `0019-identidade-e-acessos.md` exige que fique registada cada redefinição de palavra-passe, porque o administrador da instalação chega por ela a qualquer conta. Os dados vivem num `SiGestaoDbContext` partilhado pelos módulos (ADR `0014-composicao-do-modelo-de-dados.md`), isolados por empresa (ADR `0015-isolamento-entre-empresas.md`), e o modelo não pode usar funcionalidades específicas de um SGBD (ADR `0004-sgbd.md`).

## Decisão

- **Âmbito.** Regista-se cada criação, alteração e eliminação gravada pelo `SaveChanges`, em qualquer entidade, e os eventos de segurança que não alteram dados: entradas, falhas de entrada em contas conhecidas, bloqueios, redefinições de palavra-passe e recuperações por email.
- **Onde.** Numa tabela `RegistoAuditoria` da base da instalação, acrescentada pelo `SaveChanges` do `SiGestaoDbContext` ao mesmo comando, e por isso à mesma transacção, da alteração. Uma gravação falhada não deixa registos.
- **Forma.** Uma linha por entidade alterada ou por evento: momento, empresa (nula nos registos da instalação), autor, utilizador afectado, origem, IP, correlação, acção, entidade e dados em JSON. Os valores guardam-se antes e depois; os campos marcados como ocultos aparecem só como alterados, e os marcados como fora da auditoria não aparecem. Os módulos marcam entidades e campos na configuração do modelo.
- **Só acrescentar.** O `SaveChanges` recusa alterar ou apagar um registo, e o interceptor de escritas em lote recusa `ExecuteUpdate` e `ExecuteDelete` sobre a tabela.
- **Escritas em lote.** Numa entidade auditada, o interceptor só aceita o `ExecuteUpdate` que soma 1 à `Versao`, que serve de bloqueio; recusa qualquer outro `ExecuteUpdate` e qualquer `ExecuteDelete`, que escapariam ao registo. Completa o ADR 0015 sem o contrariar: os bloqueios por `Versao` continuam permitidos.
- **Sempre ligada.** Nenhuma configuração ou modo suspende a Auditoria.
- **Retenção.** Sem prazo; nada se apaga nesta fase.
- **Consulta.** A empresa vê os seus registos com a permissão `Auditoria.Consultar`; o administrador da instalação vê os registos sem empresa e, como manda o ADR 0019, a marca não lhe dá os das empresas; cada utilizador vê a actividade da sua conta. O filtro «Empresa» da tabela compara com nulos: sem empresa activa, mostra os registos sem empresa.

## Alternativas consideradas

- **Triggers ou tabelas temporais do SGBD:** rejeitadas; são específicas de cada SGBD (ADR 0004) e não sabem quem é o utilizador.
- **Só eventos de segurança:** rejeitada; os módulos de negócio ficariam sem histórico.
- **Eventos declarados à mão pelos módulos, sem registo automático:** rejeitada; cada módulo teria de se lembrar de registar, e o que esquecesse ficava sem rasto.
- **Logs estruturados ou base própria da auditoria:** rejeitadas; perdem a transacção comum, e um registo podia perder-se.
- **Uma linha por campo:** rejeitada; multiplica linhas e escritas sem caso de uso para procurar por valor.
- **Fila em memória:** rejeitada; um reinício perderia registos.
- **Cadeia de hashes:** rejeitada nesta fase; obriga a serializar todas as escritas e, guardada na mesma base, quem a administra pode recalculá-la.
- **Comando de limpeza já:** rejeitado pelo responsável; entra quando uma instalação real o pedir.

## Consequências

- Cada gravação faz uma inserção a mais por entidade alterada.
- O cancelamento dos convites pendentes quando se dá um acesso (ADR 0021) passa a ler os convites e a gravá-los pelo `SaveChanges`, em vez de um `ExecuteUpdate`.
- Um módulo que queira alterar muitas linhas de uma vez lê-as e grava-as pelo `SaveChanges`, ou marca a entidade como fora da auditoria, o que fica visível na revisão.
- As linhas que a base apaga em cascata, sem passar pelo contexto, não têm registo próprio.
- O «antes» de uma entidade anexada sem consulta é o valor anexado; os módulos lêem antes de alterar.
- Os dados pessoais ficam nos registos sem prazo; revê-se quando uma lei de protecção de dados o exigir.
- Quem administra a base pode alterar registos por fora da aplicação.

## Evidência

Descrita na secção 12 de `docs/especificacoes/2026-12-01-auditoria-design.md`: o EF Core 11 traduz o filtro com `Guid?` para `IS NULL` sem empresa activa e para uma igualdade com empresa, no SQL Server e no PostgreSQL.

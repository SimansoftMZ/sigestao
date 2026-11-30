# ADR 0018 — Numeração de documentos

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O ADR `0008-regras-de-dados.md` decidiu numerar os documentos fiscais por sequência com bloqueio, porque o `MAX + 1` do V1 repetia números com escritas em simultâneo. Faltava dizer o que é uma série, quando recomeça a contagem, como se bloqueia sem SQL específico de um SGBD (ADR `0004-sgbd.md`) e de onde vem o ano. O V1 recomeçava a contagem em cada ano, por instituição e tipo de documento. A biblioteca SAF-T da Simansoft lê números no formato `FT 001/0001` e separa o número pela barra.

## Decisão

- **Série.** Uma `Serie` é empresa + tipo de documento + código escolhido pelo utilizador. O tipo tem 1 a 5 letras maiúsculas, definido pelos módulos; os fiscais usam os códigos do SAF-T. A série não muda depois de criada.
- **Recomeço anual.** Há um `ContadorSerie` por série e ano, com o último número e a última data. O ano é o da data do documento, um `DateOnly` no calendário local da empresa.
- **Fuso.** A `Empresa` tem um `Fuso` IANA (por exemplo, `Africa/Maputo`); `Empresa.Hoje(TimeProvider)` dá o dia local.
- **Formato.** `{TipoDocumento} {Codigo}{Ano}/{Numero}`, por exemplo `FT A2026/15`: uma só barra e sem zeros à esquerda. Os documentos guardam `SerieId`, `Ano` e `Numero`, com índice único sobre os três.
- **Datas.** Em cada série e ano, a data de um documento novo não pode ser anterior à do último numerado, nem posterior ao dia local da empresa.
- **Continuação.** Ao criar uma série, pode indicar-se o último número e a última data do software anterior, para o ano dessa data.
- **Atribuição.** O módulo chama o `Numerador` dentro da sua transacção, antes de adicionar o documento ao contexto. O numerador recusa se não houver transacção, se houver alterações pendentes ou se não houver empresa activa. Bloqueia a linha da série com um `ExecuteUpdate` que soma 1 à `Versao`, o que segura o bloqueio até ao fim da transacção nos dois SGBD; depois avança, ou cria, o contador do ano e grava-o. Um rollback desfaz o contador com o documento.
- **Localização.** `Serie`, `ContadorSerie` e `Numerador` ficam no `Core`, configurados pelo `SiGestaoDbContext`, como a `Empresa`.
- **Histórico.** Séries e contadores nunca se apagam e só o `Core` os altera. O `SaveChanges` recusa uma `Serie` alterada ou eliminada e um `ContadorSerie` eliminado. O interceptor de escritas em lote (ADR `0015-isolamento-entre-empresas.md`) recusa `ExecuteDelete` sobre os dois, qualquer `ExecuteUpdate` sobre o contador, e na série aceita só o que altere apenas a `Versao`.
- **`DateOnly`.** Mapeia-se para `date` e fica fora da regra do UTC, que é sobre `DateTime`.

## Alternativas consideradas

- **Série explícita, sem recomeço anual:** rejeitada; o responsável prefere o recomeço automático, como no V1.
- **Contagem por empresa, tipo e ano, sem código de série (como no V1):** rejeitada; não permite séries em paralelo, por exemplo uma por loja.
- **Fuso deduzido do país:** rejeitada; o responsável prefere o fuso por empresa.
- **Ano tirado do relógio UTC:** rejeitada; erra o ano nas primeiras horas de 1 de Janeiro em Moçambique (UTC+2).
- **Formatos `FT A/15` e `FT A/2026/15`:** rejeitados; o primeiro repete-se todos os anos, o segundo tem duas barras e parte a leitura da biblioteca SAF-T.
- **Numeração automática no `SaveChanges`:** rejeitada; o `SaveChanges` teria de saber quando um rascunho passa a emitido.
- **Concorrência optimista com repetição:** rejeitada; repete muito em hora de ponta, e a criação do contador do ano novo tem uma corrida no índice único.
- **Sequências do SGBD:** rejeitadas; deixam buracos num rollback e o MySQL não as tem.
- **`SELECT … FOR UPDATE` ou `WITH (UPDLOCK)`:** rejeitados; SQL específico de um SGBD (ADR 0004).

## Consequências

- Não há buracos nem números repetidos, mas os documentos de uma série gravam-se um de cada vez; a transacção do documento tem de ser curta.
- Duas transacções que numerem duas séries por ordem inversa podem ficar em impasse; o SGBD cancela uma. Recomenda-se um documento por transacção.
- O numerador assume o isolamento READ COMMITTED, o padrão dos dois SGBD. Com isolamento mais alto, a segunda transacção falha em vez de repetir o número.
- Os hosts precisam de dados de fusos IANA: sem `InvariantGlobalization` no Windows e com tzdata no Linux.
- Uma continuação errada não se corrige; cria-se outra série.
- `EntidadeDeEmpresa<T>()` dá à chave estrangeira para `Empresa` o nome `FK_{Tabela}_Empresa`, para `ContadorSerie` caber nos 30 caracteres do ADR 0004.

## Evidência

Descrita na secção 12 de `docs/especificacoes/2026-11-30-numeracao-design.md`: o `MAX + 1` do V1, o formato lido pela biblioteca SAF-T e uma prova de 2026-11-30 (.NET 11.0.0, Windows ARM64) em que `Africa/Maputo` resolve com +02:00, sem hora de Verão, e deixa de resolver com `InvariantGlobalization`.

# siGestão — Numeração de documentos (Fase 1, sub-projecto 2): desenho

- **Estado:** aprovada pelo responsável em 2026-11-30
- **Data:** 2026-11-30
- **Âmbito:** sub-projecto 2 da Fase 1 ([divisão](2026-11-30-plataforma-design.md)), no repositório `sigestao`
- **Depende de:** sub-projecto 1, «Dados e distro»

## 1. Objectivo

Dar a todos os módulos uma forma única de numerar documentos: sequencial, sem buracos, sem números repetidos com escritas em simultâneo, e igual em todos os SGBD do Nível 1. Substitui o `MAX + 1` do V1, que repetia números quando dois documentos eram gravados ao mesmo tempo (ADR 0008).

## 2. Âmbito

### Dentro

- `Serie`, `ContadorSerie`, `Numerador` e `NumeroDocumento` no `Core`.
- Coluna `Fuso` na `Empresa` e o dia local da empresa (`Empresa.Hoje`).
- Protecções do histórico da numeração no `SaveChanges` e no interceptor de escritas em lote.
- Migração `Numeracao` na distro Comunidade.
- Séries no cenário `Demonstracao`.
- Testes de concorrência nos dois SGBD.
- ADR 0018, glossário e `ROADMAP.md`.

### Fora

- Os documentos propriamente ditos (`Factura` e outros), que nascem na Fase 2.
- Assinatura e hash fiscais, e certificação do software.
- Anulação de documentos. Fica a regra para a Fase 2: o número de um documento anulado nunca se reutiliza.
- Desactivar uma série e dar-lhe uma descrição; entram com a interface (Fase 3).
- Reserva de números para pontos de venda sem ligação. Um terminal pode ter série própria, mas a numeração exige ligação à base.

## 3. Decisões

| ID | Tema | Decisão | ADR |
|---|---|---|---|
| N1 | Série | Uma série é empresa + tipo de documento + código escolhido pelo utilizador. A contagem recomeça em cada ano, pelo ano da data do documento; há um contador por série e ano. | 0018 |
| N2 | Data do documento | O numerador recebe a data do documento como `DateOnly`: o dia no calendário local da empresa, como o `InvoiceDate` do SAF-T. O ano é o dessa data. | 0018 |
| N3 | Fuso | A `Empresa` tem a coluna `Fuso`, com um identificador IANA (por exemplo, `Africa/Maputo`). `Empresa.Hoje(TimeProvider)` dá o dia local da empresa. | 0018 |
| N4 | Formato | `{TipoDocumento} {Codigo}{Ano}/{Numero}`, por exemplo `FT A2026/15`, sem zeros à esquerda. Tem uma só barra, porque a biblioteca SAF-T da Simansoft separa o número pela barra (secção 12). | 0018 |
| N5 | Datas | Em cada série e ano, a data de um documento novo não pode ser anterior à do último numerado. Também não pode ser posterior ao dia local da empresa. | 0018 |
| N6 | Continuação | Ao criar uma série, pode indicar-se o último número e a última data do software anterior, para o ano dessa data. É o único momento em que se escolhe um número. | 0018 |
| N7 | Atribuição | Explícita: o módulo chama o `Numerador` dentro da sua transacção, antes de adicionar o documento ao contexto. O numerador bloqueia a série com um `ExecuteUpdate`, que segura o bloqueio até ao fim da transacção. | 0018 |
| N8 | Localização | No `Core`, configurado pelo `SiGestaoDbContext` como a `Empresa`, porque todas as distros numeram documentos. | 0018 |
| N9 | Tipos de documento | Códigos de 1 a 5 letras maiúsculas definidos pelos módulos; os fiscais usam os códigos do SAF-T (`FT`, `FR`, `NC`, `ND`, …). A numeração não conhece a lista. | 0018 |
| N10 | Histórico | Séries e contadores nunca se apagam, e só o `Core` os altera. O `SaveChanges` e o interceptor de escritas em lote recusam o resto. | 0018 |

## 4. Modelo de dados

### `Empresa` (acrescenta)

| Coluna | Tipo | Regra |
|---|---|---|
| `Fuso` | `string(50)` | Obrigatório; identificador IANA que o sistema conhece (`TimeZoneInfo.TryFindSystemTimeZoneById`). Valida-se quando a empresa é criada e quando é alterada, como os outros campos |

`Empresa.Hoje(TimeProvider relogio)` devolve `DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), fuso).DateTime)`. Às 22:30 UTC de 31 de Dezembro de 2026 devolve, para `Africa/Maputo`, 1 de Janeiro de 2027.

### `Serie : EntidadeDeEmpresa`

Tabela `Serie`.

| Coluna | Tipo | Regra |
|---|---|---|
| `TipoDocumento` | `string(5)` | 1 a 5 letras maiúsculas (A–Z) |
| `Codigo` | `string(10)` | 1 a 10 letras maiúsculas (A–Z) ou algarismos |

- Índice único `(EmpresaId, TipoDocumento, Codigo)`, com o nome `IX_Serie_Empresa_Tipo_Codigo` (o nome por omissão teria 39 caracteres; ADR 0004).
- Não muda depois de criada: as propriedades não têm setter público.
- O construtor valida o tipo e o código (`ArgumentException`, mensagem em português) e aceita, opcionalmente, o último número e a última data do software anterior (N6). Com eles cria o contador do ano dessa data, gravado com a série. Os dois indicam-se juntos ou nenhum; o número é pelo menos 1.

### `ContadorSerie : EntidadeDeEmpresa`

Tabela `ContadorSerie`.

| Coluna | Tipo | Regra |
|---|---|---|
| `SerieId` | `Guid` | Referência de empresa para `Serie` (ADR 0025), `FK_ContadorSerie_Serie`, sem eliminação em cascata |
| `Ano` | `int` | Ano da data dos documentos que conta |
| `UltimoNumero` | `int` | Último número atribuído; o primeiro é 1 |
| `UltimaData` | `DateOnly` | Data do último documento numerado |

- Índice único `(SerieId, Ano)`.
- O construtor e os setters são internos ao `Core`: os módulos não criam nem alteram contadores.

### Regras comuns

- **`DateOnly`:** fica como `date` nos dois SGBD. Não tem fuso, por isso a regra do UTC (ADR 0004 e D6 da especificação da plataforma), que é sobre `DateTime`, não se lhe aplica.
- **Nome da chave estrangeira para `Empresa`:** `EntidadeDeEmpresa<T>()` passa a dar-lhe o nome `FK_{Tabela}_Empresa`. O nome por omissão do EF, `FK_ContadorSerie_Empresa_EmpresaId`, tem 34 caracteres, acima do limite de 30 (ADR 0004). Com o nome novo e com a chave alternativa `AK_{Tabela}_Empresa` no lugar do índice em `EmpresaId` (ADR 0025), as tabelas das entidades de empresa podem ter até 19 caracteres. Todos os identificadores destas duas tabelas cabem no limite.

### `NumeroDocumento`

`readonly record struct NumeroDocumento(string TipoDocumento, string Codigo, int Ano, int Numero)`. O `ToString()` devolve o número completo (N4): `FT A2026/15`. Não se guarda na base: os documentos guardam `SerieId`, `Ano` e `Numero`, e o texto deriva deles.

## 5. Numerador

```csharp
// Uso típico num módulo (Fase 2)
await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
var numero = await numerador.NumerarAsync(contexto, serieId, dataFactura, ct); // FT A2026/15
contexto.Add(new Factura(serieId, numero, dataFactura /* , … */));
await contexto.SaveChangesAsync(ct);
await transaccao.CommitAsync(ct);
```

- **Assinatura:** `Task<NumeroDocumento> NumerarAsync(SiGestaoDbContext contexto, Guid serieId, DateOnly data, CancellationToken ct)`.
- **Registo:** o `Numerador` recebe um `TimeProvider` pelo construtor e regista-se como serviço com âmbito por pedido. O host regista `TimeProvider.System`; os testes usam uma subclasse de `TimeProvider` com a hora fixa.

### Recusas antes de ir à base

Todas com excepção e mensagem em português:

- não há transacção activa (`contexto.Database.CurrentTransaction` nulo): o contador seria gravado à parte do documento e um erro posterior deixaria um buraco;
- o `ChangeTracker` tem alterações pendentes: o numerador grava o contador com `SaveChangesAsync`, que gravaria também o documento ainda sem número;
- não há empresa activa.

### Passos

1. **Data.** Lê o `Fuso` da `Empresa` activa (sem tracking) e calcula o dia local. Uma data posterior é recusada. Com as datas a não recuar (N5), uma data futura por engano impediria numerar até esse dia. A recusa vem antes do bloqueio, para as outras transacções da série não esperarem por um pedido que nunca podia numerar.
2. **Bloqueio.** `Set<Serie>().Where(s => s.Id == serieId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Versao, x => x.Versao + 1))`. O filtro «Empresa» limita-o à empresa activa. O `UPDATE` deixa a linha bloqueada até ao commit ou ao rollback, nos dois SGBD. Se não actualizar nenhuma linha, a série não existe nesta empresa: recusa, sem dizer se existe noutra.
3. **Contador.** Primeiro larga (`Detached`) os `ContadorSerie` desta série que o contexto já segue. Uma query com tracking devolveria essas instâncias com os valores em memória, e o EF não os repõe num rollback: a numeração repetida no mesmo contexto, por exemplo depois de um impasse, partiria de valores antigos e daria `DbUpdateConcurrencyException`. Depois lê, com tracking, o `ContadorSerie` de `(serieId, data.Year)`, já com os valores confirmados na base:
   - se não existir, cria-o com `UltimoNumero = 1` e `UltimaData = data`. O bloqueio do passo 2 impede que outra transacção o crie ao mesmo tempo, por isso não há corrida no índice único;
   - se existir e `data` for anterior à `UltimaData`, recusa;
   - nos outros casos, soma 1 ao `UltimoNumero` e guarda `data` em `UltimaData`.
4. **Gravação.** `SaveChangesAsync`, que só tem o contador pendente; o `SiGestaoDbContext` trata da `Versao` e da `EmpresaId`.
5. Devolve o `NumeroDocumento`.

### Propriedades

- **Sem buracos:** o contador e o documento gravam-se na mesma transacção; um rollback desfaz os dois.
- **Sem repetições:** duas transacções na mesma série esperam uma pela outra no passo 2. A segunda só lê o contador depois de a primeira terminar.
- **Séries independentes:** séries diferentes estão em linhas diferentes e não se bloqueiam entre si.
- **Isolamento:** o numerador funciona no isolamento por omissão dos dois SGBD, READ COMMITTED, em que cada comando vê o que já foi confirmado. Com isolamento mais alto (REPEATABLE READ, SNAPSHOT), o SGBD recusa a segunda transacção com erro de serialização em vez de repetir o número.
- **Impasses:** duas transacções que numerem duas séries por ordem inversa podem ficar em impasse. O SGBD detecta-o e cancela uma, que o chamador repete. A regra recomendada é numerar um documento por transacção.
- **Contenção:** o bloqueio dura até ao commit, por isso a transacção do documento tem de ser curta: nada de chamadas externas entre a numeração e o commit.

## 6. Protecções do histórico (N10)

- **`SaveChanges`:** dá excepção se houver uma `Serie` alterada ou eliminada, ou um `ContadorSerie` eliminado. A `Versao` da série só muda pelo `ExecuteUpdate` do numerador, que não passa pelo `SaveChanges`.
- **Interceptor de escritas em lote** (o do ADR 0015), antes de ir à base:
  - recusa `ExecuteDelete` sobre `Serie` e `ContadorSerie`;
  - recusa qualquer `ExecuteUpdate` sobre `ContadorSerie`;
  - na `Serie`, só aceita `ExecuteUpdate` que altere apenas a `Versao`.
- **Regra para os documentos (Fase 2):** cada entidade numerada guarda `SerieId`, `Ano` e `Numero` e tem índice único `(SerieId, Ano, Numero)`, segunda defesa contra números repetidos. O `guardiao-dados` verifica-o.

As mensagens não incluem dados de outra empresa.

## 7. Dados fictícios e distro

### Dados fictícios

- O `GeradorDadosFicticios` dá `Fuso = "Africa/Maputo"` às empresas que gera.
- O cenário `Demonstracao` acrescenta:
  - séries `FT A` e `NC A` em cada uma das três empresas fixas;
  - série `FT A` em cada uma das vinte empresas geradas;
  - na primeira empresa fixa, a série `FT A` continua o software anterior em 2026 (último número 1234, última data 2026-06-30): a próxima factura de 2026 é a `FT A2026/1235`.
- O cenário não numera documentos, porque ainda não há documentos.

### Distro Comunidade

- Migração `Numeracao`, em cada provedor: coluna `Fuso` na `Empresa` e tabelas `Serie` e `ContadorSerie`.
- Ainda não há bases em produção. As bases de demonstração recriam-se com `migrar` e `semear --cenario Demonstracao`.
- O host regista `TimeProvider.System` e o `Numerador`.

## 8. Estratégia de testes

| Projecto | Tipo | O que prova |
|---|---|---|
| `Core.Tests` | Unitários | `Fuso` válido e inválido; `Empresa.Hoje` na viragem do ano (31/12/2026 às 22:30 UTC é 1/1/2027 em `Africa/Maputo`); validação do tipo e do código da série; continuação com número inferior a 1 ou com só um dos dois valores é recusada; `NumeroDocumento.ToString()` dá `FT A2026/15` |
| `Core.Tests` | Integração, nos dois SGBD | 50 tarefas em simultâneo na mesma série, cada uma com o seu contexto e a sua transacção, recebem os números 1 a 50, sem repetições nem buracos. Um rollback não gasta número, e numerar de novo no mesmo contexto, numa transacção nova, dá o número que o rollback devolveu. Com a transacção da série A aberta e bloqueada, a série B numera dentro de um prazo curto. O primeiro documento de 2027 recebe o 1, e 2026 continua a sua contagem. Data anterior à última e data posterior ao dia local da empresa são recusadas. A continuação do 1234 dá o 1235. São recusados: numerar sem transacção, com alterações pendentes, sem empresa activa e com a série de outra empresa. As protecções da secção 6 recusam o que devem. Os índices únicos da série e do contador existem |
| `SampleData.Tests` | Unitários | O cenário `Demonstracao` tem as séries da secção 7, e a continuação da primeira empresa fixa, iguais em cada execução |
| `Comunidade.Tests` | Integração, nos dois SGBD | A migração `Numeracao` aplica-se; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações; `semear --cenario Demonstracao` grava as séries e o contador da continuação |

O teste de concorrência usa a base real, não o provedor em memória: só o SGBD prova o bloqueio.

## 9. Documentação

**Neste pull request:** esta especificação; ADR 0018 (numeração de documentos); glossário com os termos novos e a definição de Série revista; `ROADMAP.md` com a ligação.

**Na implementação** (etapa do `documentador`):

- `docs/guias/convencoes.md`: numerar antes de adicionar o documento, um documento por transacção, índice único `(SerieId, Ano, Numero)` nas entidades numeradas, data do documento a partir de `Empresa.Hoje`;
- `docs/guias/testes.md`: o teste de concorrência e o relógio fixo;
- `docs/arquitectura/visao-geral.md`: a numeração no `Core`;
- `docs/guias/criar-uma-distro.md`: registar `TimeProvider.System` e o `Numerador`, e imagens com tzdata (secção 11).

## 10. Critérios de aceitação

1. `dotnet build` passa com avisos como erros, sem supressões de avisos `IL2xxx` ou `IL3xxx`.
2. Em PostgreSQL 19 e SQL Server 2025, 50 transacções em simultâneo na mesma série recebem os números 1 a 50, sem repetições nem buracos.
3. Existem testes, verdes nos dois SGBD, que provam: um rollback não gasta número, e a numeração repetida no mesmo contexto dá o número devolvido; séries diferentes não se bloqueiam; a contagem recomeça no ano novo e o ano anterior continua; datas anteriores à última e posteriores ao dia local da empresa são recusadas; a continuação funciona; as recusas da secção 5 e as protecções da secção 6.
4. `Empresa.Hoje` dá o dia local de `Africa/Maputo` na viragem do ano, e um `Fuso` desconhecido é recusado.
5. A migração `Numeracao` aplica-se nos dois SGBD; `HasPendingModelChanges()` é falso e o `VerificadorModelo` não encontra violações (incluindo os identificadores até 30 caracteres).
6. Num PostgreSQL 19 e num SQL Server 2025 vazios, `migrar` seguido de `semear --cenario Demonstracao` deixa as séries da secção 7, e numerar a série `FT A` da primeira empresa fixa com a data 2026-07-01, com o relógio fixo numa data posterior, dá `FT A2026/1235`.
7. `dotnet format --verify-no-changes` passa.
8. O ADR 0018 está aceite; o glossário tem os termos novos; os guias da secção 9 estão actualizados.
9. Nenhuma definição do repositório no GitHub foi alterada e nenhum pacote foi publicado.

## 11. Riscos

| Risco | Mitigação |
|---|---|
| Um host com `InvariantGlobalization` no Windows, ou uma imagem Linux sem tzdata (por exemplo, as imagens *chiseled* do .NET), não encontra `Africa/Maputo` (secção 12) | Os projectos não usam `InvariantGlobalization`; o `Comunidade.Tests` cria empresas com `Africa/Maputo` no runner do CI; o guia de distros pede imagens com tzdata (as variantes `-extra`) |
| Impasse entre transacções que numerem duas séries por ordem inversa | O SGBD cancela uma; o chamador repete. Recomenda-se um documento por transacção (convenções) |
| Contenção numa série muito usada, porque o bloqueio dura até ao commit | Transacções curtas; um ponto de venda com muito movimento usa série própria |
| Uma continuação com número ou data errados não se corrige, porque os contadores não se alteram | Cria-se outra série, com outro código; o guia avisa para conferir os valores antes de gravar |
| Um módulo passa uma data tirada do relógio UTC e erra o ano nas primeiras horas de 1 de Janeiro | `Empresa.Hoje` é a forma documentada; o `revisor-pr` verifica-o |
| As regras novas do interceptor dependem da forma da árvore de expressão do EF | Os testes das recusas falham se o interceptor deixar de as ver, como no ADR 0015 |
| O `DateOnly` e o bloqueio por `UPDATE` não foram verificados no MySQL nem no Oracle | Verificam-se quando o Nível 2 entrar (ADR 0004), com os mesmos testes de integração |

## 12. Evidência

- **V1** (`siGestaoV1`, `Classes/Documento.cs`): o número é `MAX(NumeroDoc) + 1` por instituição, ano e tipo, lido antes de gravar; dois pedidos em simultâneo lêem o mesmo máximo.
- **Biblioteca SAF-T** (`SimansoftMZ/SAF-T`): o `InvoiceNo` tem o formato `FT 001/0001`, e o gerador de Moçambique tira o número com `InvoiceNo.Split('/')[1]`. Um formato com duas barras partiria essa leitura.
- **Fusos** (prova descartável de 2026-11-30, Windows 11 ARM64, .NET 11.0.0): `TimeZoneInfo.TryFindSystemTimeZoneById("Africa/Maputo")` encontra o fuso, com desvio de +02:00 e sem hora de Verão; 31/12/2026 às 22:30 UTC converte-se em 1/1/2027. Com `InvariantGlobalization=true`, `Africa/Maputo` não é encontrado (só o identificador Windows `South Africa Standard Time`).

# Convenções de nomes

- Conceitos de negócio em português, sem acentos nem cedilhas nos identificadores: `Factura`, `LinhaFactura`, `Fornecedor`.
- Convenções do .NET: PascalCase, prefixo `I` nas interfaces, sufixo `Async`.
- Sufixos e padrões técnicos do framework ficam em inglês: `VendasDbContext`, `FacturaEndpoints`, `AddVendas()`, `*.Tests`.
- Sem prefixos de tipo (`Tb`) nem `_` em nomes de tabelas.
- Raiz dos namespaces e pacotes: `Simansoft.SiGestao`.
- Nomes de projectos e pacotes que descrevem estrutura seguem o padrão universal do .NET, em inglês: `Core`, `Contracts`, `Testing`, `Tests`. Os módulos de negócio têm o nome do conceito, em português: `Simansoft.SiGestao.Vendas`. Ver [ADR 0013](../adr/0013-nomes-de-projectos.md).
- Documentação, comentários, mensagens de commit e de erro em português de Moçambique.
- Toda a API pública tem comentário XML de documentação; o build falha sem ele (CS1591).
- O [glossário](glossario.md) fixa o termo de cada conceito, para não haver sinónimos no código.

## Pastas e namespaces

- Dentro de cada projecto, os ficheiros agrupam-se em pastas por conceito. No `Core`: `Dados/` (tipos base e acesso a dados), `Empresas/`, `Numeracao/`, `Identidade/` e, com o sub-projecto seguinte, `Auditoria/`.
- O nome da pasta é o termo do glossário, sem acentos, no plural quando agrupa entidades (`Empresas`).
- Na raiz do projecto ficam só os tipos que não pertencem a nenhum conceito, como o `InformacaoProduto`.
- O namespace é igual ao caminho: `src/Simansoft.SiGestao.Core/Empresas/Empresa.cs` está em `Simansoft.SiGestao.Core.Empresas`. O build falha se não for (IDE0130, com `dotnet_style_namespace_match_folder = true:warning` no `.editorconfig`).
- Os projectos de testes espelham as pastas do projecto que testam: `tests/Simansoft.SiGestao.Core.Tests/Empresas/EmpresaTests.cs`, em `Simansoft.SiGestao.Core.Tests.Empresas`.

## Texto

- Toda a `string` tem `HasMaxLength` (ADR 0028). A excepção é o texto livre: `.TextoLivre()`, de `Simansoft.SiGestao.Core.Dados`, marca uma `string` sem tamanho máximo.
- Uma `string` em chave, índice ou chave estrangeira não pode ser texto livre: tem de ter `HasMaxLength`, porque os SGBD não indexam texto sem tamanho. O `VerificadorModelo` do kit de testes aponta as duas situações.

## Exemplos

| Certo | Errado | Porquê |
|---|---|---|
| `Factura` | `TbFactura`, `Invoice` | Sem prefixo de tipo; negócio em português |
| `LinhaFactura` | `Factura_Linha` | Sem `_` |
| `Armazem` | `Armazém` | Sem acentos em identificadores |
| `VendasDbContext` | `ContextoBdVendas` | Sufixo do framework em inglês |
| `Simansoft.SiGestao.Core` | `Simansoft.SiGestao.Nucleo` | Nome de projecto com padrão universal |
| `AddVendas()` | `AdicionarVendas()` | Padrão do framework |
| `ObterFacturaAsync` | `ObterFactura` (assíncrono) | Sufixo `Async` |
| `Core/Empresas/Empresa.cs` em `Simansoft.SiGestao.Core.Empresas` | `Core/Empresa.cs` ou namespace `Simansoft.SiGestao.Core` | Pasta por conceito, namespace igual à pasta |

## Modelo de dados

- A tabela tem o nome da entidade, no singular (`Factura`). Os contextos não declaram propriedades `DbSet`: acedem-se com `Set<T>()`.
- Não se usa `ToTable` (regra D5 da [especificação da plataforma](../especificacoes/2026-11-30-plataforma-design.md)), porque os nomes `AK_{Tabela}_Empresa`, `FK_{Tabela}_Empresa` e `IX_{Tabela}_{Referencia}` vêm do nome da tabela.
- As entidades de empresa registam-se com `modelBuilder.EntidadeDeEmpresa<T>(contexto)`. As configurações aplicam-se uma a uma com `ApplyConfiguration`. Não se usa pooling de contextos ([ADR 0014](../adr/0014-composicao-do-modelo-de-dados.md)).
- Limites de nomes (30 caracteres, ADR 0028):
  - a tabela de uma entidade de empresa tem 19 caracteres ou menos, porque `AK_{Tabela}_Empresa` é o nome mais longo (`Tabela` + 11);
  - em `FK_{Tabela}_{Referencia}` e `IX_{Tabela}_{Referencia}`, a soma dos caracteres da tabela e da referência é 26 ou menos.
- Referências entre entidades de empresa configuram-se com `ReferenciaDeEmpresa` (ADR 0025), que dá os nomes `FK_{Tabela}_{Referencia}` e `IX_{Tabela}_{Referencia}`, com `{Referencia}` sem o sufixo `Id`:
  - a eliminação é `Restrict`, `Cascade` ou `ClientSetNull`; nunca `SetNull`, que a base aplica também ao `EmpresaId`;
  - o SQL Server recusa dois caminhos de cascata para a mesma tabela (erro 1785). Só um caminho pode ser `Cascade`; os outros usam `Restrict` ou `ClientSetNull`;
  - se o negócio pede que a referência fique vazia ao apagar a referida, o módulo carrega antes os dependentes. Só então o `ClientSetNull` põe a referência a nulo, no mesmo `SaveChanges`;
  - um `Id` vindo de fora lê-se primeiro com o filtro «Empresa», e é dessa leitura que vem a mensagem em português. A base recusa o `Id` de outra empresa, mas o erro dela não se mostra ao utilizador;
  - se outro índice já cobre a chave estrangeira, o EF não cria o `IX_{Tabela}_{Referencia}`. Em `ContadorSerie` não existe, porque `IX_ContadorSerie_Serie_Ano` cobre o `SerieId`.
- A navegação inversa do `ReferenciaDeEmpresa` é opcional e vem no fim (`navegacaoInversa`): a colecção da referida com as dependentes. Serve para gravar as dependentes no mesmo `SaveChanges` que a referida. A `Serie` nova leva o contador da continuação na colecção `Contadores`, e o `EmpresaId` do contador vem da série pela navegação. Sem o parâmetro, a configuração e as chamadas existentes ficam iguais.
- Séries e contadores de série não se alteram nem se apagam. O `SaveChanges` recusa a alteração ou a eliminação de uma `Serie` e a eliminação de um `ContadorSerie`. O contador só o `Core` o altera, por setters internos, e um contador alterado não é recusado: grava-se com a `Versao` seguinte. Os setters internos não impedem um módulo de o alterar por `Entry(...).Property(...)`; não deve fazê-lo.
- A `Empresa` tem quatro regras de escrita, que o `SaveChanges` aplica:
  - uma empresa nova grava-se só sem empresa activa;
  - uma empresa alterada grava-se só com ela própria activa; sem empresa activa, ou com outra, é recusada;
  - de uma empresa só se alteram o `Nome` e o `Fuso`;
  - uma empresa nunca se apaga.
- Para alterar uma empresa, lê-se com tracking e atribuem-se `Nome` e `Fuso`. Um `Update` de uma empresa desligada é recusado, mesmo sem mudar valores, porque marca todas as propriedades como alteradas.
- `ExecuteUpdate` e `ExecuteDelete` sobre a `Empresa` não se usam. O `SaveChanges` não os vê, e o `IsolamentoInterceptor` recusa o `ExecuteDelete` e o `ExecuteUpdate` que não atribua só a `Versao` (a `Empresa` é auditada; ver a [auditoria](criar-uma-distro.md#auditoria)).
- A continuação do software anterior indica-se na criação da série, com o último número (pelo menos 1) e a última data juntos; um sem o outro é recusado. Cria o contador do ano dessa data. Não se corrige depois: a série não se altera e o contador não se apaga. Antes de gravar, confere-se o número e a data com o software anterior. A data não pode ser posterior ao dia local da empresa: as datas não recuam, por isso uma data futura impede de numerar até esse dia. O construtor não o verifica, porque não tem relógio nem empresa. Se o valor estiver errado, a saída é criar outra série, com outro código (secção 11 da [especificação](../especificacoes/2026-11-30-numeracao-design.md)).
- Linhas novas com `Add`. O `Id` nasce preenchido, por isso o EF trata a linha como existente: `Update` marca-a toda como alterada, e `Attach` deixa-a inalterada, sem gravar nada até se alterarem ou marcarem as propriedades. Para alterar ou eliminar uma entidade anexada, ela tem de trazer a `Versao` lida; senão a gravação dá conflito (`DbUpdateConcurrencyException`).
- O `Id` das entidades de empresa tem `ValueGeneratedNever` (em `EntidadeDeEmpresa<T>`), e o `Empresa` e o `Utilizador` têm-no no `SiGestaoDbContext`. É o cliente que gera o `Id` (`Guid.CreateVersion7()` em `Entidade`). Sem isto, uma entidade filha acrescentada por navegação a uma já gravada fica `Modified` em vez de `Added`.
- Datas: `DateTime` em UTC, guardadas ao microssegundo. O `UtcConverter` trunca na escrita e nos parâmetros das consultas; o objecto em memória mantém os ticks até ser lido de novo.
- Se o `SaveChanges` recusar uma gravação, as entidades já vistas podem ficar com `EmpresaId` e `Versao` acertados em memória. Uma nova tentativa dá o mesmo resultado.
- Escritas em lote e leituras entre empresas: o `IsolamentoInterceptor` recusa, antes de ir à base, o que o [ADR 0015](../adr/0015-isolamento-entre-empresas.md) proíbe.
- Quem usa `ExecuteUpdate` incrementa a `Versao` no mesmo comando (`SetProperty(r => r.Versao, r => r.Versao + 1)`) e nunca atribui `EmpresaId` ([ADR 0014](../adr/0014-composicao-do-modelo-de-dados.md)). Nas entidades auditadas, o `IsolamentoInterceptor` recusa o `ExecuteDelete` e o `ExecuteUpdate` que atribua outra coisa além da `Versao` (regra A8, [ADR 0024](../adr/0024-auditoria.md)); confere que se atribui a `Versao`, não que o valor seja `Versao + 1`. Nas entidades fora da auditoria, somar 1 à `Versao` no mesmo comando continua a ser convenção, e atribuir `EmpresaId` é sempre recusado. Ver a [auditoria](criar-uma-distro.md#auditoria).
- Nas séries e contadores, o `IsolamentoInterceptor` recusa, antes de ir à base, o `ExecuteDelete` sobre `Serie` e `ContadorSerie` (também por navegação ou tipo base) e qualquer `ExecuteUpdate` sobre `ContadorSerie`. Na `Serie`, só aceita o `ExecuteUpdate` que altere apenas a `Versao` (o bloqueio do numerador), e esse continua sujeito às outras regras das escritas em lote, como o filtro «Empresa» e a fonte sem projecção. Ver [ADR 0018](../adr/0018-numeracao-de-documentos.md).
- Os seletores do `SetProperty` são lambdas de membros (`r => r.Descricao`, `r => r.Dados.Campo`). Nunca `EF.Property`: o interceptor recusa-o, mesmo que não toque em `EmpresaId`.
- O `ExecuteUpdate` aplica-se à própria entidade: antes dele só `Where`, ordenação, `Skip`, `Take`, filtros, tracking e `TagWith`. Uma projecção (`Select`, `Join`, ...) dá outro nome às colunas e esconderia o `EmpresaId`, por isso o interceptor recusa-a.
- Ler entre empresas usa `IgnoreQueryFilters(["Empresa"])` com `AsNoTracking()` ou `AsNoTrackingWithIdentityResolution()` na própria query. Não há `AsTracking` em nenhum ponto da query, subqueries incluídas. O modo por omissão do contexto não conta: sem o operador na query, a leitura é recusada.
- `IgnoreQueryFilters()` sem nomes também ignora o filtro «Empresa», e conta para estas regras.
- Para escrever noutra empresa abre-se um âmbito novo, com o contexto dessa empresa. Não se altera o `EmpresaId` de uma entidade existente. O âmbito novo recebe também a auditoria do pedido, com `ContextoAuditoria.CopiarDe`, uma vez por âmbito e antes de gravar: se o âmbito nasce dentro da estratégia de execução, copia-se em cada tentativa, porque cada tentativa abre âmbitos novos; se nasce fora dela, copia-se uma só vez, porque o âmbito serve todas as tentativas e a cópia lança `InvalidOperationException` depois de ele ter gravado. Ver [criar uma distro](criar-uma-distro.md#auditoria).
- O `OnConfiguring` do `SiGestaoDbContext` está selado (`sealed override`). As distros configuram as opções por `AddDbContext`, não por herança.
- O interceptor só vê LINQ. O SQL escrito à mão (`FromSql`, `SqlQuery`, `ExecuteSql`), já proibido pelo [ADR 0028](../adr/0028-sgbd-e-azure.md), também contornaria o isolamento.
- O `Utilizador` é global: herda `Entidade`, sem `EmpresaId` nem filtro «Empresa». As referências a ele são chaves simples, fora da regra do [ADR 0025](../adr/0025-referencias-entre-entidades-de-empresa.md). O nome por omissão da chave estrangeira passa de 30 caracteres, por isso leva nome à mão (`FK_Acesso_Utilizador`).
- O `Convite` é de empresa. A referência ao perfil usa `ReferenciaDeEmpresa` com `ClientSetNull`, porque o convite pode ficar sem perfil (`PerfilId` nulo). Quem apaga o perfil carrega antes os convites aceites e cancelados; sem os carregar, a base recusa a eliminação, porque não faz `SET NULL`. A referência a quem convidou é uma chave simples para o `Utilizador`, com `Restrict` e nome à mão (`FK_Convite_ConvidadoPor`).
- O `Expirado` do `Convite` não se guarda: calcula-se com o `TimeProvider` a partir de `ExpiraEm` e do `Estado`.
- O email do convite segue a validação e a normalização do `Utilizador` (`Utilizador.NormalizarEmail`).
- Os convites alteram-se só pelo `GestorConvites` (`Identidade/GestorConvites.cs`), dentro da transacção do chamador. `Estado` e `ExpiraEm` têm setters internos, e o `revisor-pr` confere que ninguém os altera de fora. O `ConcederAsync` do `GestorAcessos`, chamado por `DarAcessoAsync` e pelo `GestorConvites`, também põe convites em `Cancelado` ou `Aceite`.
- Os cancelamentos são entidades carregadas com tracking (`AsTracking`): põe-se `Estado = Cancelado` e grava-se pelo `SaveChanges`, para a auditoria ver a mudança ([ADR 0024](../adr/0024-auditoria.md)). Nunca um `ExecuteUpdate` sobre o `Estado`; a auditoria só aceita o `ExecuteUpdate` que atribui apenas a `Versao`, e no bloqueio esse soma 1 por convenção.
- O `EmailConfirmado` do `Utilizador` tem setter interno e renova o carimbo de segurança, como o `Activo`.
- O email guarda-se sem espaços nas pontas e normalizado em maiúsculas invariantes, como o Identity; é essa forma que tem o índice único. O `Core` não valida o formato do email.
- O perfil Administrador só o `Core` cria (método interno `Perfil.CriarAdministrador()`). Não se altera nem se apaga, e o `SaveChanges` recusa também um perfil novo com a marca de administrador e outro nome. Por isso o índice único do nome dá um só Administrador por empresa.
- O perfil só aceita códigos do catálogo, que o construtor recebe de quem o cria, e não aceita códigos repetidos. O nome não tem espaços nas pontas. Com a colação por omissão de cada um, o índice único do nome do perfil distingue maiúsculas no PostgreSQL e não no SQL Server. O nome «Administrador», em qualquer capitalização, está reservado ao perfil Administrador. O nome do perfil não é normalizado: com essas colações, duas composições Unicode do mesmo texto podem colidir no SQL Server e não no PostgreSQL.
- As permissões de um perfil mudam só por `DefinirPermissoes` (interno, no `Perfil`), que tira e acrescenta só as linhas que mudam. A lista `Permissoes` é interna por isso; o `revisor-pr` confere que ninguém a altera de fora.
- `Activo` e `AdministradorInstalacao` têm setters internos, e cada mudança renova o `CarimboSeguranca`. Quem os altera fica reservado ao `GestorAcessos` (secção [Acessos](#acessos)). O mesmo vale para dar, mudar e retirar acessos (`Acesso`): o `SaveChanges` não trava o `Remove` de um acesso feito fora dele, é convenção.
- As colunas `byte[]` procuram-se só pelas procuras do `Core` (`ChaveAcesso.ProcurarPorCredencial`, `LoginExterno.ProcurarPorChave`), que comparam também o comprimento. Assim os zeros à direita não igualam dois valores diferentes.
- A `ChaveFornecedor` guarda-se em UTF-8 estrito (`UTF8Encoding(false, throwOnInvalidBytes: true)`): um substituto solto é recusado, não trocado por U+FFFD.
- Os logins removidos ficam na tabela, com `RemovidoEm`. Só a associação manual e o convite reactivam a mesma linha (`Reactivar`), porque `IX_LoginExterno_Chave` é único. A entrada externa nunca reactiva (`PodeReactivar = false`).
- `ChaveAcesso` e `LoginExterno` são globais, sem `EmpresaId`, com FK simples para o `Utilizador` (`FK_ChaveAcesso_Utilizador`, `FK_LoginExterno_Utilizador`, `Restrict`).
- Colunas de texto opcionais são nulas ou não vazias: o texto vazio é recusado.

### Numeração de documentos

- Numera-se **antes** de adicionar o documento ao contexto, dentro da transacção do módulo: primeiro `NumerarAsync`, depois `contexto.Add(...)`. O `Numerador` (`Simansoft.SiGestao.Core.Numeracao`) recusa com `InvalidOperationException` um contexto sem transacção activa, com alterações pendentes ou sem empresa activa. Um `TransactionScope` não conta como transacção activa, porque não preenche `Database.CurrentTransaction`.
- Um documento por transacção. Duas transacções que numerem duas séries por ordem inversa podem entrar em impasse; o SGBD cancela uma, e o chamador repete.
- Transacção curta: o bloqueio da série dura até ao commit, por isso não há chamadas a serviços externos entre a numeração e o commit.
- Cada entidade numerada guarda `SerieId`, `Ano` e `Numero`, e tem índice único `(SerieId, Ano, Numero)`. É a segunda defesa contra números repetidos; o número completo (`NumeroDocumento`) deriva destes campos.
- A data do documento vem de `Empresa.Hoje(relogio)`, não do relógio UTC. O numerador recusa, com `ArgumentException` no parâmetro `data`, uma data posterior ao dia local da empresa e uma data anterior à do último documento da série nesse ano.
- O numerador recusa também, com `ArgumentException` no parâmetro `data`, uma data de um ano anterior ao do primeiro contador da série. Vale para todas as séries: a continuação só cobre o ano da última data, e uma série sem continuação pode usar o código de uma série que o software anterior numerou até ao ano passado. Nos dois casos, os anos anteriores podem ter números do software anterior, por isso não começam em 1. Um ano sem contador, posterior ao primeiro, começa em 1.
- O numerador recusa, com `InvalidOperationException`, um contador que já está em `int.MaxValue`: a série esgotou os números do ano do documento. O contador é por ano, por isso a série continua a numerar documentos de outros anos.
- O contexto pode seguir a `Serie` quando numera, com ou sem os contadores carregados: o numerador grava só o contador do ano. Não actualiza a instância seguida, por isso a `Versao` em memória fica atrás da gravada.
- O numerador conta com o isolamento por omissão, READ COMMITTED, incluindo RCSI. Com isolamento mais alto, o SGBD recusa a segunda transacção com erro de serialização ou impasse, em vez de repetir o número.
- Depois de qualquer excepção do `NumerarAsync`, o chamador desfaz a transacção e, se quiser repetir, abre outra. No PostgreSQL, um erro de SQL deixa a transacção abortada. A data posterior ao dia local recusa-se antes de bloquear a série. As outras recusas de data e a do contador esgotado vêm depois do bloqueio e deixam a `Versao` da série somada nessa transacção; um commit grava-a, sem efeito no histórico.
- Uma distro que ligue a repetição automática do EF (`EnableRetryOnFailure`) tem de pôr a transacção dentro de `CreateExecutionStrategy().ExecuteAsync`.

### Permissões

- O módulo declara as suas permissões numa classe estática do seu projecto, como a `PermissoesBase` do `Core`. Cada uma tem um código `Area.Accao`: dois segmentos separados por um ponto, só com letras (A–Z, a–z), cada um começado por maiúscula, até 100 caracteres. `Vendas.Emitir` é válido; `vendas.emitir`, `Vendas.Emitir2` e `Vendas.Emitir.Tudo` não são.
- `new Permissao(codigo, descricao)` recusa um código fora desta regra e uma descrição vazia.
- O módulo regista as suas no método de registo, com `servicos.AddPermissoes(...)`. A chamada recusa com `ArgumentException` um código já registado, na base, por outra chamada de `AddPermissoes` ou na mesma chamada. A comparação não distingue maiúsculas: `Vendas.EMITIR` repete `Vendas.Emitir`, e o erro sai na chamada que o repete. Uma `Permissao` não se regista no contentor por outra via: a chamada não a vê, e um código repetido só daria erro quando o catálogo se resolvesse.
- As quatro permissões da base já estão no catálogo. Não se registam outra vez: a chamada recusa-as como repetidas.
- O `CatalogoPermissoes` é registado como singleton pelo `AddPermissoes`, com a base sempre primeiro e depois as dos módulos, pela ordem de registo. `Todas` devolve-as todas; `Contem(codigo)` diz se um código existe, com comparação exacta. O construtor do catálogo não junta a base, por isso o `CatalogoPermissoes` não se regista à mão: o `AddPermissoes` substitui um que já esteja registado.

### Acessos

- O perfil Administrador cria-o só o `CriarPerfilAdministradorAsync`, e só numa empresa sem Administrador. Os acessos (`Acesso`), `Activo` e `AdministradorInstalacao` alteram-se só pelo `GestorAcessos`, em `Identidade/GestorAcessos.cs`.
- As operações correm dentro da transacção do chamador, com um contexto sem alterações pendentes. Excepto `AlterarUtilizadorAsync`, exigem empresa activa. Depois de qualquer excepção, o chamador desfaz a transacção. O gestor pode largar do contexto a instância do `Acesso` ou do `Utilizador` que o chamador já seguisse, mesmo quando recusa; o chamador usa a que o gestor devolve e não grava pela antiga.
- Regra «cabe»: um perfil cabe no autor se o autor for Administrador, ou se o perfil não for o Administrador e todos os seus códigos estiverem nos do autor. As permissões do autor não vêm do chamador: o gestor recebe o `autorId` e lê o acesso dele à empresa activa, depois do bloqueio.
- Dar, mudar e retirar um acesso, os convites e o apagamento de perfis seguem a ordem bloquear, ler, contar, gravar, depois de validar o contexto.
  - Bloqueiam a linha do perfil Administrador da empresa activa, com um `ExecuteUpdate` da `Versao` (`BloquearAdministradorAsync`). É o mesmo bloqueio para todas as escritas de acessos, convites e perfis apagados: dar, mudar e retirar acessos; convidar, cancelar, reenviar e aceitar convites; apagar perfis ([ADR 0021](../adr/0021-auto-registo-convites-e-email.md)).
  - `AlterarUtilizadorAsync` lê primeiro o alvo e só bloqueia quando o pedido tira o estado activo ou a marca a um administrador da instalação activo: bloqueia então os administradores activos e sempre o próprio alvo, que fica preso até ao fim da transacção; depois relê o alvo, conta e grava. Se a releitura mostrar que o alvo passou entretanto a administrador activo, recusa com a excepção da `Versao`, porque não bloqueou.
  - `CriarPerfilAdministradorAsync` não bloqueia: o índice único do nome recusa um segundo Administrador.
- Dar um acesso cancela os convites pendentes do mesmo email (`ConcederAsync`), no mesmo `SaveChanges` que grava o acesso. Se um desses convites não couber no autor, a recusa é para o acesso inteiro.
- Apagar um perfil é do `GestorAcessos` (`ApagarPerfilAsync`), com o mesmo bloqueio; o `DELETE` chama-o dentro de `EscreverAsync`. Carrega-se o perfil com as permissões e os convites dele (aceites e cancelados, porque os pendentes recusam), remove-se o perfil e um só `SaveChanges` põe a nulo o `PerfilId` desses convites (`ClientSetNull`). Um convite pendente recusa o apagamento mesmo que esteja expirado.
- Excepções e o que significam. A fase 8 já chama o `GestorAcessos` em dois sítios, `CriarPerfilAdministradorAsync` (no `POST empresas`) e `AlterarUtilizadorAsync` (no `PUT utilizadores/{id}`), e traduz só o que lhes cabe: `ArgumentException` de `utilizadorId` em 404 e de `nome` em 400; `InvalidOperationException` com a mensagem do último administrador da instalação, e `DbUpdateConcurrencyException`, em 409. As outras sobem e dão 500. Os endpoints de acessos (fase 10) traduzem o resto assim: `UnauthorizedAccessException` em 403, só pelas duas mensagens constantes (perfil que não cabe, `MensagemNaoCabe`, e autor sem acesso à empresa, `MensagemSemAcesso`); `ArgumentException` em 404, pelo `ParamName` (`perfilId`, `acessoId` ou `utilizadorId`); `InvalidOperationException` em 409, só pelas mensagens constantes do utilizador que já tem acesso (`MensagemJaTemAcesso`) e do último Administrador (`MensagemUltimoAdministrador`); e `DbUpdateConcurrencyException` (`Versao` diferente) em 409. Qualquer outra excepção sobe e dá 500. Em particular, a empresa sem perfil Administrador (`InvalidOperationException` de `BloquearAdministradorAsync`) dá 500 e não 409: a API não a cria, por isso não é um estado que se responda como conflito (dúvida 7 do plano da fase 10). As recusas do contexto (sem transacção, com alterações pendentes, sem empresa) são erros de uso, que os endpoints não provocam.
- As mensagens constantes do `GestorAcessos` (`MensagemNaoCabe`, `MensagemSemAcesso`, `MensagemJaTemAcesso`, `MensagemUltimoAdministrador`) são `internal const`, e a API compara a excepção por igualdade com elas. Não se compara por texto literal. A mensagem do último Administrador segue para o cliente tal como está no `Core`; as dos 403 e do 409 de acesso repetido são textos literais da API, que podem diferir dos do `Core`. As recusas do perfil (`MensagemPerfilAdministrador`, `MensagemPerfilComAcessos`, `MensagemPerfilComConvites`) são também `internal const` e o `DELETE` de perfis traduz as três em 409. As do `GestorConvites` ainda não têm tradução HTTP (fase 7).
- A redefinição de palavra-passe por acesso (`PUT acessos/{id}/palavra-passe`) não passa pelo `GestorAcessos`, porque não altera acessos. Lê os acessos de todas as empresas do alvo e do autor sem transacção, com `IgnoreQueryFilters([FiltroEmpresa])` e `AsNoTracking()`, e usa o `Cabe` interno. Ver [API HTTP](api.md#acessos-e-redefinição).
- `AlterarUtilizadorAsync` desconta a `Versao`. Quando tira o estado activo ou a marca a um administrador da instalação, o bloqueio já subiu a `Versao` de todos os administradores activos, o alvo incluído; por isso a versão esperada do alvo é a lida mais um. Os outros administradores ficam com a versão lida desactualizada em um.
- Conta-se os outros administradores antes de comparar a versão. Quando dois se desactivam em simultâneo, o segundo recebe a recusa do último administrador, e não a da versão. Com três ou mais, recebe a da versão e repete o pedido.
- Limites conhecidos:
  - No SQL Server com READ COMMITTED por bloqueios (contentor e LocalDB), desactivar ou retirar a marca a um administrador pode esperar por escritas pendentes noutros utilizadores; não perde dados, e só um índice novo, que é uma migração, o fecha.
  - `CriarPerfilAdministradorAsync` com um utilizador que já tem acesso à empresa, ou com duas chamadas em simultâneo, responde com `DbUpdateException` dos índices únicos, fora das recusas acima; só o caminho de reparação o faz.

### Formas de entrar

- As formas de entrar de um utilizador (palavra-passe, chaves de acesso e logins externos activos) contam-se e retiram-se só pelo `GestorFormasEntrada` (`Identidade/GestorFormasEntrada.cs`), dentro da transacção do chamador, com um contexto sem alterações pendentes. A ordem é a do `GestorAcessos`: bloquear, ler, contar, gravar. Não exige empresa activa.
- `BloquearParaRetirarAsync` soma 1 à `Versao` do utilizador com um `ExecuteUpdate`, relê-o com `AsTracking` e conta. Com uma forma ou menos, recusa com `InvalidOperationException` («nunca a última»). A forma a retirar conta sempre, mesmo que o endpoint dela esteja desligado. O chamador grava a instância que o gestor devolve, não a que seguia antes.
- O `Core` não conhece o `OpcoesIdentidade` (é `internal` no `Api`): as formas activas chegam por parâmetro. Os logins externos contam só com fornecedor ligado, filtrados em memória.
- O `Api` confere a palavra-passe actual fora da transacção, e só depois bloqueia. Conferir o hash relido antes de retirar fecha a corrida entre as duas.

## Utilizador e API

- Só o `UtilizadorStore` escreve no `Utilizador` o hash da palavra-passe, o carimbo de segurança, as tentativas falhadas e o fim do bloqueio (`HashPalavraPasse`, `CarimboSeguranca`, `TentativasFalhadas`, `BloqueadoAte`). Na criação, o construtor do `Utilizador` põe o carimbo. Os setters são `internal` porque o `Api` os vê pelo `InternalsVisibleTo`; a regra é convenção, verificada pelo `revisor-pr`.
- `Activo` e `AdministradorInstalacao` alteram-se só pelo `GestorAcessos`, como os acessos.
- Um DTO de pedido tem o prefixo `Pedido` (`PedidoEntrar`, `PedidoRenovar`); uma resposta própria tem o prefixo `Resposta`. As propriedades são em português (`palavraPasse`, `tokenRenovacao`), em camelCase no JSON. A resposta dos tokens é o `AccessTokenResponse` do ASP.NET Core, em inglês, porque é o que o framework escreve.
- Cada DTO novo entra no `SiGestaoJsonContext`, com `[JsonSerializable]`.
- Os DTO ficam na raiz de `Simansoft.SiGestao.Api.Contracts`, e não em pastas por módulo, porque uma pasta obrigaria a um namespace diferente do projecto. É a excepção à regra das pastas, aceite no plano da fase 5.
- Os endpoints de autenticação são os únicos anónimos da API: `entrar`, `renovar` e `confirmar-email` têm `AllowAnonymous()` no grupo `/v1/seguranca/autenticacao`. Os restantes exigem autenticação, por omissão no grupo `/v1` (ver [API HTTP](api.md)).

### Exigências e acesso actual

- Um endpoint declara o que exige com `.ExigeEmpresa()`, `.ExigePermissao("Area.Accao")` ou `.ExigeAdministradorInstalacao()`, do namespace `Simansoft.SiGestao.Api`. Vale no endpoint e no grupo; cada uma acrescenta também `RequireAuthorization()`, por isso não se põe à mão.
- Não se repete no código do endpoint o que a exigência já confere. O middleware recusa antes de o endpoint correr: 400 sem empresa, 403 sem acesso ou sem permissão.
- Dentro do endpoint, `AcessoActual` (injectável) responde a uma regra que a exigência não cobre: `Tem("Area.Accao")` diz se o utilizador tem a permissão na empresa do pedido, e `Administrador` diz se o perfil é o Administrador. Sem `X-Empresa`, `Tem` é sempre falso.
- Num pedido HTTP só o middleware define a `EmpresaActual` e o `AcessoActual`, a partir de `X-Empresa`. O endpoint lê-os e não os define.
- Um código de permissão tem a forma `Area.Accao` (ver [Permissões](#permissões)); a exigência não confere se o código existe no catálogo.

### Documentação dos endpoints

- Cada endpoint tem, em português, `WithSummary`, `WithDescription` e uma etiqueta «Módulo — Recurso» (`WithTags`), com travessão e espaços: `Segurança — Autenticação`, `Segurança — Eu`. As rotas seguem o módulo, `/v1/seguranca/...` (ADR 0022).
- O endpoint declara só as respostas que dá por si: `Produces<T>` para o sucesso e `ProducesProblem` para os erros próprios (por exemplo, 401 em `entrar` e `renovar`, 409 em `eu/palavra-passe`).
- As respostas do pipeline não se repetem no endpoint: o transformador do OpenAPI (`DocumentacaoOpenApi`) acrescenta-as a partir dos metadados. Em qualquer pedido autenticado, 400, 401 e 403; `X-Empresa` nas operações que exigem empresa ou permissão; 400 e 415 nas operações com corpo. Só acrescenta as que o endpoint não declarou, sempre com descrição em português.
- Os DTO têm comentário XML; o `<summary>` passa para o esquema do OpenAPI.
- O teste `OpenApiTests` da Comunidade falha se uma operação não estiver documentada (ver [testes](testes.md#documentação-openapi)).

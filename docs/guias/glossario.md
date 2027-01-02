# Glossário

Regra: um conceito tem um só termo. Não se usam sinónimos no código. Os termos vêm do siGestaoV1; acrescentam-se outros à medida que os módulos nascem.

| Termo | Identificador | Definição |
|---|---|---|
| Empresa | `Empresa` | Entidade jurídica dona dos dados; é o inquilino do sistema |
| Factura | `Factura` | Documento fiscal de venda |
| Linha de factura | `LinhaFactura` | Um artigo ou serviço numa factura |
| Cliente | `Cliente` | Quem compra à empresa |
| Fornecedor | `Fornecedor` | Quem vende à empresa |
| Artigo | `Artigo` | Bem ou serviço transaccionado |
| Armazém | `Armazem` | Local físico de stock |
| Série | `Serie` | Sequência de numeração de um tipo de documento numa empresa, identificada por um código; a contagem recomeça em cada ano |
| Tipo de documento | `TipoDocumento` | Código de 1 a 5 letras que identifica a espécie de documento (por exemplo, `FT` para factura); os fiscais seguem os códigos do SAF-T |
| Contador da série | `ContadorSerie` | Último número e última data de uma série num ano |
| Numerador | `Numerador` | Serviço que atribui a um documento o número seguinte da sua série |
| Número do documento | `NumeroDocumento` | Identificação completa de um documento numerado: tipo, código da série, ano e número (por exemplo, `FT A2026/15`) |
| Fuso | `Fuso` | Fuso horário de uma empresa, pelo identificador IANA (por exemplo, `Africa/Maputo`); decide o dia local |
| NUIT | `Nuit` | Número Único de Identificação Tributária: o número fiscal em Moçambique, com 9 algarismos |
| Número fiscal | `NumeroFiscal` | Identificador tributário de uma entidade no seu país; em Moçambique é o NUIT |
| País | `Pais` | País de uma entidade, pelo código ISO 3166-1 alfa-2 (por exemplo, `MZ`) |
| Consumidor final | — | Cliente sem número fiscal identificado; em Moçambique usa o NUIT `000000000` |
| Empresa actual | `EmpresaActual` | Empresa em nome da qual corre o pedido; delimita os dados visíveis e onde se grava |
| Acesso actual | `AcessoActual` | Acesso do utilizador à empresa actual: se o perfil é o Administrador e as permissões que tem nela; o middleware do pedido define-o a partir de `X-Empresa` |
| Entidade | `Entidade` | Registo com identificador próprio (`Id`) e `Versao` |
| Entidade de empresa | `EntidadeDeEmpresa` | Entidade que pertence a uma só empresa e só é visível nela |
| Referência de empresa | `ReferenciaDeEmpresa` | Ligação de uma entidade de empresa a outra da mesma empresa; a base de dados garante-a, porque a chave estrangeira inclui o `EmpresaId` |
| Versão | `Versao` | Número que sobe em cada alteração gravada de uma entidade e detecta alterações em simultâneo |
| Texto livre | `TextoLivre` | Texto sem tamanho máximo, que não é chave, não entra em índice e não é pesquisado |
| Distro | — | Produto instalável que compõe a base com módulos próprios (por exemplo, a Comunidade e o siGestão Pro) |
| Comunidade | `Comunidade` | Distro de referência da base, usada no CI e em demonstrações |
| Semente | `Semente` | Valor que torna reproduzíveis os dados fictícios gerados |
| Cenário | `Cenario` | Conjunto de dados fictícios com nome e reproduzível, usado nos testes automáticos e nas demonstrações; dá as empresas e, opcionalmente, as séries, os utilizadores, os perfis, os acessos e os convites de cada uma; nesta fase há o `Demonstracao` |
| Semeador | `Semeador` | Serviço que grava um cenário numa base sem empresas nem utilizadores, numa só transacção serializável; recusa uma base que já tenha empresas ou utilizadores; as palavras-passe chegam-lhe como função de hash, nunca em claro |
| Utilizador | `Utilizador` | Pessoa que entra no siGestão; é global e chega às empresas por acessos. Substitui a «Conta» do V1 |
| Perfil | `Perfil` | Conjunto de permissões definido numa empresa; o perfil Administrador tem todas. Substitui o «Grupo de contas» do V1 |
| Acesso | `Acesso` | Ligação de um utilizador a uma empresa, com um perfil |
| Gestor de acessos | `GestorAcessos` | Classe do `Core` que cria o perfil Administrador de uma empresa, dá, muda e retira acessos sem escalada de privilégios e protege os últimos administradores |
| Permissão | `Permissao` | Acção que um perfil autoriza, com código `Area.Accao` declarado por um módulo (por exemplo, `Empresa.Alterar`) |
| Catálogo de permissões | `CatalogoPermissoes` | Conjunto das permissões da base e das que os módulos de uma distro declaram |
| Administrador da instalação | `AdministradorInstalacao` | Utilizador que cria empresas e utilizadores e redefine palavras-passe; a marca não dá acesso directo aos dados das empresas, mas a redefinição permite-lhe chegar a qualquer conta, para recuperação |
| Carimbo de segurança | `CarimboSeguranca` | Valor que muda quando mudam as credenciais ou o estado de um utilizador e invalida as sessões abertas |
| Convite | `Convite` | Pedido para alguém sem conta entrar numa empresa com um perfil; aceita-se pelo link enviado por email e expira em 7 dias |
| Gestor de convites | `GestorConvites` | Classe do `Core` que convida, cancela, reenvia e aceita convites, dentro da transacção do chamador e com o mesmo bloqueio do `GestorAcessos`; a conta já confirmada recebe o acesso logo |
| Email confirmado | `EmailConfirmado` | Email cuja posse o utilizador provou ao abrir um link enviado para ele; só esses recebem a recuperação da palavra-passe |
| Token de confirmação de email | `FornecedorTokenConfirmacaoEmail` | Token do Identity que prova a posse do email; vai no link de `eu/email/confirmar`, vale 24 horas e deixa de valer quando muda o carimbo de segurança (o link usado uma vez responde 400 à segunda) |
| Token de recuperação | `FornecedorTokenRecuperacao` | Token do Identity da redefinição da palavra-passe por email; vale 1 hora. Vai no link de `recuperar` e é usado por `redefinir`; não confirma email nem serve para outra finalidade |
| Aviso de segurança | — | Email que avisa a conta de uma mudança na sua forma de entrar: a palavra-passe, feita por ela, pela administração ou pelo link de recuperação (`palavra-passe-mudada`, `palavra-passe-redefinida`, `palavra-passe-definida`, numa conta que não tinha palavra-passe, ou `palavra-passe-retirada`), ou uma chave de acesso registada ou removida (`chave-acesso-registada`, `chave-acesso-removida`), ou um login externo associado ou removido (`forma-entrada-associada`, `forma-entrada-removida`). Só vai para email confirmado e nunca traz link, token nem o nome de uma chave de acesso; os de login externo trazem o nome do fornecedor, um dos quatro nomes fixos (Microsoft, Google, Apple ou Facebook) |
| Envio disponível | `IEnviadorEmail` | Instalação com um enviador de email registado (o SMTP da base ou o da distro); sem ele, os endpoints com `ExigeEnvioEmail` respondem 503 |
| Registo público | `AutoRegisto` | Criação de conta e empresa pelo próprio, em dois passos, quando a instalação o permite |
| Chave de acesso | `ChaveAcesso` | Passkey: credencial guardada num dispositivo do utilizador, que entra sem palavra-passe, com biometria ou PIN |
| Login externo | `LoginExterno` | Ligação de um utilizador a uma conta num fornecedor externo (Microsoft, Google, Apple, Facebook), com que pode entrar |
| Facebook clássico | — | Login com o Facebook que valida o token no Graph (`debug_token` e `/me`), com o `AppId` e o `AppSecret` da aplicação; nunca associa sozinho nem regista, porque não garante o email |
| Limited Login | — | Login do Facebook pensado para iOS, cujo ID token (JWT) se valida por OIDC, com nonce, e dá o mesmo login «Facebook» que o clássico, porque o `sub` é tratado como o `id` do clássico (decisão do responsável; ver [criar uma distro](criar-uma-distro.md#facebook-limited-login-ios)) |
| Associação automática | — | Entrada com um fornecedor externo que, sem login associado, liga o login a uma conta com o email confirmado quando o fornecedor garante o email (regra P6); avisa a conta com `forma-entrada-associada`. Não se aplica a um login removido, que só volta pela associação manual |
| Registo com um fornecedor | `DadosRegistoExterno` | Registo de quem não tem conta e entra com um fornecedor externo que garante o email: a entrada responde 202 com um token de 24 horas, e a conclusão cria a conta confirmada, sem palavra-passe, com o login desse fornecedor |
| Forma de entrar | `FormaEntrada` | Palavra-passe, chave de acesso ou login externo de um utilizador; uma conta tem sempre pelo menos uma |
| Gestor de formas de entrar | `GestorFormasEntrada` | Classe do `Core` que conta as formas de entrar de um utilizador e recusa retirar a última; corre na transacção do chamador, com o bloqueio do utilizador |
| Momento de entrada | `momento_entrada` | Afirmação dos tokens com o instante, em segundos Unix UTC, da última emissão de tokens que não é uma renovação; a renovação, a definição e a retirada da palavra-passe copiam-na e não a refrescam |
| Sessão recente | — | Entrada feita há 10 minutos ou menos, medida pelo `momento_entrada`. É o que se exige para retirar a palavra-passe e para a definir numa conta sem ela; sem ela, 403 «Entre de novo para continuar.» |
| Registo de auditoria | `RegistoAuditoria` | Linha que diz quem criou, alterou ou apagou uma entidade, ou que evento de segurança aconteceu, quando e de onde; nunca se altera nem se apaga |
| Autor | `AutorId` | Utilizador que fez a acção registada na auditoria; falta nas acções anónimas e do sistema |
| Utilizador afectado | `AfectadoId` | Utilizador cuja conta a acção registada na auditoria toca |
| Origem | `Origem` | De onde veio a acção registada na auditoria: `Api`, `Comando` ou `Sistema` |
| Correlação | `Correlacao` | Identificador comum aos registos de auditoria do mesmo pedido HTTP ou comando |
| Evento de auditoria | `GestorAuditoria` | Registo de auditoria que não é de uma entidade, com um código `Area.Evento` (por exemplo, `Seguranca.PalavraPasseRedefinida`), que um serviço regista na mesma gravação da alteração a que pertence; nunca leva segredos |
| Palavra-passe temporária | `MudarPalavraPasse` | Palavra-passe definida por outra pessoa, que o utilizador tem de mudar antes de usar o sistema |
| Token de acesso | — | Token bearer que a entrada devolve e que um pedido usa para se identificar; vale 1 hora |
| Token de renovação | `TokenRenovacao` | Token que a entrada devolve com o de acesso; troca-se por tokens novos durante 14 dias, sem pedir a palavra-passe |
| Bloqueio da conta | `BloqueadoAte` | Suspensão da entrada de um utilizador por 15 minutos, depois de cinco falhas seguidas com a palavra-passe errada |
| Limite de pedidos | `LimitesPedidos` | Limites dos pedidos: políticas por IP em janela fixa (`publico`, `autenticacao` e `metodos`, cada uma com o seu contador) e contadores em janela deslizante (falhas de entrada por IP, envios por email, registos de chaves de acesso por utilizador); respondem 429 com `Retry-After`; em memória e por instância |
| Limite do corpo | `LimiteCorpo` | Tamanho máximo de 65 536 bytes do corpo nos endpoints anónimos com corpo de `autenticacao`, `registo` e `convites/aceitar`; acima disso, 413 em `ProblemDetails`. Aplica-se pelo servidor (Kestrel) |
| Chave IP | `ChaveIp` | IP do pedido que conta para um limite: o endereço em IPv4 e o prefixo /64 em IPv6 |
| Falha de entrada | — | Entrada com email ou palavra-passe errados; conta para o limite de 20 falhas por hora e IP |
| Proxy confiável | `ProxiesConfiaveis` | Endereço de um proxy cujo `X-Forwarded-For` a Comunidade aceita; sem proxies, o cabeçalho ignora-se |
| Filtro de CAPTCHA | `IFiltroCaptcha` | Ponto de extensão onde a distro regista a verificação CAPTCHA; `entrar` e `recuperar` passam por ele antes do corpo |
| Token de registo | `RegistoEndpoints.PropositoToken` | Token protegido pela Data Protection, com o propósito `Simansoft.SiGestao.Registo`, que vai no link do registo público; vale 24 horas, leva o email como foi escrito e não confirma email nem serve para outra finalidade. `registo/concluir` troca-o pela conta, a empresa e o acesso |
| Token do convite | `ConvitesEndpoints.PropositoToken` | Token protegido pela Data Protection, com o propósito `Simansoft.SiGestao.Convite`, que vai no link do convite; leva o `Id` do convite, vale até à sua `ExpiraEm` e não leva o email |
| Convidante | `ConvidadoPorId` | Utilizador que enviou o convite; a aceitação só dá o acesso se ele ainda tiver acesso à empresa e o perfil do convite couber nas suas permissões (#106) |
| Aviso de acesso recebido | — | Email `acesso-recebido` que diz a uma conta com o email confirmado que passou a ter acesso a uma empresa, com um perfil; sai com `POST convites` e `POST acessos`, sem link, e passa pelo limite do email da empresa |

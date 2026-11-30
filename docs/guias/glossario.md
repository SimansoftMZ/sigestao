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
| Série | `Serie` | Sequência de numeração de um tipo de documento |
| NUIT | `Nuit` | Número Único de Identificação Tributária: o número fiscal em Moçambique, com 9 algarismos |
| Número fiscal | `NumeroFiscal` | Identificador tributário de uma entidade no seu país; em Moçambique é o NUIT |
| País | `Pais` | País de uma entidade, pelo código ISO 3166-1 alfa-2 (por exemplo, `MZ`) |
| Consumidor final | — | Cliente sem número fiscal identificado; em Moçambique usa o NUIT `000000000` |
| Empresa actual | `EmpresaActual` | Empresa em nome da qual corre o pedido; delimita os dados visíveis e onde se grava |
| Entidade | `Entidade` | Registo com identificador próprio (`Id`) e `Versao` |
| Entidade de empresa | `EntidadeDeEmpresa` | Entidade que pertence a uma só empresa e só é visível nela |
| Versão | `Versao` | Número que sobe em cada alteração gravada de uma entidade e detecta alterações em simultâneo |
| Texto livre | `TextoLivre` | Texto sem tamanho máximo, que não é chave, não entra em índice e não é pesquisado |
| Distro | — | Produto instalável que compõe a base com módulos próprios (por exemplo, a Comunidade e o siGestão Pro) |
| Comunidade | `Comunidade` | Distro de referência da base, usada no CI e em demonstrações |
| Semente | `Semente` | Valor que torna reproduzíveis os dados fictícios gerados |
| Cenário | `Cenario` | Conjunto de dados fictícios com nome e reproduzível, usado nos testes automáticos e nas demonstrações |

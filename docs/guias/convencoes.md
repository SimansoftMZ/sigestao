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

- Dentro de cada projecto, os ficheiros agrupam-se em pastas por conceito. No `Core`: `Dados/` (tipos base e acesso a dados), `Empresas/` e, com os sub-projectos seguintes, `Numeracao/`, `Identidade/` e `Auditoria/`.
- O nome da pasta é o termo do glossário, sem acentos, no plural quando agrupa entidades (`Empresas`).
- Na raiz do projecto ficam só os tipos que não pertencem a nenhum conceito, como o `InformacaoProduto`.
- O namespace é igual ao caminho: `src/Simansoft.SiGestao.Core/Empresas/Empresa.cs` está em `Simansoft.SiGestao.Core.Empresas`. O build falha se não for (IDE0130, com `dotnet_style_namespace_match_folder = true:warning` no `.editorconfig`).
- Os projectos de testes espelham as pastas do projecto que testam: `tests/Simansoft.SiGestao.Core.Tests/Empresas/EmpresaTests.cs`, em `Simansoft.SiGestao.Core.Tests.Empresas`.

## Texto

- Toda a `string` tem `HasMaxLength` (ADR 0004). A excepção é o texto livre: `.TextoLivre()`, de `Simansoft.SiGestao.Core.Dados`, marca uma `string` sem tamanho máximo.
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

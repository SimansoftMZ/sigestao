# ADR 0019 — Identidade e acessos

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

Até aqui, a empresa activa define-se em código (ADR `0015-isolamento-entre-empresas.md`), e ficou por decidir quem pode criar, alterar e apagar uma `Empresa`. O siGestão precisa de utilizadores, de autenticação e de permissões por empresa, sem depender de serviços externos numa instalação local. No V1, as contas eram globais e ligavam-se às instituições, com grupos de contas e acessos por grupo. As bibliotecas têm de ser compatíveis com AOT (ADR `0003-aot.md`) e o modelo segue os ADR `0004-sgbd.md` e `0014-composicao-do-modelo-de-dados.md`.

## Decisão

- **Identity com store próprio.** Usa-se o ASP.NET Core Identity (hash da palavra-passe, bloqueio, carimbo de segurança, `SignInManager`) sobre uma entidade `Utilizador` nossa, que é uma `Entidade`, através de um `UtilizadorStore` no projecto `Simansoft.SiGestao.Api`. Não se herda o `IdentityDbContext`, não se usam as tabelas `AspNet*` nem o pacote `Microsoft.AspNetCore.Identity.EntityFrameworkCore`. O `Core` não depende do Identity.
- **Utilizador global.** O utilizador não pertence a nenhuma empresa. Um `Acesso` liga-o a uma empresa com um `Perfil`; há no máximo um acesso por utilizador e empresa. Os termos Utilizador, Perfil e Acesso substituem «Conta» e «Grupo de contas» do V1.
- **Empresa do pedido.** O cliente indica-a no cabeçalho `X-Empresa`. Em cada pedido autenticado, o servidor lê o utilizador (activo e carimbo de segurança) e, havendo cabeçalho, o acesso com o perfil e as permissões, ignorando o filtro «Empresa» com `AsNoTracking`. Com acesso, define a `EmpresaActual` uma vez; sem acesso, responde 403 sem dizer se a empresa existe.
- **Permissões.** Cada módulo declara as suas em código (`Area.Accao`) e regista-as num `CatalogoPermissoes`. Cada empresa tem perfis editáveis com permissões do catálogo. O perfil Administrador nasce com a empresa, tem todas as permissões, incluindo as de módulos futuros, e não se altera nem se apaga. Cada empresa tem sempre pelo menos um acesso com o perfil Administrador; a operação que o retira bloqueia antes a linha do perfil com um `ExecuteUpdate`.
- **Sem escalada de privilégios.** Ninguém concede o que não tem: criar, alterar ou apagar um perfil, e dar, mudar ou retirar um acesso, só tocam em perfis cujas permissões o autor tem na mesma empresa. Só um Administrador dá, muda ou retira o perfil Administrador. Por isso, `Perfis.Gerir` e `Acessos.Gerir` não equivalem a Administrador.
- **Administrador da instalação.** Marca no utilizador. Cria empresas e utilizadores e redefine qualquer palavra-passe. A marca não dá acesso directo aos dados de nenhuma empresa, mas a redefinição permite-lhe chegar a qualquer conta, incluindo a do Administrador de uma empresa: é, de propósito, o caminho de recuperação de uma empresa sem Administrador com acesso. O primeiro cria-se com o comando `criar-administrador` da distro, que lê a palavra-passe da entrada padrão. Há sempre pelo menos um activo.
- **Escrita na `Empresa`.** Uma empresa nova grava-se sem empresa activa e, pela API, só o administrador da instalação a cria. Uma empresa alterada só se grava com ela própria activa, e só mudam o `Nome` e o `Fuso`. Nenhuma empresa se apaga. Fecha a pendência do ADR 0015.
- **Tokens.** Tokens bearer do ASP.NET Core, opacos e protegidos pela Data Protection: acesso de 1 hora, renovação de 14 dias. O host decide onde guarda as chaves. Todas as formas de entrar terminam no `SignInManager`, que emite os tokens.
- **Palavra-passe.** Pelo menos 12 caracteres, sem regras de composição. 5 falhas seguidas bloqueiam a conta durante 15 minutos. É opcional no modelo. Quando outra pessoa a define, é temporária: o utilizador só pode ver os seus dados e mudá-la.
- **Redefinição.** A permissão `Utilizadores.RedefinirPalavraPasse` só permite redefinir quem tem acesso apenas a empresas onde o autor tem o perfil Administrador ou essa permissão, e onde o perfil do utilizador só tem permissões que o autor também tem. Só um Administrador redefine a palavra-passe de um Administrador, e ninguém, além do administrador da instalação, redefine a de um administrador da instalação.
- **Revogação.** Desactivar um utilizador ou mudar-lhe as credenciais muda o carimbo de segurança, e o pedido seguinte responde 401.
- **Divisão.** O auto-registo (registo público por configuração, convites, recuperação por email, limites por IP) é o sub-projecto 3b. As passkeys e os fornecedores externos (Microsoft/Entra, Google, Apple, Facebook) são o 3c: o store implementa então `IUserPasskeyStore` e `IUserLoginStore`, um utilizador pode ter vários fornecedores, e um login externo associa-se sozinho ao utilizador com o mesmo email só quando o fornecedor garante o email (`email_verified` no Google e na Apple, `xms_edov` no Entra).

## Alternativas consideradas

- **Fornecedor de identidade externo (OIDC) como única forma de entrar:** rejeitada; cada instalação precisaria de um fornecedor configurado. Fica como extensão no 3c.
- **Autenticação própria só com o `PasswordHasher`:** rejeitada; o bloqueio, os carimbos e a renovação ficariam por nossa conta, em código sensível.
- **Identity com o `IdentityDbContext` e as tabelas `AspNet*`:** rejeitada; obrigaria a mudar a classe base do `SiGestaoDbContext` (ADR 0014) e traz `DateTimeOffset` e chaves que não seguem o ADR 0004.
- **`MapIdentityApi`:** rejeitado; abre um registo público que só deve existir por configuração (3b).
- **Um utilizador por empresa:** rejeitada; quem trabalha em várias empresas teria várias contas.
- **Empresa na rota ou no token:** rejeitadas; a rota obriga a um prefixo em todas as rotas dos módulos, e o token obriga a pedir outro para mudar de empresa e atrasa a revogação.
- **Perfis fixos em código, ou só dois papéis:** rejeitadas; um cliente que precise de um perfil à medida obrigaria a mudar o código.
- **Qualquer Administrador de empresa redefine palavras-passe:** rejeitada; tomaria a conta de quem também trabalha noutras empresas.
- **`Perfis.Gerir`, `Acessos.Gerir` e `Utilizadores.RedefinirPalavraPasse` sem limite de perfil:** rejeitada; quem as tivesse podia dar a si próprio o perfil Administrador, ou entrar na conta de um Administrador, e as três equivaleriam a Administrador.
- **Associar logins externos sempre que o email coincida:** rejeitada; quem controle uma conta num fornecedor que não verifica emails entraria na conta de outro utilizador (falha conhecida por «nOAuth», no Entra).

## Consequências

- Cada pedido autenticado faz até duas leituras à base, por chave primária ou índice único.
- As chaves da Data Protection têm de persistir e, com várias instâncias, de ser partilhadas; se se perderem, todos voltam a entrar.
- Um atacante pode bloquear uma conta durante 15 minutos com falhas; os limites por IP chegam no 3b.
- Os tokens exigem HTTPS em produção.
- Uma mudança nos interfaces de store do Identity obriga a rever o `UtilizadorStore` em cada actualização do .NET.
- O administrador da instalação pode chegar aos dados de qualquer empresa redefinindo uma palavra-passe. O dono da conta dá por isso, porque as suas sessões terminam, e a Auditoria (sub-projecto 4) tem de registar cada redefinição. Limitar este poder fica para quando houver recuperação por email (3b).

## Evidência

Descrita na secção 15 de `docs/especificacoes/2026-11-30-identidade-design.md`: provas de 2026-11-30 (.NET 11.0.0) em que o Identity, o `PasswordHasher`, os tokens bearer e o JWT Bearer não dão avisos de AOT numa biblioteca; a presença no Identity do .NET 11 dos interfaces de passkeys e de logins externos; e o modelo de contas, grupos e acessos do V1.

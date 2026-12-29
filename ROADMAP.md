# Roadmap

Cada fase tem especificação e plano próprios.

0. **Fundação** — concluída em 2026-11-30.
1. **Plataforma**, em quatro sub-projectos, cada um com especificação e plano próprios ([divisão](docs/especificacoes/2026-11-30-plataforma-design.md)):
   1. Dados e distro: multi-empresa, distro Comunidade, matriz de SGBD no CI, kit de dados fictícios — concluído em 2026-12-03 ([plano](docs/planos/2026-12-01-dados-distro.md)).
   2. Numeração de documentos ([especificação](docs/especificacoes/2026-11-30-numeracao-design.md)) — concluído em 2026-12-07 ([plano](docs/planos/2026-12-03-numeracao.md)).
   3. Identidade e acessos ([especificação](docs/especificacoes/2026-11-30-identidade-design.md)) — concluído em 2026-12-16 ([plano](docs/planos/2026-12-10-identidade.md)). Seguem-se dois sub-projectos com especificação própria:
      - 3b. Auto-registo: registo público por configuração, convites, recuperação da palavra-passe por email e limites por IP ([especificação](docs/especificacoes/2026-11-30-auto-registo-design.md)) — concluído em 2026-12-18 ([plano](docs/planos/2026-12-16-auto-registo.md)).
      - 3c. Passkeys e fornecedores externos (Microsoft/Entra, Google, Apple, Facebook) ([especificação](docs/especificacoes/2026-11-30-passkeys-externos-design.md)) — concluído em 2026-12-21 ([plano](docs/planos/2026-12-18-passkeys-externos.md)).
   4. Auditoria: alterações a todas as entidades e eventos de segurança ([especificação](docs/especificacoes/2026-12-01-auditoria-design.md)).
2. **Primeiro módulo vertical:** vendas e facturação mínimas, para validar a arquitectura de ponta a ponta.
3. **Interface:** especificação e primeira aplicação cliente.
4. **Módulos seguintes.**

Subida para .NET 12 LTS quando for lançado.

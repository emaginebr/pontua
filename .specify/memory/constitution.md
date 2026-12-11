<!--
Sync Impact Report
==================
Version change: 1.3.0 → 1.4.0
Bump rationale: MINOR — feature 008-pagamento-padrao-skill: a tabela de variáveis ganha
`Security__SecretEncryptionKey` (cartão salvo) e perde `Asaas__RedirectAfterPayment` (fim do
redirecionamento); `Payment__Provider=asaas` sem `Asaas__ApiKey` passa a significar pagamento desligado
em vez de impedir a subida; regra nova de neutralidade da instituição de pagamento nas superfícies
públicas (Princípio VI). Templates e artefatos: ✅ .env.example, docker-compose.yml; pipeline e
manifestos k8s pelo devops-engineer.

Histórico anterior:
Version change: 1.2.2 → 1.3.0
Bump rationale: MINOR — Princípio VI amplia os endpoints anônimos permitidos para a recuperação de
senha (`password/forgot`, `password/reset`) e a tabela de variáveis ganha `Email__Provider` e
`MailerSend__*` (feature 007-emails-cadastro-assistente).
Templates e artefatos: ✅ .env.example, docker-compose.yml, manifestos k8s e deploy-prod.yml.

Histórico anterior:
Version change: 1.2.1 → 1.2.2
Bump rationale: PATCH — a tabela de variáveis de ambiente do backend ganha `Payment__Provider` e
`Asaas__*` (feature 005-pagamento-asaas, pagamento real pelo Asaas, sandbox primeiro);
`Payment__SimulatedResult` passa a valer só para dev/testes. Nenhum princípio muda.
Templates e artefatos: ✅ .env.example, docker-compose.yml e manifestos k8s; templates sem impacto.

Histórico anterior:
Version change: 1.2.0 → 1.2.1
Bump rationale: PATCH — a tabela de variáveis de ambiente do backend ganha
`Payment__SimulatedResult` (opcional), introduzida pela feature 004-planos-assinatura
(pagamento simulado). Nenhum princípio muda.
Templates e artefatos: ✅ .env.example e docker-compose.yml atualizados; templates sem impacto.

Histórico anterior:
Version change: 1.1.0 → 1.2.0
Bump rationale: MINOR — o Princípio II deixa de proibir Docker localmente: Docker passa a ser
permitido exclusivamente via WSL2 (skill `wsl-docker`) para o ambiente de homologação local.
A seção de variáveis de ambiente ganha a matriz de ambientes (dev, homolog, prod).

Princípios modificados:
  - II. Stack Tecnológica Fixa — regra "NÃO executar docker" → "docker/docker compose SOMENTE via
    WSL2, seguindo a skill `wsl-docker`".

Seções adicionadas:
  - "Ambientes" (Development local, Docker/homologação via WSL, Production em Kubernetes).

Seções removidas: nenhuma

Templates e artefatos:
  - ✅ CLAUDE.md — regra de Docker atualizada.
  - ✅ specs/001-pontua-backend-core/quickstart.md — pré-requisitos atualizados.
  - ✅ .specify/templates/*.md — sem referência a Docker; nada a alterar.

Follow-up TODOs:
  - TODO(K8S): manifests/pipeline de produção para o cluster Kubernetes ainda não definidos.
-->

# Pontua Constitution

Padrões obrigatórios de stack tecnológica, convenções de código e arquitetura que devem ser
seguidos por todos os contribuidores do projeto Pontua.

## Core Principles

### I. Skills de Arquitetura Obrigatórias

Para implementação de novas entidades e funcionalidades, as seguintes skills **DEVEM** ser
utilizadas:

| Skill | Quando usar | Invocação |
|---|---|---|
| **dotnet-architecture** | Criar/modificar entidades, services, repositories, DTOs, migrations, DI no backend | `/dotnet-architecture` |
| **react-architecture** | Criar Types, Service, Context, Hook e registrar Provider no frontend | `/react-architecture` |

Estas skills cobrem em detalhe:

- Estrutura de projetos e fluxo de dependência (Clean Architecture backend).
- Regras de repositórios genéricos, mapeamento manual, DI centralizado.
- Configuração de DbContext, Fluent API e migrações via `dotnet ef`.
- Padrões de arquivos frontend (Types, Services, Contexts, Hooks).
- Provider chain e registro de novos providers.
- Tratamento de erros no frontend (`handleError`, `clearError`, loading state).
- Nomeação de DTOs (`Info`, `InsertInfo`, `Result`) e chaves em português
  (`sucesso`, `mensagem`, `erros`).

Esses padrões **NÃO DEVEM** ser reimplementados manualmente — siga as skills.

**Racional**: garante uniformidade estrutural entre entidades e evita divergência de padrões.

### II. Stack Tecnológica Fixa

**Backend**

| Tecnologia | Versão | Finalidade |
|---|---|---|
| .NET | 8.0 | Runtime e framework principal |
| Entity Framework Core | 9.x | ORM e migrações |
| PostgreSQL | Latest | Banco de dados relacional |
| Swashbuckle | 8.x | Swagger / OpenAPI |

**Frontend**

| Tecnologia | Versão | Finalidade |
|---|---|---|
| React | 18.x | Framework UI |
| TypeScript | 5.x | Tipagem estática |
| React Router | 6.x | Roteamento SPA |
| Vite | 6.x | Build toolchain |
| Tailwind CSS | 4.x | Estilização utility-first (layout, grid e componentes) |
| i18next | 25.x | Internacionalização |
| Axios | 1.x | HTTP client (legado) |
| Fetch API | Nativo | HTTP client (novos serviços) |

**Regras de Stack**

- Vite é o bundler obrigatório — **NÃO** usar CRA, Webpack manual ou outros bundlers.
- Tailwind CSS é o framework de estilização obrigatório — **NÃO** usar Bootstrap,
  React-Bootstrap, Material UI ou outros frameworks CSS de componentes.
- EF Core é o único ORM permitido — **NÃO** introduzir ORMs alternativos (Dapper, etc.).
- Context API é o padrão de estado — **NÃO** adicionar Redux, Zustand, MobX ou similares.
- Comandos `docker` e `docker compose` **SOMENTE** via WSL2 (`wsl --cd <dir> -e docker ...`),
  seguindo a skill `wsl-docker` — não há Docker Desktop nem `docker` no Windows.
- Novos serviços HTTP no frontend **DEVEM** usar Fetch API; Axios é restrito a código legado.

**Racional**: uma stack fechada reduz custo de manutenção e mantém as skills aplicáveis.

### III. Case Sensitivity de Diretórios (Inviolável)

| Diretório | Casing | Motivo |
|---|---|---|
| `Contexts/` | Uppercase C | Compatibilidade Docker/Linux |
| `Services/` | Uppercase S | Compatibilidade Docker/Linux |
| `hooks/` | Lowercase h | Convenção React |
| `types/` | Lowercase t | Convenção TypeScript |

Todos os imports **DEVEM** corresponder exatamente ao casing no disco.

**Racional**: builds em Linux/containers falham com imports de casing divergente, mesmo que
funcionem no Windows.

### IV. Convenções de Código

**Backend (.NET)**

| Elemento | Convenção | Exemplo |
|---|---|---|
| Namespaces | PascalCase, file-scoped | `namespace Pontua.Domain.Services;` |
| Classes / Interfaces | PascalCase | `CampaignService`, `ICampaignRepository` |
| Métodos | PascalCase | `GetById()`, `MapToDto()` |
| Propriedades | PascalCase | `CampaignId`, `CreatedAt` |
| Campos privados | _camelCase | `_repository`, `_context` |
| Constantes | UPPER_CASE | `BUCKET_NAME` |

**Frontend (TypeScript/React)**

| Elemento | Convenção | Exemplo |
|---|---|---|
| Componentes | PascalCase | `LoginPage`, `CampaignCard` |
| Interfaces | PascalCase | `CampaignContextType` |
| Variáveis / Funções | camelCase | `getHeaders`, `loadCampaigns` |
| Constantes | UPPER_CASE | `AUTH_STORAGE_KEY` |
| Tipos | `interface` (não `type`) | `interface CampaignInfo {}` |
| Funções | Arrow functions | `const fn = () => {}` |
| Variáveis | `const` por padrão | `const campaigns = []` |

**JSON Property Names**

- Backend: `[JsonPropertyName("camelCase")]` **DEVE** estar em todas as propriedades de DTOs.
- Frontend: acesso direto via camelCase nos tipos TypeScript.

### V. Convenções de Banco de Dados (PostgreSQL)

| Elemento | Convenção | Exemplo |
|---|---|---|
| Tabelas | snake_case plural | `campaigns`, `campaign_entries` |
| Colunas | snake_case | `campaign_id`, `created_at` |
| Primary Keys | `{entidade}_id`, bigint identity | `campaign_id bigint PK` |
| Constraint PK | `{tabela}_pkey` | `campaigns_pkey` |
| Foreign Keys | `fk_{pai}_{filho}` | `fk_campaign_entry` |
| Delete behavior | `ClientSetNull` | Nunca Cascade |
| Timestamps | `timestamp without time zone` | Sem timezone |
| Strings | `varchar` com MaxLength | `varchar(260)` |
| Booleans | `boolean` com default | `DEFAULT true` |
| Status/Enums | `integer` | `DEFAULT 1` |

Configuração de DbContext, Fluent API e comandos de migração são detalhados na skill
`dotnet-architecture`.

**Racional**: `ClientSetNull` evita exclusões em cascata acidentais; snake_case é idiomático
no PostgreSQL.

### VI. Autenticação e Segurança

| Aspecto | Padrão |
|---|---|
| Esquema | JWT Bearer (HMAC-SHA256) |
| Header | `Authorization: Bearer {token}` |
| Emissão | `POST /api/auth/login` (email e senha) e `POST /api/auth/google` (ID token do Google validado no backend) |
| Handler | `JwtBearer` do ASP.NET Core, configurado no DI (`Pontua.Application`) |
| Storage (frontend) | localStorage key `"pontua:auth"` (token, expiração e dados do usuário) |
| Proteção de rotas | Atributo `[Authorize]` nos controllers; rotas internas do frontend protegidas |

- Tokens **NUNCA** são armazenados em cookies — usar localStorage com a chave `pontua:auth`.
- O segredo de assinatura (`Jwt__Secret`) **DEVE** ter pelo menos 32 bytes e vir de variável de
  ambiente; a API **NÃO DEVE** iniciar sem ele.
- Senhas **DEVEM** ser guardadas apenas como hash (`PasswordHasher`); hashes **NUNCA** saem em DTOs.
- O frontend **DEVE** descartar o token expirado ou rejeitado (401) e voltar para a tela de
  entrada.
- Connection strings e secrets **NUNCA** são expostos no frontend.
- Controllers com dados sensíveis **DEVEM** ter `[Authorize]`; apenas cadastro, login e a
  recuperação de senha (`POST /api/auth/password/forgot` e `POST /api/auth/password/reset`) são
  anônimos, e esses endpoints **DEVEM** ter limite de requisições e resposta que não revele se a
  conta existe.
- CORS `AllowAnyOrigin` é permitido **apenas** em Development.
- O nome da instituição de pagamento **NÃO DEVE** aparecer em telas, e-mails, mensagens de erro, rotas
  públicas, respostas da API, nomes de secrets, colunas do banco nem no bundle do frontend; ele fica
  restrito à camada de integração do servidor e à sua configuração. Dados de cartão **NUNCA** são
  gravados, logados ou devolvidos; do cartão só se guardam bandeira, final e, com consentimento, o
  token cifrado.

**Racional**: JWT dispensa sessão no servidor, permite o login Google sem guardar senha e
expira sozinho; a chave própria evita colisão com dados de outros apps no mesmo domínio.

### VII. Tratamento de Erros no Backend

Controllers **DEVEM** capturar exceções e retornar status 500 com a mensagem:

```csharp
try { /* lógica */ }
catch (Exception ex) { return StatusCode(500, ex.Message); }
```

Tratamento de erros no frontend (`handleError`, `clearError`, loading state) é coberto pela
skill `react-architecture`.

### VIII. Agentes Especializados Obrigatórios

O desenvolvimento **DEVE** ser executado pelos agentes especializados da área correspondente
(definidos em `.claude/agents/`):

| Agente | Papel | Responsável por |
|---|---|---|
| **react-developer** | Desenvolvedor frontend | Todo código React/TypeScript em `frontend/`: tipos, services, contexts, hooks, páginas, componentes, i18n, testes de frontend |
| **dotnet-developer** | Desenvolvedor backend | Todo código .NET em `backend/`: entidades, services, repositórios, migrations, controllers, DI, testes de backend |
| **ux-designer** | Designer de layout | Layout e aparência do frontend: direção visual, design tokens (cores, tipografia, espaçamento), mockups, especificação de componentes, logotipos e ícones |

- A sessão principal (agente orquestrador) **NÃO DEVE** editar arquivos em `backend/` ou
  `frontend/` nem produzir layout/aparência diretamente: toda alteração **DEVE** ser delegada
  ao agente da área (`dotnet-developer` para o backend, `react-developer` para
  o frontend, `ux-designer` para layout e aparência). A sessão principal pode ler código,
  planejar, revisar e editar artefatos de especificação (`specs/`, `.specify/`, `CLAUDE.md`).
- Cada tarefa de implementação **DEVE** ser atribuída a exatamente um desses agentes, conforme
  a área do código ou artefato que ela produz.
- Funcionalidades com interface nova **DEVEM** passar primeiro pelo `ux-designer` (tokens,
  layout e especificação de componentes) antes da implementação pelo
  `react-developer`.
- O `ux-designer` **NÃO** escreve código `.tsx`; o `react-developer` **NÃO** altera
  código .NET; o `dotnet-developer` **NÃO** altera código de frontend.
- Mudanças que atravessam frontend e backend (ex.: novo endpoint consumido por uma tela)
  **DEVEM** ser divididas em tarefas separadas, uma por agente, com o contrato da API
  definido antes.
- Os agentes **DEVEM** seguir as skills do Princípio I; a escolha do agente não dispensa as
  skills de arquitetura.

**Racional**: cada agente carrega as convenções e skills da sua área; separar
responsabilidades evita que padrões de uma camada vazem para outra e mantém o design
consistente entre telas.

### IX. Acessibilidade (WCAG 2.1 AA)

Toda interface **DEVE** atender ao nível AA das WCAG 2.1. Em especial:

- **Contraste**: texto normal com no mínimo 4,5:1 e texto grande/ícones com no mínimo 3:1 sobre o
  fundo; os design tokens **DEVEM** ser validados contra essas razões.
- **Alvos de toque**: no mínimo 44×44 px para todo elemento clicável.
- **Rótulos**: todo campo de formulário **DEVE** ter `<label>` associado; botões só com ícone
  **DEVEM** ter `aria-label`; imagens informativas **DEVEM** ter `alt`.
- **Teclado**: toda ação **DEVE** ser executável pelo teclado, com foco sempre visível e ordem
  de foco lógica; modais e folhas **DEVEM** prender o foco e fechar com `Esc`.
- **Semântica**: usar elementos nativos (`button`, `a`, `nav`, `main`, `h1`…`h3`) antes de
  ARIA; o documento **DEVE** declarar `lang="pt-BR"`.
- **Cor**: informação **NÃO DEVE** depender só da cor (ex.: valores negativos levam sinal "−",
  além da cor).
- **Movimento**: animações **DEVEM** respeitar `prefers-reduced-motion`.
- **Feedback**: mensagens de sucesso e erro **DEVEM** ser anunciadas a leitores de tela
  (`aria-live`) e erros de campo **DEVEM** ficar ligados ao campo (`aria-describedby`).
- **Zoom**: o layout **DEVE** continuar usável com texto ampliado a 200% e **NÃO DEVE**
  bloquear o zoom do navegador.

**Racional**: o Pontua é usado diariamente por todos os colaboradores para registrar o ponto,
incluindo pessoas com deficiência; acessibilidade tratada desde o design custa menos que
corrigir depois.

## Variáveis de Ambiente

**Backend**

| Variável | Obrigatória | Descrição |
|---|---|---|
| `ConnectionStrings__PontuaContext` | Sim | Connection string PostgreSQL |
| `ASPNETCORE_ENVIRONMENT` | Sim | Development, Docker (homologação), Production |
| `Jwt__Secret` | Sim | Chave HMAC do JWT, com pelo menos 32 bytes |
| `Google__ClientId` | Para login Google | OAuth Client ID usado para validar o ID token |
| `Payment__Provider` | Sim em Production | Provedor de pagamento: `asaas` (obrigatório em Production) ou `simulated` (padrão em Development e testes). Com `asaas` e sem `Asaas__ApiKey`, a API sobe com o pagamento desligado: só as ações que cobram respondem 503 |
| `Payment__SimulatedResult` | Não | Só com `simulated` (dev/testes): `approve` (padrão) ou `decline` |
| `Asaas__Environment` | Não | `Sandbox` (padrão, inclusive em produção até decisão explícita) ou `Production` |
| `Asaas__ApiKey` | Não | Chave de API do ambiente escolhido (`$aact_hmlg_…` no sandbox, `$aact_prod_…` em produção); vazia = pagamento desligado. Secret (`PONTUA_PAYMENT_API_KEY` / `PONTUA_HOMOLOG_PAYMENT_API_KEY`), nunca no Git |
| `Asaas__WebhookToken` | Com `Asaas__ApiKey` | Token enviado pela instituição no header dos avisos de pagamento (`/api/webhooks/payments`). Secret (`PONTUA_PAYMENT_WEBHOOK_TOKEN` / `PONTUA_HOMOLOG_PAYMENT_WEBHOOK_TOKEN`) |
| `Asaas__UserAgent` | Não | Identificação no header `User-Agent` (padrão `Pontua`) |
| `Security__SecretEncryptionKey` | Não | Chave AES-256 (32 bytes em base64) que cifra o token do cartão salvo; vazia = cartão salvo desligado; inválida impede a subida. Secret (`PONTUA_SECRET_ENCRYPTION_KEY` / `PONTUA_HOMOLOG_SECRET_ENCRYPTION_KEY`) |
| `Email__Provider` | Não | `mailersend` (obrigatório em Production) ou `log` (padrão em Development e testes, sem envio real) |
| `MailerSend__ApiToken` | Com `mailersend` | Token da API da MailerSend. Secret, nunca no Git |
| `MailerSend__FromEmail` | Com `mailersend` | Remetente de domínio verificado na MailerSend |
| `MailerSend__FromName` | Não | Nome do remetente (padrão `Pontua`) |

**Frontend**

| Variável | Obrigatória | Descrição |
|---|---|---|
| `VITE_API_URL` | Sim | URL base da API backend |
| `VITE_SITE_BASENAME` | Não | Base path do React Router |
| `VITE_GOOGLE_CLIENT_ID` | Para login Google | OAuth Client ID público (mesmo do backend) |

Variáveis de frontend **DEVEM** usar o prefixo `VITE_` e ser acessadas via
`import.meta.env.VITE_*`. **NÃO** usar `REACT_APP_`.

## Ambientes

| Ambiente | `ASPNETCORE_ENVIRONMENT` | Onde roda | Configuração e segredos |
|---|---|---|---|
| Dev | `Development` | Máquina local (`dotnet run`), banco PostgreSQL do compose de homologação | `appsettings.Development.json` (valores locais, nunca de produção) |
| Homolog | `Docker` | `docker compose` via WSL2: banco, API e frontend (quando existir) | `.env` (não versionado) + `.env.example` |
| Prod | `Production` | Cluster Kubernetes | `appsettings.Production.json` sem segredos; segredos via Secrets do cluster |

- Arquivos `.env`, `.env.prod` e certificados **NUNCA** são versionados.
- Configuração por variáveis de ambiente usa a convenção `Secao__Chave`; **NÃO** usar
  `AddEnvironmentVariables("PREFIXO")`.

## Fluxo de Desenvolvimento e Checklist de Contribuição

Antes de submeter qualquer código, verifique:

- [ ] Utilizou a skill `dotnet-architecture` para novas entidades backend.
- [ ] Utilizou a skill `react-architecture` para novas entidades frontend.
- [ ] Tabelas e colunas seguem snake_case no PostgreSQL.
- [ ] Imports respeitam o casing exato dos diretórios.
- [ ] Variáveis de ambiente frontend usam prefixo `VITE_`.
- [ ] Controllers com dados sensíveis possuem `[Authorize]`.
- [ ] Nenhuma alteração em `backend/` ou `frontend/` foi feita fora dos agentes especializados.
- [ ] Cada tarefa foi executada pelo agente da sua área (`react-developer`,
      `dotnet-developer` ou `ux-designer`), conforme o Princípio VIII.
- [ ] Telas novas atendem ao Princípio IX (contraste, rótulos, teclado, alvos de 44 px).
- [ ] Token salvo apenas em localStorage, na chave `pontua:auth`.

## Governance

- Esta constituição prevalece sobre quaisquer outras práticas do projeto. Em conflito com uma
  skill, prevalece a constituição e a skill deve ser corrigida.
- Emendas exigem: alteração documentada neste arquivo, atualização do Sync Impact Report e
  propagação para os templates em `.specify/templates/`.
- Versionamento semântico:
  - **MAJOR**: remoção ou redefinição incompatível de princípios.
  - **MINOR**: novo princípio/seção ou expansão material de regras.
  - **PATCH**: esclarecimentos, redação e correções sem efeito semântico.
- Todo plano (`/speckit.plan`) **DEVE** passar pelo "Constitution Check"; violações exigem
  justificativa explícita na seção "Complexity Tracking".
- Revisões de código **DEVEM** verificar o checklist de contribuição acima.

**Version**: 1.4.0 | **Ratified**: 2026-11-25 | **Last Amended**: 2026-12-10

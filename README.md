# Pontua - Ponto eletrônico multiempresa, mobile-first

![.NET](https://img.shields.io/badge/.NET-8.0-blue)
![React](https://img.shields.io/badge/React-18-blue)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-blue)
![PWA](https://img.shields.io/badge/PWA-instalável-blue)
![License](https://img.shields.io/badge/License-MIT-green)

## Overview

**Pontua** é um software de ponto eletrônico para pequenas e médias empresas. O colaborador marca o
ponto pelo celular (inclusive offline) e o responsável acompanha marcações, equipes, aprovações e o
plano da empresa. As marcações são imutáveis e numeradas por empresa (NSR). Construído com
**.NET 8 (Clean Architecture) + PostgreSQL** no backend e **React 18 + TypeScript + Vite + Tailwind 4**
como PWA no frontend, com pagamento recorrente pelo **Asaas** e emails transacionais pela **MailerSend**.

O desenvolvimento é guiado por especificações (Spec Kit): cada funcionalidade tem spec, plano, contrato
de API e tarefas em [`specs/`](specs/), e a constituição do projeto está em
[`.specify/memory/constitution.md`](.specify/memory/constitution.md).

---

## 🚀 Features

- ⏱️ **Marcação de ponto** - Entrada/saída pelo app, com NSR sequencial por empresa e registros imutáveis
- 📴 **Modo offline** - Marcações enfileiradas no IndexedDB e enviadas quando a conexão volta
- ✍️ **Marcação manual e cancelamento** - Com fluxo de aprovação pelo gestor
- 🏢 **Multiempresa** - Um usuário pode participar de várias empresas; transferência de responsável
- 👥 **Equipes e gestores** - Equipes com gerentes, cargos (com ou sem ponto) e escalas
- ✉️ **Convites** - Link de convite com limite de usos e envio por email
- 💳 **Planos e assinatura** - Grátis, Equipe, Empresa e Ilimitado, mensal ou anual, com limites por plano
- 💰 **Pagamento pelo Asaas** - PIX, boleto e cartão (digitado só no ambiente seguro do Asaas), webhook idempotente, reconciliação e bloqueio por inadimplência
- 🧭 **Cadastro em assistente** - Dados, código de validação por email, empresa, plano, pagamento e conclusão
- 📧 **Emails transacionais** - Validação, boas-vindas, convite, recuperação de senha e mudança de plano, com outbox e novas tentativas
- 🔐 **Login com email/senha ou Google** - JWT com versão de sessão (troca de senha encerra as outras sessões)
- ♿ **Acessibilidade** - WCAG 2.1 AA, verificada com `vitest-axe`
- 📲 **PWA instalável** - Service worker, aviso de nova versão e versão exibida a partir do GitVersion

---

## 🛠️ Technologies Used

### Core Framework
- **.NET 8 / C# 12 + ASP.NET Core Web API** - API REST em Clean Architecture
- **React 18 + TypeScript 5 + Vite 6** - PWA mobile-first
- **Tailwind CSS 4** - Estilos a partir dos design tokens de `docs/design/`

### Database
- **PostgreSQL 17** - snake_case, timestamps UTC sem fuso
- **EF Core 9 + Npgsql** - ORM e migrations

### Security
- **JwtBearer (HS256)** - Autenticação por token, com claim de validação de email e versão de sessão
- **Google.Apis.Auth** - Login com Google
- **Rate limiter nativo do ASP.NET Core** - Proteção dos endpoints anônimos

### Additional Libraries
- **FluentValidation 11** - Validação dos DTOs
- **Swashbuckle 8** - Swagger/OpenAPI
- **React Router 6, i18next, Radix Dialog, sonner, lucide-react** - Rotas, textos pt-BR, modais, toasts e ícones
- **vite-plugin-pwa / Workbox** - Service worker e precache
- **Asaas (API v3) e MailerSend (API v1)** - Integrações via `HttpClient` nativo, sem SDK

### Testing
- **xUnit + Moq + FluentAssertions** - Testes do backend (unitários e de integração com PostgreSQL)
- **Vitest + Testing Library + vitest-axe** - Testes do frontend, incluindo acessibilidade

### DevOps
- **Docker / Docker Compose** - Homologação local (banco, API e frontend)
- **Kubernetes (DigitalOcean) + ingress-nginx + Cloudflare Tunnel** - Produção
- **GitHub Actions + GHCR** - Testes, imagens e deploy
- **GitVersion** - Versionamento SemVer a partir das mensagens de commit

---

## 📁 Project Structure

```
pontua/
├── backend/                         # API .NET 8 (Clean Architecture)
│   ├── Pontua.API/                  # Controllers, Swagger, Program.cs, appsettings
│   ├── Pontua.Application/          # DI centralizado (Startup.cs), JWT, CORS, rate limit
│   ├── Pontua.Domain/               # Modelos, enums, serviços e validadores de domínio
│   ├── Pontua.DTO/                  # Contratos de entrada/saída e settings (IOptions)
│   ├── Pontua.Infra/                # EF Core, repositórios, migrations, Asaas, MailerSend, templates de email
│   ├── Pontua.Infra.Interfaces/     # Contratos de repositórios e app services
│   ├── Pontua.Tests/                # xUnit (API, Application, Domain, Infra, Integration)
│   ├── Dockerfile
│   └── Pontua.sln
├── frontend/                        # PWA React + TypeScript + Vite
│   ├── src/                         # pages, components, Contexts, Services, hooks, i18n, types
│   ├── scripts/                     # check-pwa-build.mjs
│   ├── nginx.conf                   # SPA + proxy de /api e /health
│   └── Dockerfile
├── deploy/k8s/                      # Manifestos Kubernetes (bootstrap e pontua/)
├── docker/postgres/                 # Inicialização do banco de homologação
├── docs/design/                     # Direção visual, tokens, componentes, mockups e emails
├── docs/logomarca/                  # Logomarca
├── specs/                           # Especificações por feature (001 a 007)
├── .specify/                        # Constituição e templates do Spec Kit
├── .github/workflows/               # Deploy, tag de versão e release
├── docker-compose.yml               # Homologação (db, api, frontend)
├── .env.example                     # Modelo de variáveis da homologação
├── GitVersion.yml
└── README.md
```

---

## 🏗️ System Design

```mermaid
flowchart LR
    user(["Colaborador / Responsável"])

    subgraph Frontend
        web["PWA React<br/>nginx"]
        idb[("IndexedDB<br/>fila offline e cache")]
    end

    subgraph Backend
        api["Pontua.API<br/>.NET 8"]
        worker["EmailDispatcherService<br/>outbox"]
    end

    subgraph Data
        db[("PostgreSQL 17")]
    end

    subgraph External
        asaas["Asaas<br/>pagamentos"]
        mailer["MailerSend<br/>emails"]
        google["Google<br/>login"]
    end

    user --> web
    web --- idb
    web -->|"HTTPS /api"| api
    api -->|EF Core| db
    worker -->|"FOR UPDATE SKIP LOCKED"| db
    worker -->|HTTPS| mailer
    api -->|"HTTPS assinaturas"| asaas
    asaas -->|"webhook /api/webhooks/asaas"| api
    user -.->|"fatura e cartão"| asaas
    api -->|"valida ID token"| google
```

O PWA conversa com a API por `/api` (o nginx do frontend faz o proxy). A API grava no PostgreSQL e
enfileira emails na tabela `email_messages`, que o `EmailDispatcherService` envia pela MailerSend com
novas tentativas. Os planos pagos viram assinaturas no Asaas; a confirmação chega pelo webhook e por
reconciliação. Os dados do cartão são digitados só na fatura do Asaas e nunca passam pelo Pontua.

### Ciclo de uma cobrança

```mermaid
stateDiagram-v2
    [*] --> pending: assinatura criada
    pending --> confirmed: pago (webhook ou reconciliação)
    pending --> declined: cartão recusado
    pending --> overdue: vencida
    overdue --> confirmed: paga com atraso
    confirmed --> refunded: estorno
    pending --> canceled: cancelada
```

---

## 📖 Additional Documentation

| Document | Description |
|----------|-------------|
| [backend/README.md](backend/README.md) | Projetos do backend, ambientes e migrations |
| [frontend/README.md](frontend/README.md) | Comandos do PWA e imagem Docker |
| [deploy/k8s/README.md](deploy/k8s/README.md) | Publicação no cluster Kubernetes |
| [docs/design/README.md](docs/design/README.md) | Design system: tokens, componentes e telas |
| [docs/design/DESIGN_DIRECTION.md](docs/design/DESIGN_DIRECTION.md) | Direção visual |
| [docs/design/components.md](docs/design/components.md) | Especificação dos componentes e fluxos |
| [.specify/memory/constitution.md](.specify/memory/constitution.md) | Constituição do projeto (regras e variáveis de ambiente) |
| [specs/](specs/) | Specs, planos, contratos e quickstarts de cada feature |

---

## ⚙️ Environment Configuration

### 1. Copy the environment template

```bash
cp .env.example .env
```

### 2. Edit the `.env` file

```bash
# Segredos (mesmos nomes dos secrets do GitHub, environment production)
PONTUA_JWT_SECRET=your_random_secret_with_at_least_32_bytes
PONTUA_GOOGLE_CLIENT_ID=
PONTUA_ASAAS_API_KEY=
PONTUA_ASAAS_WEBHOOK_TOKEN=
PONTUA_MAILERSEND_API_TOKEN=

# PostgreSQL
POSTGRES_USER=pontua
POSTGRES_PASSWORD=your_secure_password_here_change_this
POSTGRES_DB=pontua
DB_PORT=5432

# API
API_PORT=5080
APP_FRONTEND_BASE_URL=http://localhost:8081
PAYMENT_PROVIDER=simulated        # simulated | asaas
ASAAS_ENVIRONMENT=Sandbox         # Sandbox | Production (precisa bater com a chave)
EMAIL_PROVIDER=log                # log | mailersend
MAILERSEND_FROM_EMAIL=noreply@your-verified-domain
MAILERSEND_FROM_NAME=Pontua

# Frontend
FRONTEND_PORT=8081
VITE_API_URL=
```

Os comentários do [`.env.example`](.env.example) listam todas as variáveis e o mapeamento para a
configuração da API (`Jwt__Secret`, `Asaas__ApiKey`, `MailerSend__ApiToken` etc.).

⚠️ **IMPORTANT**:
- Never commit the `.env` file with real credentials
- Only the `.env.example` should be version controlled
- Change all default passwords and secrets before deployment

---

## 🐳 Docker Setup

Na máquina de desenvolvimento o Docker roda dentro do WSL2 (não há Docker Desktop). Rode os comandos
a partir da raiz do repositório.

### Quick Start with Docker Compose

#### 1. Build and Start Services

```bash
wsl --cd /mnt/c/repos/pontua -e docker compose up -d --build
```

#### 2. Verify Deployment

```bash
wsl --cd /mnt/c/repos/pontua -e docker compose ps
wsl --cd /mnt/c/repos/pontua -e docker compose logs -f api
```

### Accessing the Application

| Service | URL |
|---------|-----|
| **Frontend (PWA)** | http://localhost:8081 |
| **API** | http://localhost:5080 |
| **PostgreSQL** | localhost:5432 |

### Docker Compose Commands

| Action | Command |
|--------|---------|
| Start services | `docker compose up -d` |
| Start with rebuild | `docker compose up -d --build` |
| Stop services | `docker compose stop` |
| View status | `docker compose ps` |
| View logs | `docker compose logs -f` |
| Remove containers | `docker compose down` |
| Remove containers and volumes (⚠️) | `docker compose down -v` |

---

## 🔧 Manual Setup (Without Docker)

### Prerequisites
- .NET SDK 9 (projetos em `net8.0`)
- Node.js 22
- PostgreSQL 17 (pode ser só o serviço `db` do compose)

### Setup Steps

#### 1. Backend

```bash
cd backend
dotnet tool run dotnet-ef database update --project Pontua.Infra --startup-project Pontua.API
dotnet run --project Pontua.API --launch-profile http
```

#### 2. Frontend

```bash
cd frontend
npm install
npm run dev      # http://localhost:5173, com proxy de /api e /health
```

---

## 🧪 Testing

### Running Tests

**Backend (unitários):**
```bash
cd backend
dotnet test --filter "Category!=Integration"
```

**Backend (com integração no PostgreSQL):**
```bash
cd backend
PONTUA_TEST_DB="Host=localhost;Port=5432;Database=pontua_test;Username=pontua;Password=pontua" \
  dotnet test Pontua.Tests/Pontua.Tests.csproj
```

**Frontend:**
```bash
cd frontend
npm run lint && npm run test && npm run build && npm run check:pwa
```

### Test Structure

```
backend/Pontua.Tests/
├── API/             # Controllers, filtros e webhook
├── Application/     # DI e configuração
├── Domain/          # Serviços e regras de negócio
├── Infra/           # Repositórios, Asaas, MailerSend e templates de email
├── Integration/     # Testes contra PostgreSQL (Category=Integration)
└── Support/         # Fixtures e helpers

frontend/src/**/__tests__/   # Vitest + Testing Library + vitest-axe
```

---

## 📚 API Documentation

O Swagger fica disponível na API em execução. Os contratos completos estão em
`specs/<feature>/contracts/api.md`.

### Authentication Flow

```mermaid
sequenceDiagram
    participant C as PWA
    participant A as Pontua.API
    participant D as PostgreSQL
    participant M as MailerSend

    C->>A: POST /api/auth/register
    A->>D: Cria usuário e código de validação (hash)
    A->>M: Email com o código
    A-->>C: Token com restrição email_verified=false
    C->>A: POST /api/auth/email-verification/confirm
    A->>D: Valida o código
    A-->>C: Token novo sem restrição
    C->>A: Requisição com Authorization: Bearer
    A->>D: Confere a versão da sessão
    A-->>C: Recurso protegido
```

### Key Endpoints

| Method | Endpoint | Description | Auth |
|--------|----------|-------------|------|
| POST | `/api/auth/register` | Cadastro (inicia o assistente) | No |
| POST | `/api/auth/login` | Login com email e senha | No |
| POST | `/api/auth/google` | Login com Google | No |
| POST | `/api/auth/password/forgot` | Pede o link de redefinição de senha | No |
| POST | `/api/auth/password/reset` | Redefine a senha | No |
| GET | `/api/auth/me` | Usuário logado, validação e onboarding | Yes |
| POST | `/api/auth/email-verification/confirm` | Confirma o código de 6 dígitos | Yes |
| POST | `/api/companies` | Cria empresa | Yes |
| POST | `/api/companies/{companyId}/punches` | Marca o ponto | Yes |
| POST | `/api/companies/{companyId}/punches/offline` | Envia marcações feitas offline | Yes |
| GET | `/api/companies/{companyId}/punches/me` | Histórico do usuário | Yes |
| POST | `/api/companies/{companyId}/plan/change` | Contrata ou troca de plano | Yes |
| POST | `/api/companies/{companyId}/invitations` | Cria convite (opcionalmente por email) | Yes |
| POST | `/api/webhooks/asaas` | Webhook de pagamentos (header `asaas-access-token`) | Token |

---

## 🔒 Security Features

### Autenticação e sessão
- **Senhas com hash** - Nunca armazenadas em texto
- **Validação de email obrigatória** - Filtro global bloqueia rotas fora de `api/auth/*` até validar
- **Versão de sessão** - Trocar ou redefinir a senha encerra as outras sessões

### Dados sensíveis
- **Códigos e tokens só como hash** - Validação de email e redefinição de senha
- **Anti-enumeração** - "Esqueci minha senha" responde igual para email existente ou não
- **Cartão fora do Pontua** - Digitado apenas no ambiente seguro do Asaas
- **Logs limpos** - Sem códigos, tokens, CPF/CNPJ ou chaves de API

### Integridade
- **Marcações imutáveis** - Trigger no banco impede UPDATE/DELETE em marcações
- **Webhook autenticado e idempotente** - Token no header e eventos registrados

---

## 💾 Backup and Restore

### Backup

```bash
wsl --cd /mnt/c/repos/pontua -e docker compose exec db \
  pg_dump -U pontua -Fc pontua > backup.dump
```

### Restore

```bash
wsl --cd /mnt/c/repos/pontua -e docker compose exec -T db \
  pg_restore -U pontua -d pontua --clean < backup.dump
```

Ajuste usuário e banco conforme `POSTGRES_USER` e `POSTGRES_DB` do `.env`.

---

## 🚀 Deployment

### Development Environment

`ASPNETCORE_ENVIRONMENT=Development`, API com `dotnet run` e frontend com `npm run dev`.

### Homologation Environment

`ASPNETCORE_ENVIRONMENT=Docker`, via `docker compose` no WSL (seção Docker Setup).

### Production Environment

`ASPNETCORE_ENVIRONMENT=Production`, no cluster Kubernetes da DigitalOcean, publicado em
`https://pontua.site` atrás do Cloudflare Tunnel e do ingress-nginx. O deploy é manual pela pipeline:

```bash
gh workflow run deploy-prod.yml --ref main
```

Detalhes em [`deploy/k8s/README.md`](deploy/k8s/README.md).

---

## 🔄 CI/CD

### GitHub Actions

| Workflow | Trigger | O que faz |
|----------|---------|-----------|
| `version-tag.yml` | Push na `main` | Calcula a versão com GitVersion e cria a tag |
| `create-release.yml` | Fim do "Version and Tag" | Cria a GitHub Release |
| `deploy-prod.yml` | Manual (`workflow_dispatch`, com `ref` e `skip_tests`) | Publica em produção |

**Etapas do `deploy-prod.yml`:**
1. `test` - Testes do backend e do frontend
2. `manifests` - Valida os manifestos Kubernetes e as chaves (ex.: prefixo da chave do Asaas x ambiente)
3. `images` - Build e push das imagens da API e do frontend no GHCR
4. `deploy` - Atualiza os Secrets e aplica os manifestos no cluster

---

## 🤝 Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

### Development Setup

1. Fork the repository
2. Create a feature branch (`git checkout -b feature/AmazingFeature`)
3. Make your changes
4. Run tests (`dotnet test` no `backend/` e `npm run test` no `frontend/`)
5. Commit your changes (`git commit -m 'fix: descreve a mudança'`)
6. Push to the branch (`git push origin feature/AmazingFeature`)
7. Open a Pull Request

### Coding Standards

- A [constituição](.specify/memory/constitution.md) prevalece sobre qualquer outra orientação
- Commits com prefixo `fix:` por padrão (GitVersion); `feat:`, `major:` etc. só quando explícito
- Backend em Clean Architecture; banco em snake_case com PK `{entidade}_id`
- DTOs com JSON camelCase; textos da interface em pt-BR via i18next
- Acessibilidade WCAG 2.1 AA e precache do PWA até 900 KiB

---

## 👨‍💻 Author

Developed by **[Emagine](https://github.com/emaginebr)**

---

## 📄 License

This project is licensed under the **MIT License** - see the [LICENSE](LICENSE) file for details.

---

## 🙏 Acknowledgments

- Built with [.NET](https://dotnet.microsoft.com/) and [React](https://react.dev/)
- Payments by [Asaas](https://www.asaas.com/)
- Emails by [MailerSend](https://www.mailersend.com/)

---

## 📞 Support

- **Issues**: [GitHub Issues](https://github.com/emaginebr/pontua/issues)

---

**⭐ If you find this project useful, please consider giving it a star!**

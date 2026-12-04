# Data Model: Cadastro já contratando um plano pago

**Feature**: `006-cadastro-plano-pago`

Nenhuma tabela, coluna ou migration nova. Muda um DTO de leitura (backend) e entra um registro no
navegador (frontend).

## Intenção de compra (navegador)

`localStorage["pontua:planIntent"]` — JSON:

| Campo | Tipo | Regra |
|---|---|---|
| `plan` | `"team" \| "business" \| "unlimited"` | obrigatório; `free` ou outro valor = intenção inexistente |
| `period` | `"monthly" \| "yearly"` | obrigatório; ausente/inválido = `monthly` |
| `createdAt` | ISO 8601 | momento da escolha |
| `companyId` | number \| ausente | empresa criada/escolhida para a contratação |
| `deferredAt` | ISO 8601 \| ausente | quando a pessoa escolheu "Pagar depois" / fechou o modal sem cobrança |

### Ciclo de vida

```text
(landing) → criada em /cadastro ou /entrar com ?plano&periodo
   ├─ abre /convite/:token ─────────────────────────────→ removida
   ├─ 24 h sem companyId ────────────────────────────────→ removida (expirada)
   ├─ "Seguir no Grátis" ────────────────────────────────→ removida
   └─ /contratar ou /empresas/nova define companyId
        ├─ contratação gera cobrança (202 pending) ou aplica (200) → removida
        ├─ plano da empresa ≥ escolhido ──────────────────→ removida
        └─ "Pagar depois"/fechar → deferredAt
             ├─ aviso "Continuar contratação" → modal de novo
             └─ "Dispensar" / outro plano contratado ─────→ removida
```

Leitura tolerante: JSON inválido → remove e trata como inexistente.

## CompanyPlanSummary (backend, alterado)

`GET /api/companies` e `GET /api/companies/{id}` → `plan` ganha:

| Campo | Tipo | Regra |
|---|---|---|
| `pendingPayment` | `{ plan, billingPeriod, status } \| null` | só para o responsável; cobrança de `contract`/`change` em `pending`/`overdue` (a mais recente); `null` para membros e para renovação |

Origem: tabela `payments` (005), sem chamada ao Asaas. `status` usa os códigos da API
(`pending`/`overdue`).

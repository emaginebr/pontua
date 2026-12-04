# API Contract: Cadastro já contratando um plano pago (delta sobre a 005)

**Feature**: `006-cadastro-plano-pago` · Base: [005 contracts/api.md](../../005-pagamento-asaas/contracts/api.md)

Única mudança de API. Nenhum endpoint novo.

## Empresa *(alterado)*

`GET /api/companies/{id}` (e as respostas de criar/editar/transferir que devolvem `CompanyInfo`) —
`plan` (`CompanyPlanSummary`) ganha (a listagem `GET /api/companies` devolve `CompanySummary`, sem
`plan`, e não muda):

```json
{ "plan": { "...": "(004/005)",
            "pendingPayment": { "plan": "business", "billingPeriod": "yearly", "status": "pending" } } }
```

- Preenchido só quando quem chama é o **responsável** e existe cobrança `kind` `contract` ou
  `change` com `status` `pending` ou `overdue` (a mais recente). Caso contrário `null`.
- Membros que não são responsáveis recebem sempre `null` (não veem dados de cobrança — 005).
- Renovação pendente/vencida não aparece aqui (já tem `blocked` e o fluxo de bloqueio da 005).
- Leitura do banco, sem reconciliar com o Asaas.

Os demais fluxos (`POST /api/companies`, `POST plan/change`, `GET plan`, `GET payments/{id}`)
continuam iguais e são reaproveitados pelo cadastro.

# Quickstart: Equipes, gerentes de equipe e cargos sem ponto

Pré-requisitos e ambientes: iguais aos de [001](../001-pontua-backend-core/quickstart.md) e
[002](../002-pontua-frontend-pwa/quickstart.md). Docker só via WSL2.

## Aplicar a migration

```powershell
wsl --cd /mnt/c/repos/pontua -e docker compose up -d db
cd backend
dotnet tool restore
dotnet tool run dotnet-ef database update --project Pontua.Infra --startup-project Pontua.API
dotnet run --project Pontua.API --launch-profile http      # http://localhost:5157/swagger
```

Conferir no banco: tabelas `teams`, `team_members`, `team_managers`; colunas
`schedules.records_punches`, `invitations.team_id`, `companies.teams_migration_notice`;
`manager_positions` e `members.is_manager` não existem mais.

## Testes

```powershell
cd backend;  dotnet test --filter "Category!=Integration"
cd frontend; npm run test; npm run build
```

## Roteiro de validação manual

Contas: **Ana** (responsável), **João** e **Lia** (gerentes), **Bia**, **Caio** e **Duda**
(colaboradores), **Rui** (diretor).

### 1. Cargo sem ponto (US1)
1. Ana cria o cargo "Diretoria" com "Não registra ponto" e muda Rui para ele.
2. Rui abre o app → não vê relógio nem abas; vê o aviso de cargo sem ponto.
3. `POST /punches` com o token de Rui → **422**; `POST /punches/offline` → item `not_allowed`.
4. Painel de aprovações de hoje (Ana) → Rui **não** aparece como "sem marcação".
5. Resumo do mês de Rui → dias após a mudança com previsto 0 e `recordsPunches: false`.

### 2. Equipes e gerentes (US2, FR-006)
1. Ana cria "Suporte" e "Vendas". Inclui Bia e Caio em "Suporte", Caio e Duda em "Vendas"
   (Caio fica nas duas).
2. Ana designa João gerente de "Suporte" e de "Vendas", e Lia gerente de "Vendas"; Lia é
   também colaboradora de "Suporte".
3. `GET /teams` com João → as duas equipes; com Bia → **403**.

### 3. Poderes do gerente (US3)
1. Lia gera convite em "Vendas" para "Atendente"; uma conta nova aceita → entra em "Vendas".
2. Lia tenta gerar convite para "Suporte" → **403** (ela só é colaboradora lá).
3. Caio registra marcação manual. João **e** Lia veem a pendência; Lia aprova → João recebe
   **409** ao tentar rejeitar a mesma marcação.
4. Lia registra marcação manual → em "Suporte" ela é colaboradora: João aprova; Lia não
   consegue aprovar a própria (**403**).
5. João troca o cargo de Duda (ok); tenta trocar o de Lia (gerente de "Vendas") → **403**.
6. João remove Caio de "Suporte" → Caio continua em "Vendas".
7. João tenta `PUT /positions/{id}`, `POST /members/{id}/deactivate` ou designar gerente → **403**.

### 4. Tela principal (US4–US6)
1. João (cargo com ponto, gerente de 2 equipes) → abas "Meu ponto" | "Equipes"; em "Equipes",
   dois cartões com contadores; tocar abre colaboradores.
2. Ana remove a gerência de João em "Vendas" → João abre "Equipes" direto nos colaboradores
   de "Suporte".
3. Ana (responsável) → cartões de todas as equipes + "Sem equipe" (se houver).
4. Trocar de aba e voltar → equipe aberta e busca preservadas.
5. Rui designado gerente de "Vendas" → só a visão de equipes, sem abas.

### 5. Pontos do colaborador (US5)
1. Em "Suporte", tocar em Bia → lista do mês com totais.
2. Filtrar mês anterior, depois intervalo, depois "Pendentes" → lista e totais mudam.
3. Aprovar uma pendente na lista → contador do cartão da equipe diminui ao voltar.

### 6. Migração do gestor por cargo (FR-027)
1. Num banco com gestores por cargo da 001, aplicar a migration.
2. Responsável dessa empresa vê o aviso na visão de equipes; dispensa → não volta a aparecer.

### 7. Acessibilidade (Princípio IX)
- Abas navegáveis por setas e `Tab`; foco visível; selos de situação com texto; alvos ≥ 44 px;
  `vitest-axe` sem violações nas telas novas.

## Resultado da validação (T066 · 2026-12-02)

Executado contra a API local (`http://localhost:5157`, banco `pontua_dev`) e o app em
`http://localhost:5173`. As personas foram criadas por script, com contas novas e uma empresa nova.
As telas foram verificadas no Chrome headless em 390 px e 1280 px.

| Seção | Resultado | Observações |
|---|---|---|
| Migration | ✅ | `database update` aplicado em `pontua_dev`. Down e reaplicação já tinham sido validados no T063 (`pontua_mig003`). |
| §1 Cargo sem ponto | ✅ 7/7 | Marcação direta → 422; offline → `not_allowed`; ausente do painel como `missing`; resumo com previsto 0 e `recordsPunches: false`. |
| §2 Equipes e gerentes | ✅ 7/7 | Gerente em uma equipe e colaborador em outra; designação repetida → 409; `GET /teams` de quem não gerencia → 403. |
| §3 Poderes do gerente | ✅ 18/18 | A visibilidade da pendência para os dois gerentes foi revalidada com marcação de hoje (ver nota abaixo). Convite por equipe (403 fora da equipe e 400 sem `teamId`); o segundo gerente a decidir recebe 409; a própria marcação → 403; troca de cargo de outro gerente → 403; remover da equipe preserva as outras equipes; ações só do responsável → 403. |
| §4 Tela principal | ✅ | Abas para João; vai direto aos colaboradores ao gerenciar uma equipe só; o responsável vê "Sem equipe" por último; Rui (sem ponto, gerente) vê só as equipes; Nova (sem ponto) vê o `NoPunchNotice`. |
| §5 Pontos do colaborador | ✅ 7/7 | Mês, mês anterior, intervalo e filtro `pending`; `filter` inválido → 400; aprovar diminui o contador; colaborador de outra equipe → 403. |
| §6 Aviso de migração | ✅ | Validado no T063 (só a empresa que tinha gestores recebe o aviso; dispensar zera). Empresa nova → `teamsMigrationNotice: false`. |
| §7 Acessibilidade | ✅ | `tablist` com tabindex móvel; ←/→ trocam de aba e atualizam `?aba=`; foco visível; as duas abas ficam montadas; trocar de aba preserva a equipe aberta e a busca; alvos ≥ 44 px em 7 telas novas; selos com texto; `vitest-axe` sem violações (233 testes do frontend). |

Comportamento anterior à 003, encontrado no roteiro e mantido sem mudança:

- Uma marcação manual pode ter `workDate` anterior à entrada do membro na empresa.
- O painel de aprovações (`GET approvals`) ignora os dias anteriores à entrada (`MemberActivity.IsActiveOn`, 001). Por isso essa pendência não aparece no painel.
- A mesma pendência aparece em "Pontos do colaborador" e no contador `pendingPunches` da equipe. Assim, o selo da aba "Equipes" pode mostrar uma pendência a mais que o selo de "Aprovações".
- Isso só acontece quando o membro entrou hoje e registra uma manual para ontem.

Checklist da constituição (plan.md, Constitution Check) reconferido após a implementação: I–IX ✅.

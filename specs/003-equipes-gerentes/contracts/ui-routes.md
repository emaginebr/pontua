# UI Contract: Rotas e telas (delta sobre a 002)

**Feature**: `003-equipes-gerentes` · Base: [002 contracts/ui-routes.md](../../002-pontua-frontend-pwa/contracts/ui-routes.md)

API: [api.md](./api.md). Papéis na empresa ativa, derivados de `myAccess` (R-09):

- **ponto** = `recordsPunchesToday`
- **gerente** = `managedTeams.length > 0` · **responsável** = `isOwner`
- **visão de equipes** = gerente ou responsável

Legenda: 👤 membro · 🧭 gerente ou responsável · 👑 responsável.

## Tela principal `/` — `HomePage` (substitui `ClockPage` como rota)

| Ponto | Visão de equipes | O que aparece |
|---|---|---|
| sim | não | Só "Meu ponto" (conteúdo atual da `ClockPage`), sem abas |
| sim | sim | Abas **"Meu ponto"** (padrão) e **"Equipes"**; aba na URL `?aba=ponto\|equipes` |
| não | sim | Só "Equipes", sem abas |
| não | não | Aviso "Seu cargo não registra ponto" + atalhos para Histórico e Empresa |

- `?acao=registrar` só tem efeito quando há ponto; caso contrário é ignorado.
- As duas abas ficam montadas; trocar de aba preserva filtros, busca e equipe aberta (US6-5).
- Responsável com `teamsMigrationNotice` vê um aviso dispensável no topo da visão de equipes,
  com link para `/empresa/equipes` (FR-027).

### Aba "Equipes" (componente `TeamsView`)

| Estado | Conteúdo | Chamadas |
|---|---|---|
| gerente de 1 equipe, ou responsável numa empresa com 1 equipe (o grupo "Sem equipe" não conta) | direto o **resumo de colaboradores** da equipe; para o responsável, com o botão "Todas as equipes" quando existe o grupo "Sem equipe" | `GET .../teams/{id}/collaborators` |
| gerente de ≥ 2 equipes, ou responsável numa empresa com ≥ 2 equipes | **lista de equipes** (cartões com colaboradores, sem marcação hoje, pendências); responsável vê também "Sem equipe" | `GET .../teams/overview` |
| responsável numa empresa **sem equipes** | todos os membros ativos como uma equipe só: direto o resumo com o título "Colaboradores", sem cartões e sem "Todas as equipes" | `GET .../teams/unassigned/collaborators` |
| equipe aberta (`?equipe=:teamId` ou `?equipe=sem-equipe`) | resumo de colaboradores com busca por nome; voltar para a lista | `GET .../teams/{id}/collaborators` ou `.../teams/unassigned/collaborators` |

Cada colaborador: nome, cargo, selo da situação do dia (texto + ícone, nunca só cor),
contador de pendências. Toque → lista de pontos do colaborador.

## Rotas novas

| Rota | Tela | Papel | Chamadas |
|---|---|---|---|
| `/equipes/:teamId/colaboradores/:memberId{range}&filtro=todas\|pendentes\|manuais` | **Pontos do colaborador**: totais, dias com marcações, `PeriodFilter` + filtro de situação, aprovar/rejeitar no próprio dia | 🧭 | `GET .../members/{id}/punches?filter=`, `GET .../members/{id}/summary`, `POST .../punches/{id}/approve\|reject` |
| `/empresa/equipes` | **Equipes**: lista; criar/renomear/excluir (👑) | 🧭 | `GET/POST .../teams`, `PUT/DELETE .../teams/{id}` |
| `/empresa/equipes/:teamId` | **Gestão da equipe**: colaboradores (incluir via busca, remover, trocar cargo), gerentes (👑 designa/remove), convites da equipe (gerar, copiar, revogar) | 🧭 (equipe gerenciada) | `GET .../teams/{id}`, `GET .../teams/{id}/candidates`, `POST/DELETE .../teams/{id}/members`, `POST/DELETE .../teams/{id}/managers`, `PUT .../members/{id}/position`, `GET/POST .../invitations?teamId=`, `POST .../invitations/{id}/revoke` |

`:teamId` = `sem-equipe` na rota de colaborador é aceito para o responsável.

## Rotas alteradas

| Rota | Mudança |
|---|---|
| `/aprovacoes` | papel 🧭 (antes: gestor por cargo); filtro "Equipe" no lugar/além de "Cargo" |
| `/empresa/membros` e `/empresa/membros/:memberId` | 🧭; remove o modal "Gestor" e o botão de designar gestor; mostra equipes do membro; troca de cargo disponível ao gerente quando permitido |
| `/empresa/cargos/novo` e `/empresa/cargos/:positionId` | interruptor **"Não registra ponto"**: ao ligar, esconde o editor de jornada; mudança pede data de vigência |
| `/empresa/convites` | 👑 continua; gerente usa a seção de convites em `/empresa/equipes/:teamId`. Formulário ganha seleção opcional de equipe |
| `/convite/:token` | mostra a equipe do convite quando houver |
| `/historico` | para quem não registra ponto: dias sem ponto aparecem como "Não registra ponto"; botão "Incluir marcação" oculto nesses dias |
| `/empresa` | atalho "Equipes" para 🧭 |

## Navegação

- `navItems`: "Aprovações" e "Membros" passam de `supervisorsOnly` (gestor) para 🧭;
  "Equipes" (`/empresa/equipes`) novo para 🧭.
- `RequireRole role="supervisor"` passa a significar 🧭.

## Componentes novos (contrato de UI)

| Componente | Responsabilidade |
|---|---|
| `HomeTabs` | abas acessíveis (`role="tablist"`, setas do teclado), sincronizadas com `?aba=` |
| `ClockTabContent` | conteúdo extraído da `ClockPage` atual, sem mudança de comportamento |
| `TeamsView` | decide lista de equipes × resumo direto; estados vazio/erro/carregando/offline |
| `TeamCard` | nome + 3 contadores; alvo de toque ≥ 44 px |
| `CollaboratorRow` | nome, cargo, `DaySituationBadge`, pendências |
| `DaySituationBadge` | `working`/`missing`/`complete`/`dayOff`/`noPunch` com rótulo e ícone |
| `MemberPickerModal` | busca e seleção múltipla de candidatos para incluir na equipe |
| `NoPunchNotice` | aviso da tela principal para quem não registra ponto e não gerencia |

## Decisões do design (Fase 1)

- `ClockTabContent` (e não `ClockPanel`, nome já usado pelo cartão do relógio em `docs/design/components.md` §2.1).
- Designar gerente: candidatos = `GET .../members?status=active` menos os gerentes atuais da equipe (`MemberPickerModal` modo `single`).
- Resumo da equipe ganha filtro rápido no cliente "Todos · Sem marcação · Com pendência" (chips).
- Filtro avançado de período com "Um dia · Intervalo"; "Um dia" envia `start = end`.
- Ação não permitida ao gerente (FR-014) fica visível e desabilitada, com o motivo na linha.
- Especificação completa em `docs/design/components.md` §12; mockups em `docs/design/screens/home.html`, `collaborator-punches.html`, `teams.html`.

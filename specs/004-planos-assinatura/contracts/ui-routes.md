# UI Contract: Rotas e telas (delta sobre a 003)

**Feature**: `004-planos-assinatura` · Base: [003 contracts/ui-routes.md](../../003-equipes-gerentes/contracts/ui-routes.md)

API: [api.md](./api.md). Legenda: 👤 membro · 🧭 gerente ou responsável · 👑 responsável.

## Rota nova `/empresa/plano` — `PlanPage` (👤; troca só 👑)

| Bloco | Conteúdo |
|---|---|
| Aviso de pagamento simulado | faixa fixa no topo: "Pagamento simulado: nenhuma cobrança é feita." (sempre que `paymentMode = simulated`, em todos os ambientes — FR-023) |
| Plano atual | nome, periodicidade, "Renova em DD/MM/AAAA" (pagos), uso ("8 de 10 colaboradores · 2 vagas em convites", "3 de 5 equipes", "ilimitado") |
| Troca agendada | "Muda para {plano} em DD/MM/AAAA" + botão "Cancelar mudança" (👑) |
| Seletor de periodicidade | Mensal / Anual (alternância; anual mostra "economize X%") |
| Cartões dos 4 planos | limites, preço da periodicidade escolhida (anual também como "equivale a R$ X/mês"), selo "Plano atual"; ação: "Fazer upgrade" (maior), "Mudar para este plano" (menor), "Mudar para anual/mensal" (mesmo plano) |
| Confirmação | modal (`react-modal`) com resumo: plano, periodicidade, valor, quando vale (agora / em DD/MM/AAAA) e o aviso de pagamento simulado; botão "Confirmar" |
| Downgrade bloqueado | no modal: "Exclua N equipes e desative M colaboradores…" + links para `/empresa/equipes`, `/empresa/membros` e `/empresa/convites` (quando há vagas em convites) |
| Não responsável | cartões sem ações + "Só o responsável pela empresa pode trocar o plano." |
| Offline | aviso "Conecte-se para ver e trocar o plano"; sem cache |

Toasts (`react-alert`): "Plano alterado para {nome}." · "Mudança agendada para DD/MM/AAAA." ·
"Mudança cancelada." · erro "Pagamento não aprovado. Tente novamente.".

Histórico de trocas: seção recolhível "Histórico" no fim da página (👑), com `GET plan/history`.

## Componentes novos

- **`UpgradeLink`**: link "Fazer upgrade" → `/empresa/plano` (👑) ou texto "Fale com o
  responsável pela empresa para aumentar o limite." (demais). Usado em toda recusa por limite.
- **`PlanUsage`**: linha de uso "X de Y colaboradores" / "X de Y equipes" (com "· N vagas em
  convites"); `aria-label` completo; barra visual opcional com texto (nunca só cor).
- **`OverLimitBanner`** (👑): "Sua empresa está acima do limite do plano {nome}." + uso + link
  de upgrade, no topo de `/empresa` (FR-013).
- **`PlanLimitError`**: trata respostas 422 com `codigo` `plan_limit_*` mostrando a mensagem e o
  `UpgradeLink` em linha (no formulário ou modal onde a ação foi tentada), não só em toast.

## Telas alteradas

| Tela | Mudança |
|---|---|
| `/empresa` (`CompanyPage`) | novo item "Plano" (com o nome do plano atual) para todos; `OverLimitBanner` |
| `/empresa/equipes` (`TeamsPage`) | `PlanUsage` de equipes (👑); no Grátis, em vez do botão "Nova equipe", um estado vazio "Seu plano não permite criar equipes" + `UpgradeLink`; no limite, botão desabilitado com o motivo visível e `UpgradeLink` |
| `/empresa/membros` (`MembersPage`) | `PlanUsage` de colaboradores (👑); reativar no limite → `PlanLimitError` |
| `/empresa/convites` (`InvitationsPage`) | `PlanUsage` (🧭); campo **"Quantas pessoas podem usar este convite"** (1 a vagas livres, padrão 1); sem vagas: formulário desabilitado + `UpgradeLink`; lista mostra "N de M usos" e o status "Esgotado" |
| Aceite de convite (`InvitationPage`) | recusa por limite: mensagem para o convidado sem link de upgrade; status "Esgotado" para `used` |
| Visão de equipes (`TeamsView`, 003) | no Grátis, o link "Criar equipes" da empresa sem equipes vira `UpgradeLink` quando o plano não permite equipes |

O app lê `company.plan` (de `GET companies/{id}`) para decidir os estados acima sem chamada
extra; depois de trocar o plano, recarrega a empresa ativa.

i18n: novo namespace `plano`; ajustes em `equipes`, `membros`, `convites`, `empresa`.
Valores em reais formatados com `Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })`.

## Adendo 2026-12-02 — limite de cargos

| Tela | Mudança |
|---|---|
| `/empresa/cargos` (`PositionsPage`) | `PlanUsage` de cargos ("X de Y cargos", responsável); no limite, "Novo cargo" visível com `aria-disabled` + motivo + `UpgradeLink`; 422 `plan_limit_positions` → `PlanLimitError`; alternância **Ativos \| Arquivados**; cargo arquivado com selo "Arquivado" e ações "Desarquivar" e "Excluir" (se nunca teve colaborador) |
| `/empresa/cargos/:id` (`PositionEditorPage`) | ações "Arquivar" (sem membros) e "Excluir"; o 409 da exclusão mostra a sugestão de arquivar com o botão; cargo arquivado abre só leitura com aviso "Este cargo está arquivado" + "Desarquivar" |
| Escolha de cargo (convite, troca de cargo do membro) | lista só cargos ativos |
| `PlanPage` / `PlanChangeModal` | uso e limite de cargos nos cartões e em "Seu plano"; downgrade bloqueado com o passo "Exclua ou arquive N cargos" + link para `/empresa/cargos` |
| `OverLimitBanner` | linha de cargos quando acima do limite |

Confirmações (`react-modal`): "Arquivar o cargo {nome}?" (explica que convites ativos serão revogados
e o histórico é mantido) e "Excluir o cargo {nome}?" (explica que os convites do cargo serão removidos).

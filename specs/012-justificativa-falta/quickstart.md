# Quickstart: Justificativa de falta (012)

1. Colaborador com dia de trabalho passado sem marcação. Responsável abre Equipes → colaborador → dia →
   "Justificar" → "Justificativa médica" → salvar. Esperado: dia "Justificativa médica · Aprovada",
   previsto 0, some da contagem de dias com pendência (aviso da 011 e `pendingDays`).
2. Responsável remove a justificativa: dia volta a "Sem marcação".
3. Colaborador, no Histórico, pede "Dispensa" para outro dia sem marcação. Esperado: "Aguardando
   aprovação"; aviso de pendências continua contando o dia.
4. Responsável abre o painel de pendências: o pedido aparece com tipo e observação; contador do menu
   inclui o pedido. Aprovar → dia justificado para os dois lados.
5. Novo pedido; responsável recusa → colaborador vê "Recusado" e pode pedir de novo.
6. Gerente tenta justificar colaborador de outra equipe (via API): 403.
7. Pedido duplicado no mesmo dia: 409.

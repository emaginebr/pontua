# Quickstart: validar 011-pendencias-colaborador

Pré-condição: empresa com um colaborador com jornada de seg–sex e, nos últimos 30 dias:
- dia A: entrada, saída almoço, volta (3 marcações válidas) → incompleto;
- dia B: dia útil sem marcação → sem marcação;
- dia C: marcação manual aguardando aprovação → aguardando aprovação;
- hoje: sem marcação.

1. Entrar como o colaborador → primeira tela mostra "3 dias com pendência" (hoje não conta).
2. Tocar no aviso → histórico com A (Incompleto), B (Sem marcação), C (Aguardando aprovação).
3. Entrar como responsável → painel de pendências lista A como "Incompleto", B e C; filtro "Incompleto"
   mostra só A; hoje não aparece como sem marcação.
4. Visão de equipes → linha do colaborador indica "3 dias com pendência"; tocar abre as marcações dele
   filtradas com os mesmos 3 dias.
5. Aprovar a marcação de C (deixando o dia par) → aviso do colaborador passa a "2 dias com pendência".

Automatizado: `dotnet test` em `backend/` (DayIssues, filtros, painel, visão de equipes) e
`npx vitest run` em `frontend/`.

# Quickstart: Uma rota por página

Como verificar a feature localmente e em homologação. Sem variáveis de ambiente novas e sem migration.

## 1. Testes automatizados

```bash
# Frontend
cd frontend
npx tsc -b
npm test                 # inclui paths, legacy, matriz de acesso, páginas de formulário e a guarda de literais antigos
npm run build            # seguido de check:pwa (teto de 900 KiB, start_url /app?source=pwa, atalho /app?action=punch)
npm run lint

# Backend (links de e-mail, convite e senha)
dotnet test backend/Pontua.Tests
```

Busca de regressão (deve vir vazia fora de `routes/legacy.ts` e dos testes de legado):

```bash
grep -rnE "\"/(entrar|cadastro|convite|bem-vindo|empresas?/|empresa\"|contratar|conta\"|historico|aprovacoes|equipes/|esqueci-senha|redefinir-senha)" frontend/src --include=*.ts --include=*.tsx | grep -v -E "routes/legacy|__tests__/legacy"
grep -rnE "/(empresa/plano|entrar|esqueci-senha|convite/|redefinir-senha)" backend --include=*.cs --include=*.html --include=*.txt | grep -v -E "/(bin|obj)/"
```

## 2. Roteiro manual (homologação, `docker compose` via WSL)

Perfis: visitante, colaborador com ponto, gestor (ponto + equipes), responsável, pessoa sem empresa.

1. **Novos endereços**: abrir direto e recarregar cada rota da seção 1 do contrato com o perfil
   adequado — a mesma tela reaparece; perfis sem acesso recebem o tratamento de hoje.
2. **Raiz**: visitante no navegador vê a landing; com sessão, `/` vai para `/app`; app instalado sem
   sessão vai para `/login`.
3. **Login com destino**: sem sessão, abrir `/company/members`; entrar; voltar para `/company/members`.
4. **Abas**: gestor em `/app` → aba Equipes (`/app/teams`) → recarregar (continua) → voltar (Meu ponto).
5. **Legados**: abrir cada endereço antigo da seção 2 do contrato (incluindo
   `/redefinir-senha#token=...` de um e-mail real, `/convite/<token>` de um convite pendente,
   `/empresa/plano?contratar=pro&periodo=anual&origem=cadastro`, `/?aba=equipes&equipe=sem-equipe`) — o
   endereço final é o novo, o "voltar" não retorna ao antigo, e a ação funciona.
6. **Formulários**: para cada página de formulário — abrir pela origem, recarregar, voltar, concluir
   (mesmo toast e lista atualizada), abrir por link direto e cancelar (volta à origem natural),
   abrir sem permissão.
7. **Pagamento (Sandbox)**: trocar de plano com PIX → endereço vira `/company/plan/payments/<id>` →
   recarregar mostra a mesma cobrança (nenhuma nova na lista); com cartão, conferir que número,
   validade e código não aparecem na barra de endereço nem no histórico; recarregar no meio do
   formulário de cartão limpa os campos.
8. **E-mails**: disparar convite, redefinição de senha e um aviso de cobrança (log do provedor de
   e-mail em `log`) — os links usam `/invite/`, `/reset-password#token=` e `/company/plan`.
9. **PWA**: instalar o app; abrir pelo ícone (`/app?source=pwa`) e pelo atalho "Registrar ponto"
   (`/app?action=punch`); sem conexão, abrir `/history` e `/app` (funcionam) e `/company/plan`
   (aviso de sem conexão, como hoje). Um app instalado antes do deploy continua abrindo (raiz →
   `/app`/`/login`) e não pede reinstalação.

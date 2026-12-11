# Pontua no Kubernetes (DigitalOcean) — produção `https://pontua.site`

Cluster DOKS `do-nyc2-emagine-k8s`, namespace `pontua`. Tráfego: **Cloudflare** (TLS público,
proxy) → **Cloudflare Tunnel compartilhado** `emagine-k8s` (pods `cloudflared` no namespace
`cloudflared`, conexão de saída, sem IP público nem Load Balancer) → **ingress-nginx compartilhado**
(interno, Service ClusterIP, HTTP) → Services `pontua-api` (8080) e `pontua-web` (80). O banco de
dados é externo ao cluster.

| Pasta | Conteúdo | Quem aplica |
|---|---|---|
| [`bootstrap/`](bootstrap/) | namespace `pontua` e a credencial restrita da pipeline (ServiceAccount `pontua-deployer`) | admin do cluster, uma vez |
| [`pontua/`](pontua/) | recursos do projeto (Deployments, Services, Ingress, ConfigMap) via Kustomize | pipeline **Deploy Production** (`kubectl apply -k`) |

A entrada compartilhada (ingress-nginx e cloudflared) é infra do **cluster** e já existe; não é
mantida neste repositório.

Nenhum arquivo daqui contém credenciais. Os Secrets `pontua-api-secrets` e `ghcr-pull` são
criados pela pipeline a cada deploy a partir dos secrets do GitHub (seção [Secrets](#secrets)) —
nenhum Secret do projeto é criado à mão no cluster. O job
`manifests` da pipeline confere a cada execução que nenhum Secret com dados foi versionado. O token
do túnel (Secret `cloudflared-token`, namespace `cloudflared`) é credencial do cluster e não vai
para o GitHub do projeto.

## Arquitetura

```
cliente → Cloudflare (HTTPS, Always Use HTTPS, Redirect Rule do www)
        → túnel emagine-k8s → pods cloudflared
        → http://ingress-nginx-controller.ingress-nginx.svc.cluster.local:80
        → Ingress pontua (/api e /health → pontua-api:8080, / → pontua-web:80)
```

- Sem TLS no Ingress: o HTTPS termina na Cloudflare.
- A API recebe o IP real em `X-Forwarded-For` e `X-Forwarded-Proto: https`, e confia nesses
  headers (o Service é ClusterIP: só o ingress fala com ela).
- A Cloudflare corta requisições sem resposta por mais de ~100 s (erro 524).

## Secrets

Fonte única: os segredos da aplicação têm **o mesmo nome** no GitHub (produção) e no `.env` local
(homologação, ver `.env.example`). A pipeline lê `secrets.X`, que resolve o secret do environment
`production` e, na falta dele, o do repositório: os secrets novos podem ir em qualquer um dos dois
níveis, mas o recomendado é o environment `production` (os antigos estão no repositório e
continuam valendo). O passo **Validar secrets** falha antes de tocar no cluster, com o nome do que
falta e sem imprimir valores.

| Nome (GitHub e `.env` local) | Onde no GitHub | Obrigatoriedade | Destino no cluster | No `.env` local |
|---|---|---|---|---|
| `PONTUA_CONNECTION_STRING` | secret (repositório; ou environment `production`) | **obrigatório** | chave `ConnectionStrings__PontuaContext` de `pontua-api-secrets` (PostgreSQL ≥ 15) | — (montada no `docker-compose.yml` a partir de `POSTGRES_*`) |
| `PONTUA_JWT_SECRET` | secret (repositório; ou environment `production`) | **obrigatório**, ≥ 32 bytes | chave `Jwt__Secret` de `pontua-api-secrets` | `PONTUA_JWT_SECRET` (obrigatório) |
| `PONTUA_PAYMENT_API_KEY` | secret do environment `production` | opcional — sem ele a API sobe com o pagamento **desligado**; se existir, prefixo conforme `Asaas__Environment` do ConfigMap (Sandbox `$aact_hmlg_`, Production `$aact_prod_`) | chave `Asaas__ApiKey` de `pontua-api-secrets` (só se existir) | `PONTUA_HOMOLOG_PAYMENT_API_KEY` (opcional; vazio = pagamento desligado) |
| `PONTUA_PAYMENT_WEBHOOK_TOKEN` | secret do environment `production` | **obrigatório se** `PONTUA_PAYMENT_API_KEY` existir | chave `Asaas__WebhookToken` de `pontua-api-secrets` (só se existir) | `PONTUA_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` |
| `PONTUA_SECRET_ENCRYPTION_KEY` | secret do environment `production` | opcional — habilita o cartão salvo; se existir, 32 bytes em base64 (`openssl rand -base64 32`) | chave `Security__SecretEncryptionKey` de `pontua-api-secrets` (só se existir) | `PONTUA_HOMOLOG_SECRET_ENCRYPTION_KEY` (valor **diferente** do de produção) |
| `PONTUA_MAILERSEND_API_TOKEN` | secret (recomendado: environment `production`) | **obrigatório** quando `Email__Provider` do ConfigMap é `mailersend` (opcional com `log`) | chave `MailerSend__ApiToken` de `pontua-api-secrets` | `PONTUA_MAILERSEND_API_TOKEN` (opcional; vazio + `EMAIL_PROVIDER=log`) |
| `PONTUA_GOOGLE_CLIENT_ID` | **variable** (repositório ou environment `production`) | opcional | chave `Google__ClientId` de `pontua-api-secrets` e build arg `VITE_GOOGLE_CLIENT_ID` do PWA. Vazia: login com Google desabilitado (`POST /api/auth/google` → 404) e botão oculto; o deploy não falha | `PONTUA_GOOGLE_CLIENT_ID` (API e build arg do frontend) |
| `KUBECONFIG` | secret do environment `production` | obrigatório (infra da pipeline) | — (kubeconfig da ServiceAccount `pontua-deployer`, gerado no bootstrap) | — |
| `GHCR_PULL_USER` (variable ou secret) / `GHCR_PULL_TOKEN` | organização, repositório ou environment `production` | obrigatório (infra da pipeline) | Secret `ghcr-pull` (PAT classic só com `read:packages`) | — |

Para acrescentar um segredo: mesmo nome `PONTUA_*` no `.env.example`/`docker-compose.yml` e no
GitHub, e o par `Chave__DoNet:PONTUA_*` nos passos **Validar secrets** (se obrigatório) e
**Secrets do cluster** de `.github/workflows/deploy-prod.yml`.

Configuração não secreta (ConfigMap `pontua-api-env`): `ASPNETCORE_ENVIRONMENT=Production`,
`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, `Payment__Provider=asaas`, `Asaas__Environment=Production`,
`Email__Provider=mailersend`, `MailerSend__FromEmail=noreply@pontua.site` (a confirmar),
`MailerSend__FromName=Pontua` e `Database__MigrateOnStartup=true` — com 1 réplica as
migrations rodam no startup do pod (a `startupProbe` dá até 5 min). Antes de aumentar as réplicas,
mover as migrations para um `Job`. Domínio, CORS (`https://pontua.site`) e URL dos convites ficam em
`backend/Pontua.API/appsettings.Production.json`.

## Pagamento (secrets `PONTUA_PAYMENT_API_KEY`, `PONTUA_PAYMENT_WEBHOOK_TOKEN` e `PONTUA_SECRET_ENCRYPTION_KEY`)

Os três são **opcionais** e cada um só entra no Secret `pontua-api-secrets` se existir no GitHub.
Com `Payment__Provider=asaas` e sem `PONTUA_PAYMENT_API_KEY`, a API sobe com o pagamento
**desligado** (ações que cobram respondem `503 payment_unavailable`; ponto, leitura e downgrade
agendado seguem). Se a chave existir, o passo **Validar secrets** falha antes de tocar no cluster
(a versão anterior segue no ar) quando:

- o prefixo da chave não bate com `Asaas__Environment` do ConfigMap (`$aact_hmlg_…` com `Sandbox`,
  `$aact_prod_…` com `Production`) — a API também recusaria subir;
- falta `PONTUA_PAYMENT_WEBHOOK_TOKEN`;
- `PONTUA_SECRET_ENCRYPTION_KEY` existe mas não é 32 bytes em base64.

As mensagens citam só o nome do secret, nunca o valor.

| Secret no GitHub (environment `production`) | Chave no cluster | Valor |
|---|---|---|
| `PONTUA_PAYMENT_API_KEY` | `Asaas__ApiKey` | chave de API da conta do provedor no ambiente configurado em `Asaas__Environment` (Sandbox: começa com `$aact_hmlg_`; Produção: `$aact_prod_`) |
| `PONTUA_PAYMENT_WEBHOOK_TOKEN` | `Asaas__WebhookToken` | token de autenticação do aviso de pagamento (`openssl rand -hex 32`); o **mesmo** valor vai no campo *Token de autenticação* do webhook no painel do provedor, que o envia no header `asaas-access-token` |
| `PONTUA_SECRET_ENCRYPTION_KEY` | `Security__SecretEncryptionKey` | chave AES de 32 bytes em base64 (`openssl rand -base64 32`) que cifra o token do cartão salvo. **Sem ela, o cartão salvo fica desabilitado**. Trocá-la torna ilegíveis os cartões já salvos (os clientes precisam salvar de novo) |

> **Migração da 008.** Os nomes antigos `PONTUA_ASAAS_API_KEY` e `PONTUA_ASAAS_WEBHOOK_TOKEN`
> **não são mais lidos**. A pipeline recria `pontua-api-secrets` a cada deploy só com o que existe
> no GitHub: se o primeiro deploy da 008 rodar sem os secrets novos, as chaves `Asaas__*` saem do
> cluster e o pagamento em produção fica desligado. Cadastre os secrets novos **antes** desse
> deploy (mesmos valores dos antigos para chave e token) e apague os antigos só depois do primeiro
> deploy verde. O mesmo vale para um rollback para uma ref anterior à 008: aquela API exige
> `Asaas__ApiKey`/`Asaas__WebhookToken`, que agora vêm dos secrets `PONTUA_PAYMENT_*`.

**Cadastrar** (na raiz do repositório, com o `gh` autenticado; o `gh` lê o valor da entrada
padrão — sem eco no terminal e sem ficar no histórico do shell; mantenha as aspas, a chave começa
com `$`). Criar ou trocar estes secrets exige a autorização do responsável pela conta de pagamento:

```bash
read -rs PONTUA_PAYMENT_API_KEY && echo          # cole a chave de API e tecle Enter
printf '%s' "$PONTUA_PAYMENT_API_KEY" | gh secret set PONTUA_PAYMENT_API_KEY --env production
unset PONTUA_PAYMENT_API_KEY

openssl rand -hex 32                             # gera o token do webhook; copie-o para o painel
read -rs PONTUA_PAYMENT_WEBHOOK_TOKEN && echo    # cole o mesmo token e tecle Enter
printf '%s' "$PONTUA_PAYMENT_WEBHOOK_TOKEN" | gh secret set PONTUA_PAYMENT_WEBHOOK_TOKEN --env production
unset PONTUA_PAYMENT_WEBHOOK_TOKEN

printf '%s' "$(openssl rand -base64 32)" | gh secret set PONTUA_SECRET_ENCRYPTION_KEY --env production   # gera e grava sem exibir

gh secret list --env production                  # mostra só nomes e datas
```

**Webhook no painel do provedor** (Integrações → Webhooks, na conta do ambiente da chave), **em
cada ambiente** (Sandbox e Produção): o endereço do aviso de pagamento passou a ser
`https://pontua.site/api/webhooks/payments` (o antigo `/api/webhooks/asaas` deixou de existir na
008 — recadastre a URL), *Token de autenticação* = o mesmo valor de `PONTUA_PAYMENT_WEBHOOK_TOKEN`,
API v3, eventos de cobrança e de assinatura, fila ativa. Depois do deploy, conferir no painel que as
entregas respondem 200 (um aviso sem o header deve responder 401). Entre o deploy e o recadastro,
avisos para a URL antiga falham; o provedor os reenvia e a reconciliação cobre o intervalo.

- **Rotação** (chave ou token): atualizar o secret no GitHub com o mesmo bloco acima e rodar
  **Deploy Production** (pode ser com a ref atual e `skip_tests=true`). O deploy recria
  `pontua-api-secrets`, e o rollout sobe pods novos com os valores novos. Ao trocar o token,
  atualizar também o painel — entre a troca no painel e o fim do deploy, entregas podem ser
  recusadas com 401; o provedor as reenvia e a reconciliação cobre o intervalo.
  `PONTUA_SECRET_ENCRYPTION_KEY` **não** se rotaciona sem perder os cartões salvos.
- **Sandbox ↔ Produção**: no mesmo deploy, trocar `PONTUA_PAYMENT_API_KEY` no GitHub pela chave do
  outro ambiente **e** `Asaas__Environment` em `pontua/api-configmap.yaml` (via PR). Cadastrar o
  webhook (`/api/webhooks/payments`) na conta do ambiente novo. Com chave e ambiente divergentes o
  passo **Validar secrets** falha antes do apply.
- **Desligar o pagamento**: remover `PONTUA_PAYMENT_API_KEY` (e o token) do GitHub e rodar o deploy.
- Nunca colocar os valores em arquivo versionado; o job `manifests` da pipeline barra chaves de API
  de pagamento em `deploy/k8s/`.

## MailerSend (secret `PONTUA_MAILERSEND_API_TOKEN`)

> **Atenção — pré-requisito do deploy da 007 (emails).** Com `Email__Provider: "mailersend"` no
> ConfigMap, o passo **Validar secrets** falha antes de tocar no cluster se
> `PONTUA_MAILERSEND_API_TOKEN` não estiver no GitHub, e a versão anterior segue no ar. Para
> publicar sem o token, troque temporariamente `Email__Provider` para `"log"` (os emails só são
> registrados no log da API).

| Secret no GitHub | Chave no cluster | Valor |
|---|---|---|
| `PONTUA_MAILERSEND_API_TOKEN` | `MailerSend__ApiToken` | token de API da MailerSend (começa com `mlsn.`), com permissão de envio de email no domínio do remetente |

Configuração não secreta no ConfigMap (`pontua/api-configmap.yaml`): `Email__Provider`,
`MailerSend__FromEmail` (precisa ser de um domínio **verificado** na MailerSend — o valor atual
`noreply@pontua.site` é placeholder a confirmar) e `MailerSend__FromName`. Opcionais, com padrão
no código: `MailerSend__ApiUrl` e `MailerSend__TimeoutSeconds`.

**Cadastrar** (na raiz do repositório, com o `gh` autenticado; valor lido da entrada padrão, sem
eco e sem histórico):

```bash
read -rs PONTUA_MAILERSEND_API_TOKEN && echo   # cole o token da MailerSend e tecle Enter
printf '%s' "$PONTUA_MAILERSEND_API_TOKEN" | gh secret set PONTUA_MAILERSEND_API_TOKEN --env production
unset PONTUA_MAILERSEND_API_TOKEN
gh secret list --env production
```

- **Rotação**: gerar outro token na MailerSend, atualizar o secret com o bloco acima, rodar
  **Deploy Production** (ref atual, `skip_tests=true`) e só então revogar o token antigo.
- Nunca colocar o token em arquivo versionado; o job `manifests` barra o padrão `mlsn.` em
  `deploy/k8s/`.

## Bootstrap (admin, uma vez)

Requer `kubectl` na máquina do admin, com o kubeconfig **de admin** do cluster. Esse kubeconfig
nunca vai para o GitHub nem para o repositório.

1. **Pré-requisitos**:
   - liberar o cluster no firewall do banco (Managed DB: *Trusted sources*), se for o caso;
   - **anotar o IP do servidor atual** no registro A/AAAA de `pontua.site` (para a reversão);
   - conferir a infra compartilhada: `kubectl -n ingress-nginx get deploy` e
     `kubectl -n cloudflared get pods` (2/2 Running).
2. **Namespace e credencial da pipeline** (gere o kubeconfig num diretório temporário fora do
   repositório):

   ```bash
   kubectl apply -f deploy/k8s/bootstrap/namespace.yaml
   kubectl apply -f deploy/k8s/bootstrap/deployer-rbac.yaml
   umask 077
   deploy/k8s/bootstrap/make-kubeconfig.sh > "$TMP/pontua-deployer.kubeconfig"
   KUBECONFIG="$TMP/pontua-deployer.kubeconfig" kubectl auth can-i create deployments -n pontua   # yes
   KUBECONFIG="$TMP/pontua-deployer.kubeconfig" kubectl auth can-i get pods -n kube-system          # no
   gh secret set KUBECONFIG --env production < "$TMP/pontua-deployer.kubeconfig"
   rm -f "$TMP/pontua-deployer.kubeconfig"
   ```

   Cadastrar também os demais secrets no GitHub (seção [Secrets](#secrets)), inclusive os de
   pagamento, se for ligar o pagamento (seção [Pagamento](#pagamento-secrets-pontua_payment_api_key-pontua_payment_webhook_token-e-pontua_secret_encryption_key)) e o
   da MailerSend (seção [MailerSend](#mailersend-secret-pontua_mailersend_api_token)).

## Deploy

Actions → **Deploy Production** → `ref` = `main` (ou uma tag). A pipeline roda os testes, publica
as imagens `ghcr.io/emaginebr/pontua-api` e `pontua-web` com a tag `sha-<commit>`, cria os
Secrets do cluster, aplica `deploy/k8s/pontua` e espera o rollout. Conferir com
`kubectl -n pontua get deploy,pods,ingress`.

Pela linha de comando (inclusive de um branch ainda não mergeado):

```bash
gh workflow run deploy-prod.yml --ref <branch> -f ref=<branch>
```

## Troca da origem na Cloudflare

1. **Validar por dentro** antes da troca, com um pod temporário (sem `--rm`, que perde linhas da
   saída):

   ```bash
   kubectl -n pontua run routecheck --restart=Never --image=curlimages/curl:8.17.0 --command -- sh -c \
     "curl -s -H Host:pontua.site -H X-Forwarded-Proto:https http://ingress-nginx-controller.ingress-nginx.svc.cluster.local/healthz"
   kubectl -n pontua wait --for=jsonpath='{.status.phase}'=Succeeded pod/routecheck --timeout=90s
   kubectl -n pontua logs routecheck
   kubectl -n pontua delete pod routecheck
   ```

2. **www**: verificar **antes** da troca quem faz hoje o redirect `www` → `pontua.site`. Se for o
   servidor antigo, criar na Cloudflare: Rules → Redirect Rules, Request URL
   `https://www.pontua.site/*` → `https://pontua.site/${1}`, 301, preservando a query string (o
   registro do `www` precisa estar proxied); e SSL/TLS → Edge Certificates → **Always Use HTTPS**
   ligado. O `www` não entra no túnel nem no Ingress.
3. **Troca** (alguns segundos fora do ar):
   - Cloudflare → DNS da zona: apagar o registro A/AAAA de `pontua.site` (IP anotado no bootstrap);
   - Zero Trust → Networks → Tunnels → `emagine-k8s` → **Add route → Published application**:
     hostname `pontua.site`, Service `HTTP` `ingress-nginx-controller.ingress-nginx.svc.cluster.local:80`;
   - conferir o CNAME `pontua.site` → `<id-do-túnel>.cfargotunnel.com` (proxied); se o painel não o
     criar, criar à mão.
4. **Confirmar que o tráfego chega ao cluster**: o log do ingress deve mostrar o IP público real
   dos clientes (`kubectl -n ingress-nginx logs deploy/ingress-nginx-controller --since=2m | grep pontua.site`).
   Resposta com `server: cloudflare` não prova nada: compare com uma rota cujo conteúdo é diferente
   no servidor antigo. Se a API registrar um IP `10.109.x.x` (pod do cloudflared), o real-ip do
   ingress não está valendo.
5. Rodar o roteiro de validação funcional do projeto (login, fluxos principais, dados).

**Reverter a troca**: remover a rota de `pontua.site` no túnel (e o CNAME, se ficar) e recriar o
registro A/AAAA (proxied) com o IP anotado. O efeito é quase imediato.

## Desligar o ambiente antigo

Só depois da troca validada: parar os containers antigos, retirar encaminhamentos do projeto em
proxies de outros servidores e remover do GitHub os secrets do deploy antigo (ex.: SSH).

## Operação

| Ação | Como |
|---|---|
| Deploy | Actions → Deploy Production (`ref`) |
| Rollback rápido | Deploy Production com a tag anterior e `skip_tests=true` (a imagem já existe, o build é pulado) |
| Rollback de emergência | `kubectl -n pontua rollout undo deployment/pontua-api` (e `pontua-web`) |
| Logs | `kubectl -n pontua logs deploy/pontua-api --tail=200 -f` |
| Status | `kubectl -n pontua get deploy,pods,ingress -o wide` / `kubectl -n pontua describe pod <pod>` |
| Túnel | `kubectl -n cloudflared logs deploy/cloudflared --tail=50` (erro 1033 na Cloudflare = túnel sem conector) |
| Rotacionar chave/token de pagamento, token da MailerSend (ou outro secret `PONTUA_*`) | atualizar o secret no GitHub (`gh secret set … --env production`, seções Pagamento/MailerSend) e rodar Deploy Production (ref atual, `skip_tests=true`) |
| Rotacionar a credencial da pipeline | apagar o Secret `pontua-deployer-token`, reaplicar `bootstrap/deployer-rbac.yaml`, gerar outro kubeconfig e atualizar o secret `KUBECONFIG` |

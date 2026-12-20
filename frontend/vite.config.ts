import { defineConfig } from "vitest/config";
import { loadEnv } from "vite";
import type { Plugin, Rollup } from "vite";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import { VitePWA } from "vite-plugin-pwa";

/** `--pt-surface` (barras superior/inferior brancas) — docs/design/DESIGN_DIRECTION.md §8 */
const THEME_COLOR = "#FFFFFF";
/** `--pt-bg` (splash sem "piscar" ao abrir) — docs/design/DESIGN_DIRECTION.md §8 */
const BACKGROUND_COLOR = "#F3F6F9";

/** API de homolog (research R-15); sobrescrevível por VITE_DEV_API_PROXY */
const DEFAULT_DEV_API_PROXY = "http://localhost:5080";

/**
 * Telas que só funcionam com conexão e ficam fora do precache (teto de 900 KiB): landing,
 * plano/pagamento (005), contratação (006), os passos do assistente de cadastro, as telas de
 * recuperação de senha (007). Os componentes de pagamento (cartão, PIX, boleto — 008) vão junto,
 * alcançáveis só pela `PlanPage` e pelo passo 5 do cadastro.
 */
const ONLINE_ONLY_PAGES: RegExp[] = [
  /\/src\/pages\/LandingPage\.tsx$/,
  /\/src\/pages\/PlanPage\.tsx$/,
  /\/src\/pages\/ContractPlanPage\.tsx$/,
  /\/src\/pages\/signup\/Step\w+\.tsx$/,
  // Recuperação de senha (007, US2)
  /\/src\/pages\/(ForgotPassword|ResetPassword)Page\.tsx$/,
  // Aceite de convite (009, R-08): consulta e aceita o convite na API, só com conexão
  /\/src\/pages\/InvitePage\.tsx$/,
  // Endereços antigos (009, R-02/R-08): o redirecionamento e a tabela (também importada sob demanda
  // pelo login para traduzir `pontua:returnTo`); a raiz `/?aba=`/`?acao=` fica na casca
  // (`routes/legacyEntry.ts`)
  /\/src\/routes\/(LegacyRedirect\.tsx|legacy\.ts)$/,
  // 012 (components.md §23): "Justificar dia" em página própria, com o `JustifyDayForm` e os textos
  // só dele (`i18n/justificativa.ts`); o botão que abre a rota fica desabilitado offline e, sem o
  // chunk, a rota mostra `JustifyDayUnavailable` (routes.tsx)
  /\/src\/pages\/JustifyDayPage\.tsx$/,
  // Modais de gestão que só funcionam com conexão (gerar convite, incluir colaboradores/gerente na
  // equipe): o botão que os abre fica desabilitado offline. Carregados sob demanda por
  // `components/lazyModals.ts` (fix precache: 011 passou o teto de 900 KiB). Fix precache da 012
  // (901 KiB): "Nova equipe"/"Renomear equipe" (`TeamFormModal`) e arquivar/excluir cargo
  // (`PositionArchiveModals`), também com os botões desabilitados offline. Fix precache da 013
  // (906 KiB): "Trocar cargo" (`ChangePositionModal`) e incluir/corrigir marcação no Histórico
  // (`ManualPunchModal`), botões também desabilitados offline. Fix precache com folga (900,2 KiB
  // no Docker): "Excluir equipe" (`DeleteTeamModal`, botão desabilitado offline, por
  // `lazyModals.ts`) e o editor de jornada (`ScheduleEditor`, por `LazyScheduleEditor.tsx` —
  // salvar a jornada fica desabilitado offline; o resumo e o histórico seguem do cache)
  /\/src\/components\/(NewInvitationModal|MemberPickerModal|RemoveJustificationModal|RejectJustificationModal|TeamFormModal|PositionArchiveModals|ChangePositionModal|ManualPunchModal|DeleteTeamModal|ScheduleEditor)\.tsx$/,
  // 012: serviço de justificativa (só com conexão), por `Services/loadJustificationService.ts`
  /\/src\/Services\/justificationService\.ts$/,
  // 014 (components.md §24): feriados e regiões só com conexão. As telas levam junto o serviço, os
  // providers locais (`HolidayProvider`/`RegionProvider`, fora do `main.tsx`), os hooks e os textos
  // `i18n/feriados` — nada disso é importado pela casca. Sem o chunk, `FeriadosUnavailable`.
  /\/src\/pages\/(HolidaysPage|HolidayFormPage|RegionsPage|RegionFormPage)\.tsx$/,
  // Textos só das ações de gestão/convite com conexão (`i18n/gestao.ts`, importado só pelos modais
  // acima, pelo aceite de convite e pelo cadastro) saem sozinhos pelo `onlineOnlyChunksPlugin`
];

/**
 * Código de cobrança/pagamento (005/008), usado só pela `PlanPage` e pelo `StepPayment` (inclui o
 * `BillingContext` e os services, registrados nessas duas telas, não em `main.tsx`). O Rollup o
 * põe em chunks compartilhados com nome sorteado (ex.: `ProrationSummary-*`), então a barreira não
 * depende de nome: o `onlineOnlyChunksPlugin` falha o build se algum destes módulos cair num chunk
 * alcançável pela casca (precache). Não usar `manualChunks` aqui: o Rollup arrasta React/i18next
 * para o chunk manual e a casca inteira passa a importá-lo.
 */
const PAYMENT_MODULES =
  /\/src\/(?:Contexts\/BillingContext|Services\/(?:billing|payment)Service|hooks\/(?:useBilling|usePaymentStatus|useSavedCard)|utils\/(?:cardRules|cardDisplay|payment)|i18n\/pagamento(?:\.pt-BR\.json)?|components\/(?:BillingProfileForm|BoletoPanel|CardCheckout|CardName|CreditCardForm|PaymentMethodPicker|PaymentModeNotice|PaymentStatusBadge|PaymentSteps|PixPanel|ProrationSummary|SavedCardOption))(?:\.tsx?)?$/;

/** Chunks alcançáveis só pelas telas de `ONLINE_ONLY_PAGES` (preenchido no build). */
const onlineOnlyChunks = new Set<string>();

/**
 * Feature 007 (T012): além das telas acima, tira do precache os chunks compartilhados **só** entre
 * elas (ex.: componentes de pagamento usados pela `PlanPage` e pelo passo 5 do cadastro, textos
 * `cadastro`, ícones). Percorre os imports a partir da entrada sem atravessar essas telas: o que
 * não for alcançado só serve a elas e é baixado com conexão (guardado pelo cache HTTP, nome com
 * hash). Um chunk usado também por tela da casca continua no precache.
 */
const onlineOnlyChunksPlugin = (): Plugin => ({
  name: "pontua-online-only-chunks",
  apply: "build",
  generateBundle(_options, bundle) {
    const chunks = Object.values(bundle).filter((item): item is Rollup.OutputChunk => item.type === "chunk");
    const byFile = new Map(chunks.map((chunk) => [chunk.fileName, chunk]));
    const isOnlineOnlyPage = (chunk: Rollup.OutputChunk): boolean => {
      const facade = chunk.facadeModuleId?.replace(/\\/g, "/") ?? "";
      return ONLINE_ONLY_PAGES.some((pattern) => pattern.test(facade));
    };
    const reachable = new Set<string>();
    const pending = chunks.filter((chunk) => chunk.isEntry).map((chunk) => chunk.fileName);
    while (pending.length > 0) {
      const fileName = pending.pop();
      const chunk = fileName ? byFile.get(fileName) : undefined;
      if (!chunk || reachable.has(chunk.fileName) || isOnlineOnlyPage(chunk)) continue;
      reachable.add(chunk.fileName);
      pending.push(...chunk.imports, ...chunk.dynamicImports);
    }
    // Feature 008: nenhum módulo de pagamento pode ir para a casca (precache), seja qual for o nome
    // do chunk. Se cair, o build falha em vez de pôr pagamento no aparelho.
    const leaks = chunks
      .filter((chunk) => reachable.has(chunk.fileName))
      .flatMap((chunk) =>
        chunk.moduleIds
          .map((id) => id.replace(/\\/g, "/"))
          .filter((id) => PAYMENT_MODULES.test(id))
          .map((id) => `${id.slice(id.lastIndexOf("/src/") + 1)} em ${chunk.fileName}`),
      );
    if (leaks.length > 0) {
      this.error(`Código de pagamento na casca (precache): ${leaks.join(", ")}. Ver PAYMENT_MODULES.`);
    }
    onlineOnlyChunks.clear();
    chunks.filter((chunk) => !reachable.has(chunk.fileName)).forEach((chunk) => onlineOnlyChunks.add(chunk.fileName));
  },
});

// https://vite.dev/config/ — o bloco `test` é lido pelo Vitest
export default defineConfig(({ mode }) => {
  // Lê VITE_DEV_API_PROXY tanto do ambiente do processo quanto de .env/.env.local
  const env = { ...loadEnv(mode, process.cwd(), "VITE_"), ...process.env };
  const devApiProxy = env.VITE_DEV_API_PROXY || DEFAULT_DEV_API_PROXY;

  return {
    plugins: [
      react(),
      tailwindcss(),
      onlineOnlyChunksPlugin(),
      // research R-14: SW com precache só da casca; registro feito pelo app
      // (`virtual:pwa-register/react` no aviso "Nova versão disponível"); em dev não há SW.
      VitePWA({
        registerType: "prompt",
        injectRegister: false,
        strategies: "generateSW",
        devOptions: { enabled: false },
        // Os PNGs de `public/` já entram pelo `globPatterns` (evita entradas duplicadas)
        includeManifestIcons: false,
        workbox: {
          // Casca: JS/CSS (traduções vão no JS), HTML, fontes e ícones
          globPatterns: ["**/*.{js,css,html,svg,png,ico,webp,woff2}"],
          globIgnores: [
            "**/node_modules/**/*",
            // Imagem de compartilhamento só serve para crawlers
            "og-image.png",
            // As telas usam as versões reduzidas de src/assets/ (logo*.webp, com hash em /assets/)
            "logo.png",
            "logo-symbol.png",
            // Ícones que o navegador/SO baixa sozinho na instalação (com rede); o app não os exibe
            // em nenhuma tela (nenhum `src/` os importa). Os 192 px, o ícone do atalho e o
            // favicon.svg saíram na feature 004 para manter o precache abaixo do teto de 900 KiB
            // (check:pwa): o SO guarda os ícones ao instalar e a aba sem rede só perde o favicon.
            "icon-any-512.png",
            "icon-maskable-512.png",
            "icon-any-192.png",
            "icon-maskable-192.png",
            "shortcut-punch-96.png",
            "apple-touch-icon.png",
            "favicon.ico",
            "favicon-32.png",
            "favicon.svg",
            // Subconjunto vietnamita da fonte: nenhum texto do app usa (pt-BR cabe em latin/latin-ext)
            "assets/*-vietnamese-*.woff2",
            // Subconjunto latin-ext: o pt-BR (á, ç, ã, õ, ê…) está todo no subconjunto latin; só nomes
            // com letras de outras línguas (ex.: "Ł", "ő") usariam este arquivo, baixado com rede e
            // guardado pelo cache HTTP. Saiu no adendo de cargos da 004 para manter o teto de 900 KiB.
            "assets/*-latin-ext-*.woff2",
            // Landing pública (`/` sem sessão): só para o visitante com conexão no navegador — o PWA
            // instalado sem sessão vai direto a `/login`, e sem rede o app cai no login. Fica fora
            // do precache para não pesar na casca (teto de 900 KiB); baixada sob demanda e guardada
            // pelo cache HTTP (nome com hash). Os textos dela vão junto (src/i18n/landing.pt-BR.json).
            "assets/LandingPage-*.js",
            // Plano e pagamento (features 004/005): a tela só funciona com conexão (sem cache) e
            // nada de pagamento fica no aparelho. Inclui os componentes de pagamento e os textos
            // `pagamento` (src/i18n/pagamento.pt-BR.json). Sem rede e sem o chunk, a rota mostra
            // `PlanPageUnavailable` (routes.tsx); com rede, baixada e guardada pelo cache HTTP.
            "assets/PlanPage-*.js",
            // Contratação a partir do cadastro (feature 006): `/subscribe` e o cartão "Plano escolhido"
            // (cadastro, login, nova empresa) com os textos `contratacao` (src/i18n/contratacao.pt-BR.json).
            // Só servem a quem chegou pela landing, com conexão; sem o chunk, o cartão não aparece
            // (LazyChosenPlanCard) e `/subscribe` mostra o aviso offline do plano.
            "assets/ContractPlanPage-*.js",
            "assets/ChosenPlanCard-*.js",
            "assets/contratacao-*.js",
            // Aviso de contratação pendente/adiada (Home e /company, só o responsável). Só o corpo e
            // os textos ficam de fora; a decisão de exibir (PlanIntentNoticeSlot) está na casca.
            // Offline sem o chunk no cache HTTP, o aviso não aparece (a PlanPage exige conexão).
            "assets/PlanIntentNotice-*.js",
            // Logo dos emails (feature 007): servida a clientes de email, nenhuma tela usa
            "email-logo.png",
          ],
          // Feature 007: chunks alcançáveis só por telas que exigem conexão (`onlineOnlyChunksPlugin`)
          manifestTransforms: [
            (entries) => ({
              manifest: entries.filter((entry) => !onlineOnlyChunks.has(entry.url)),
              warnings: [],
            }),
          ],
          // Chunks da contratação (feature 006, REVIEW S1): fora do precache (teto de 900 KiB), mas
          // guardados no primeiro uso para que o aviso de contratação e o cartão "Plano escolhido"
          // continuem disponíveis offline. Nome com hash: a entrada nova substitui a antiga pelo
          // limite de entradas. A `ContractPlanPage` e a `PlanPage` continuam só com conexão.
          runtimeCaching: [
            {
              urlPattern: /\/assets\/(?:PlanIntentNotice|ChosenPlanCard|contratacao)-[^/]+\.js$/,
              handler: "StaleWhileRevalidate",
              options: {
                cacheName: "pontua-contratacao",
                expiration: { maxEntries: 12 },
              },
            },
          ],
          navigateFallback: "/index.html",
          // Rotas do backend na mesma origem nunca são servidas pelo SW
          navigateFallbackDenylist: [/^\/api\//, /^\/health/, /^\/swagger/],
          cleanupOutdatedCaches: true,
        },
        manifest: {
          id: "/",
          name: "Pontua",
          short_name: "Pontua",
          // Texto do manifest definido pelo design (DESIGN_DIRECTION §8)
          description: "Registre seu ponto e acompanhe suas horas.",
          lang: "pt-BR",
          dir: "ltr",
          // Feature 009 (contracts/ui-routes.md §3): abre direto na tela inicial `/app`; o `id`
          // continua `/` (mudar o `id` faria o navegador tratar como outro app e perder a instalação)
          start_url: "/app?source=pwa",
          scope: "/",
          display: "standalone",
          display_override: ["standalone"],
          orientation: "portrait",
          theme_color: THEME_COLOR,
          background_color: BACKGROUND_COLOR,
          categories: ["business", "productivity"],
          // Ícones gerados pelo ux-designer (T005)
          icons: [
            { src: "/icon-any-192.png", sizes: "192x192", type: "image/png", purpose: "any" },
            { src: "/icon-any-512.png", sizes: "512x512", type: "image/png", purpose: "any" },
            { src: "/icon-maskable-192.png", sizes: "192x192", type: "image/png", purpose: "maskable" },
            { src: "/icon-maskable-512.png", sizes: "512x512", type: "image/png", purpose: "maskable" },
          ],
          shortcuts: [
            {
              name: "Registrar ponto",
              short_name: "Registrar",
              description: "Abrir o app pronto para registrar o ponto",
              url: "/app?action=punch",
              icons: [{ src: "/shortcut-punch-96.png", sizes: "96x96", type: "image/png" }],
            },
          ],
        },
      }),
    ],
    server: {
      port: 5173,
      // research R-15: em dev a API fica na mesma origem via proxy
      proxy: {
        "/api": { target: devApiProxy, changeOrigin: true },
        "/health": { target: devApiProxy, changeOrigin: true },
      },
    },
    test: {
      environment: "jsdom",
      setupFiles: "./src/test/setup.ts",
      globals: true,
      css: false,
      testTimeout: 15000,
    },
  };
});

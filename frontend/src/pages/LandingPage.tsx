// Primeiro import: registra o namespace `landing` antes de qualquer componente da landing renderizar
import "../i18n/landing";
import { useEffect } from "react";
import { useTranslation } from "react-i18next";
import { FeatureGrid } from "../components/landing/FeatureGrid";
import { FinalCta } from "../components/landing/FinalCta";
import { LandingFooter } from "../components/landing/LandingFooter";
import { LandingHeader } from "../components/landing/LandingHeader";
import { LandingHero } from "../components/landing/LandingHero";
import { PricingSection } from "../components/landing/PricingSection";
import { SkipLink } from "../components/SkipLink";

/**
 * Landing pública (`/` sem sessão — components.md §14, mockup landing.html): cabeçalho fixo →
 * `main#conteudo` [hero → "Como funciona" → Planos → chamada final] → rodapé. Sem `AppShell`.
 * Fora do PWA instalado; carregada sob demanda (chunk fora do precache — ver `vite.config.ts`),
 * com os próprios textos (`src/i18n/landing.pt-BR.json`, fora do `pt-BR.json` principal).
 */
const LandingPage = () => {
  const { t } = useTranslation();

  useEffect(() => {
    document.title = t("landing:documentTitle");
  }, [t]);

  return (
    <div className="flex min-h-dvh min-w-0 flex-col bg-bg">
      <SkipLink />
      <LandingHeader />
      <main id="conteudo" tabIndex={-1}>
        <LandingHero />
        <FeatureGrid />
        <PricingSection />
        <FinalCta />
      </main>
      <LandingFooter />
    </div>
  );
};

export default LandingPage;

import { useTranslation } from "react-i18next";
import { ErrorState } from "./ErrorState";
import { PageHeader } from "./PageHeader";

export interface FeriadosUnavailableProps {
  /** Área da rota: título "Feriados" ou "Regiões" (textos da casca, `empresa:hub.shortcuts`) */
  area: "holidays" | "regions";
}

/**
 * Rotas de feriados/regiões sem conexão quando o chunk da tela ainda não foi baixado (feature 014,
 * components.md §24 — ficam fora do precache, só funcionam com conexão). Cópia de
 * `JustifyDayUnavailable`: "Tentar de novo" recarrega o app para baixar a tela.
 */
export const FeriadosUnavailable = ({ area }: FeriadosUnavailableProps) => {
  const { t } = useTranslation();
  return (
    <>
      <PageHeader title={t(`empresa:hub.shortcuts.${area}.title`)} />
      <ErrorState message={t("erros:rede")} onRetry={() => window.location.reload()} />
    </>
  );
};

export default FeriadosUnavailable;

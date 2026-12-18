import { useTranslation } from "react-i18next";
import { ErrorState } from "./ErrorState";
import { PageHeader } from "./PageHeader";

/**
 * Rota "Justificar dia" sem conexão quando o chunk da `JustifyDayPage` ainda não foi baixado (fica
 * fora do precache — justificar só funciona com conexão, feature 012). "Tentar de novo" recarrega o
 * app para baixar a tela.
 */
export const JustifyDayUnavailable = () => {
  const { t } = useTranslation();
  return (
    <>
      <PageHeader title={t("justificativa:actions.justify")} />
      <ErrorState message={t("erros:rede")} onRetry={() => window.location.reload()} />
    </>
  );
};

export default JustifyDayUnavailable;

import { useTranslation } from "react-i18next";
import { CloudOff, RefreshCw } from "lucide-react";
import { paths } from "../routes/paths";
import { Button } from "./Button";
import { PageHeader } from "./PageHeader";

/**
 * `/company/plan` sem conexão quando o chunk da `PlanPage` ainda não foi baixado: o chunk fica
 * fora do precache (plano e pagamento só funcionam com conexão — feature 005), então mostra o
 * mesmo aviso da página offline; "Tentar de novo" recarrega o app para baixar a tela.
 */
export const PlanPageUnavailable = () => {
  const { t } = useTranslation();
  return (
    <>
      <PageHeader title={t("plano:title")} backTo={paths.company()} backLabel={t("empresa:title")} />
      <div className="flex flex-col items-center gap-3 px-4 py-8 text-center">
        <span className="grid size-[72px] place-items-center rounded-full bg-offline-soft text-offline">
          <CloudOff aria-hidden="true" className="size-10" strokeWidth={1.75} />
        </span>
        <h2 className="text-title-sm text-text">{t("plano:page.offlineTitle")}</h2>
        <p className="max-w-prose text-body-sm text-muted">{t("plano:page.offlineText")}</p>
        <Button
          variant="secondary"
          className="mt-1"
          onClick={() => window.location.reload()}
          icon={<RefreshCw aria-hidden="true" className="size-5" />}
        >
          {t("comum:retry")}
        </Button>
      </div>
    </>
  );
};

export default PlanPageUnavailable;

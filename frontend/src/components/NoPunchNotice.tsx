import { Link } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import { Building2, History, TimerOff } from "lucide-react";
import { useCompany } from "../hooks/useCompany";
import { paths } from "../routes/paths";
import { cn } from "../utils/cn";
import { buttonClasses } from "./buttonStyles";
import { PageHeader } from "./PageHeader";

export interface NoPunchNoticeProps {
  className?: string;
}

/**
 * Tela principal de quem não registra ponto e não gerencia equipes (components.md §12.8,
 * FR-026; mockup home.html variante 8): ícone `TimerOff`, `h1` "Seu cargo não registra ponto",
 * empresa e cargo vigentes e atalhos para Histórico e Empresa.
 */
export const NoPunchNotice = ({ className }: NoPunchNoticeProps) => {
  const { t } = useTranslation();
  const { activeCompany, activeSummary } = useCompany();
  const company = activeCompany?.name ?? activeSummary?.name ?? "";
  const position = activeSummary?.positionName ?? null;

  return (
    <section
      className={cn(
        "mx-auto mt-4 flex w-full max-w-form flex-col items-center gap-3 rounded-card border border-separator bg-surface px-5 py-8 text-center shadow-sm",
        className,
      )}
    >
      <span aria-hidden="true" className="grid size-18 place-items-center rounded-full bg-exempt-soft text-exempt">
        <TimerOff className="size-10" />
      </span>
      <div className="w-full">
        <PageHeader
          title={t("ponto:noPunch.title")}
          centered
          className="mb-0"
          subtitle={
            <span className="block text-body text-muted">
              {position ? (
                <Trans
                  t={t}
                  i18nKey="ponto:noPunch.text"
                  values={{ company, position }}
                  components={{ strong: <strong className="font-bold text-text" /> }}
                />
              ) : (
                t("ponto:noPunch.textNoPosition", { company })
              )}
            </span>
          }
        />
      </div>
      <div className="mt-1 flex w-full flex-col gap-2 lg:flex-row">
        <Link to={paths.history()} className={buttonClasses({ variant: "secondary", fullWidth: true, className: "lg:flex-1" })}>
          <History aria-hidden="true" className="size-5" />
          {t("ponto:noPunch.history")}
        </Link>
        <Link to={paths.company()} className={buttonClasses({ variant: "secondary", fullWidth: true, className: "lg:flex-1" })}>
          <Building2 aria-hidden="true" className="size-5" />
          {t("ponto:noPunch.company")}
        </Link>
      </div>
      <p className="text-caption text-muted">{t("ponto:noPunch.help")}</p>
    </section>
  );
};

export default NoPunchNotice;

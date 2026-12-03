import { useTranslation } from "react-i18next";
import { CircleAlert, TriangleAlert } from "lucide-react";
import type { CompanyPlanSummary } from "../types/plan";
import { cn } from "../utils/cn";
import { PlanUsage } from "./PlanUsage";
import { UpgradeLink } from "./UpgradeLink";

export interface OverLimitBannerProps {
  plan: CompanyPlanSummary;
  className?: string;
}

/**
 * Aviso de limite excedido para o responsável em `/empresa` (components.md §13.5, FR-013): a
 * empresa continua funcionando; só novos cadastros ficam bloqueados. `role="status"`, não
 * dispensável. Visual do `Notice` `warning` com padding 14/16 e `rounded-card`.
 */
export const OverLimitBanner = ({ plan, className }: OverLimitBannerProps) => {
  const { t } = useTranslation();
  const { limits, usage } = plan;
  const teamsNotAllowed = limits.maxTeams === 0 && usage.teams > 0;
  const teamsOver = limits.maxTeams !== null && limits.maxTeams > 0 && usage.teams > limits.maxTeams;
  const membersOver = limits.maxMembers !== null && usage.members > limits.maxMembers;
  // Adendo de cargos: só com o dado novo (cache antigo não traz `maxPositions`/`positions`)
  const maxPositions = limits.maxPositions ?? null;
  const positionsUsed = usage.positions ?? 0;
  const positionsOver = maxPositions !== null && positionsUsed > maxPositions;

  return (
    <div role="status" className={cn("flex items-start gap-2.5 rounded-card bg-warning-soft px-4 py-3.5", className)}>
      <TriangleAlert aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-warning" />
      <div className="flex min-w-0 flex-1 flex-col gap-2">
        <p className="text-body font-bold text-text">{t("plano:overLimit.title", { plan: plan.name })}</p>
        {membersOver && <PlanUsage kind="members" used={usage.members} limit={limits.maxMembers} showBar={false} />}
        {teamsOver && <PlanUsage kind="teams" used={usage.teams} limit={limits.maxTeams} showBar={false} />}
        {teamsNotAllowed && (
          // Mesmo tratamento da linha "acima do limite" do PlanUsage (REVIEW T050, A-2)
          <div role="group" aria-label={t("plano:usage.teamsNotAllowedLabel", { count: usage.teams, plan: plan.name })}>
            <p aria-hidden="true" className="flex flex-wrap items-center gap-x-1.5 text-body-sm font-semibold text-text tabular-nums">
              <CircleAlert aria-hidden="true" className="size-4 shrink-0 text-danger" />
              <span>{t("plano:usage.teamsCount", { count: usage.teams })}</span>
              <span className="font-[650] text-danger">{t("plano:usage.teamsNotAllowedState", { plan: plan.name })}</span>
            </p>
          </div>
        )}
        {/* Ordem fixa: colaboradores → equipes → cargos (components.md §13.5) */}
        {positionsOver && <PlanUsage kind="positions" used={positionsUsed} limit={maxPositions} showBar={false} />}
        <p className="text-body-sm text-muted">{t("plano:overLimit.text")}</p>
        <UpgradeLink canManage variant="button" className="mt-1" />
      </div>
    </div>
  );
};

export default OverLimitBanner;

import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { CalendarClock, ChevronRight, Hourglass, ShieldCheck } from "lucide-react";
import type { CollaboratorStatus } from "../types/team";
import { cn } from "../utils/cn";
import { Avatar } from "./Avatar";
import { DaySituationBadge } from "./DaySituationBadge";

export interface CollaboratorRowProps {
  /** Colaborador com a situação de hoje */
  item: CollaboratorStatus;
  /** Pontos do colaborador: `/teams/:teamId/members/:memberId` (`no-team` no grupo sem equipe) */
  href: string;
  /** É o próprio usuário: mostra "(você)" */
  isSelf: boolean;
  className?: string;
}

/** Grade das colunas ≥ 1024 (a mesma do cabeçalho visual da lista). */
export const COLLABORATOR_GRID = "lg:grid lg:grid-cols-[40px_minmax(0,1fr)_minmax(0,13rem)_minmax(0,9rem)_20px] lg:items-center";

/**
 * Linha-link do resumo da equipe (components.md §12.5): nome, cargo (+ "Gerente"), selo da
 * situação de hoje e pendências. Nome acessível único no link ("Bia Souza, Atendente, Em
 * jornada, 1 pendência"); o conteúdo visual fica `aria-hidden`. `noPunch` continua clicável.
 * Feature 011: "N dias com pendência" (janela de 30 dias); com dias, o `href` já vem filtrado.
 */
export const CollaboratorRow = ({ item, href, isSelf, className }: CollaboratorRowProps) => {
  const { t } = useTranslation();
  const position = item.position ?? t("equipes:picker.noPosition");
  const showPunches = item.daySituation === "working" || item.daySituation === "complete";
  const punches = t("equipes:row.punchesToday", { count: item.punchesToday });
  const pending = t("equipes:card.pending", { count: item.pendingPunches });
  // Feature 011 (FR-009): dias com pendência nos últimos 30 dias (sem dado antigo → 0)
  const hasPendingDays = item.pendingDays > 0;
  const pendingDays = t("equipes:row.pendingDays", { count: item.pendingDays });

  const label = [
    item.name,
    isSelf ? t("equipes:row.you") : null,
    position,
    item.isManager ? t("equipes:row.manager") : null,
    t(`equipes:situation.${item.daySituation}`),
    showPunches ? punches : null,
    item.pendingPunches > 0 ? pending : null,
    hasPendingDays ? pendingDays : null,
  ]
    .filter(Boolean)
    .join(", ");

  return (
    <Link
      to={href}
      aria-label={label}
      className={cn(
        "flex min-h-16 items-center gap-3 py-2.5 pr-3 pl-4 text-text no-underline hover:bg-surface-2 active:bg-surface-3",
        "focus-visible:-outline-offset-3",
        COLLABORATOR_GRID,
        className,
      )}
    >
      <Avatar name={item.name} />
      <span aria-hidden="true" className="flex min-w-0 flex-1 flex-col gap-1 lg:contents">
        <span className="flex min-w-0 flex-col">
          <span className="font-[650] break-words">
            {item.name}
            {isSelf && <span className="font-medium text-muted"> {t("membros:you")}</span>}
          </span>
          <span className="text-caption text-muted">
            {position}
            {item.isManager && (
              <>
                {" · "}
                <ShieldCheck className="inline size-3.5 align-[-2px] text-success" /> {t("comum:roles.manager")}
              </>
            )}
            {showPunches && ` · ${punches}`}
          </span>
        </span>
        <span className="flex flex-wrap items-center gap-1.5 lg:contents">
          <span className="lg:flex">
            <DaySituationBadge situation={item.daySituation} />
          </span>
          <span className="flex flex-wrap items-center gap-1.5 lg:flex-col lg:items-start lg:gap-1">
            {item.pendingPunches > 0 && (
              <span className="inline-flex h-6 w-fit items-center gap-1 rounded-sm bg-warning-soft px-2 text-caption font-semibold whitespace-nowrap text-warning">
                <Hourglass className="size-3.5" strokeWidth={2.25} />
                {pending}
              </span>
            )}
            {hasPendingDays && (
              <span className="inline-flex h-6 w-fit items-center gap-1 rounded-sm bg-danger-soft px-2 text-caption font-semibold whitespace-nowrap text-danger">
                <CalendarClock className="size-3.5" strokeWidth={2.25} />
                {pendingDays}
              </span>
            )}
            {item.pendingPunches === 0 && !hasPendingDays && <span className="hidden text-subtle lg:inline">—</span>}
          </span>
        </span>
      </span>
      <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-muted" />
    </Link>
  );
};

export default CollaboratorRow;

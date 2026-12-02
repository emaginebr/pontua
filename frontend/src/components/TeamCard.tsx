import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { CalendarX, ChevronRight, CircleDashed, Hourglass, Users } from "lucide-react";
import type { TeamOverview } from "../types/team";
import { cn } from "../utils/cn";

export interface TeamCardProps {
  /** Resumo de hoje da equipe; `teamId: null` = grupo "Sem equipe" */
  team: TeamOverview;
  /** Destino do cartão (ex.: `?aba=equipes&equipe=3`) */
  href: string;
  className?: string;
}

const PILL = "inline-flex h-6 items-center gap-1 rounded-sm px-2 text-caption font-semibold";
const COUNT = "inline-flex items-center gap-1 text-body-sm font-semibold text-muted";

/**
 * Cartão de equipe da aba "Equipes" (components.md §12.4): o cartão inteiro é um link com nome
 * acessível "Loja Centro: 12 colaboradores, 2 sem marcação hoje, 5 pendências"; contadores
 * acima de zero viram selo (ícone + texto), zero fica em texto discreto. "Sem equipe" tem borda
 * tracejada e legenda própria.
 */
export const TeamCard = ({ team, href, className }: TeamCardProps) => {
  const { t } = useTranslation();
  const unassigned = team.teamId === null;
  const people = unassigned
    ? t("equipes:card.members", { count: team.collaborators })
    : t("equipes:collaborators", { count: team.collaborators });
  const peopleLabel = unassigned ? t("equipes:card.unassignedMembers", { count: team.collaborators }) : people;
  const missing = t("equipes:card.missing", { count: team.missingToday });
  const pending = t("equipes:card.pending", { count: team.pendingPunches });
  const label = t("equipes:card.label", {
    name: team.name,
    people: peopleLabel,
    missing: t("equipes:card.missingToday", { count: team.missingToday }),
    pending,
  });

  return (
    <Link
      to={href}
      aria-label={label}
      data-team-key={unassigned ? "sem-equipe" : String(team.teamId)}
      className={cn(
        "flex min-h-24 flex-col gap-2 rounded-card border bg-surface px-4 py-3.5 text-text no-underline",
        "transition-shadow duration-(--pt-duration-fast) hover:shadow-md active:bg-surface-3",
        unassigned ? "border-dashed border-border" : "border-separator shadow-sm",
        className,
      )}
    >
      <span className="flex items-start gap-2">
        {unassigned && <CircleDashed aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-muted" />}
        <span className="min-w-0 flex-1 text-title-sm font-bold break-words">{team.name}</span>
        <ChevronRight aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-muted" />
      </span>
      {unassigned && (
        <span aria-hidden="true" className="text-caption text-muted">
          {t("equipes:card.unassignedText")}
        </span>
      )}
      <span aria-hidden="true" className="flex flex-wrap items-center gap-x-3 gap-y-1.5">
        <span className={COUNT}>
          <Users className="size-4" />
          {people}
        </span>
        {team.missingToday > 0 ? (
          <span className={cn(PILL, "bg-danger-soft text-danger")}>
            <CalendarX className="size-3.5" strokeWidth={2.25} />
            {missing}
          </span>
        ) : (
          <span className={COUNT}>
            <CalendarX className="size-4" />
            {missing}
          </span>
        )}
        {team.pendingPunches > 0 ? (
          <span className={cn(PILL, "bg-warning-soft text-warning")}>
            <Hourglass className="size-3.5" strokeWidth={2.25} />
            {pending}
          </span>
        ) : (
          <span className={COUNT}>
            <Hourglass className="size-4" />
            {pending}
          </span>
        )}
      </span>
    </Link>
  );
};

export default TeamCard;

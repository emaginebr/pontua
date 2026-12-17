import { useEffect } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { ChevronRight, UserPlus, Users } from "lucide-react";
import { Avatar } from "../components/Avatar";
import { buttonClasses } from "../components/buttonStyles";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { LoadingState } from "../components/LoadingState";
import { PageHeader } from "../components/PageHeader";
import { PlanUsage } from "../components/PlanUsage";
import { RoleBadges } from "../components/RoleBadge";
import { SegmentedControl } from "../components/SegmentedControl";
import { Select } from "../components/Select";
import { StaleDataNotice } from "../components/StaleDataNotice";
import { useCompany } from "../hooks/useCompany";
import { useIsDesktop } from "../hooks/useMediaQuery";
import { useMembers } from "../hooks/useMembers";
import { usePositions } from "../hooks/usePositions";
import { useRole } from "../hooks/useRole";
import { useTeamOptions } from "../hooks/useTeamOptions";
import { QUERY, QUERY_VALUES, paths } from "../routes/paths";
import type { MemberInfo, MemberStatus } from "../types/member";
import { cn } from "../utils/cn";
import { DEFAULT_TIME_ZONE, formatYmdNumeric, toYmdInZone } from "../utils/dateTime";
import { planOf } from "../utils/plan";
import { joinNames } from "../utils/search";

const STATUS_PARAM = QUERY.status;
const POSITION_PARAM = QUERY.position;
const TEAM_PARAM = QUERY.team;
const INACTIVE_VALUE = QUERY_VALUES.inactive;

/**
 * Membros (`/company/members`, mockup members.html; US7, FR-020): ativos/inativos, filtro por
 * cargo e equipe e papel em texto + ícone. Gerente vê só os colaboradores das equipes que
 * gerencia (o escopo vem do servidor) e filtra pelas suas equipes.
 */
const MembersPage = () => {
  const { t } = useTranslation();
  const [searchParams, setSearchParams] = useSearchParams();
  const { activeCompany } = useCompany();
  const { isOwner, managedTeams } = useRole();
  const { members, loading, error, stale, fetchedAt, load } = useMembers();
  const isDesktop = useIsDesktop();
  // Filtro por cargo: inclui arquivados (ex-membros e histórico — adendo de cargos da 004)
  const { allPositions: positions, load: loadPositions } = usePositions();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const myMemberId = activeCompany?.myAccess.memberId ?? null;
  // Feature 004: uso de colaboradores do plano (só o responsável)
  const plan = planOf(activeCompany);
  const status: MemberStatus = searchParams.get(STATUS_PARAM) === INACTIVE_VALUE ? "inactive" : "active";
  const rawPosition = Number(searchParams.get(POSITION_PARAM));
  const positionId = Number.isInteger(rawPosition) && rawPosition > 0 ? rawPosition : null;
  const rawTeam = Number(searchParams.get(TEAM_PARAM));
  const teamId = Number.isInteger(rawTeam) && rawTeam > 0 ? rawTeam : null;
  const teamOptions = useTeamOptions();

  useEffect(() => {
    void load("all", positionId, teamId);
  }, [load, positionId, teamId]);

  useEffect(() => {
    void loadPositions("all");
  }, [loadPositions]);

  const activeCount = members.filter((member) => member.status === "active").length;
  const inactiveCount = members.length - activeCount;
  const shown = members
    .filter((member) => member.status === status)
    .sort((a, b) => (a.memberId === myMemberId ? -1 : b.memberId === myMemberId ? 1 : a.name.localeCompare(b.name, "pt-BR")));

  const setParam = (key: string, value: string | null) => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        if (value) params.set(key, value);
        else params.delete(key);
        return params;
      },
      { replace: true },
    );
  };

  /** A-9: equipes do membro unidas por ", " ("sem equipe" quando não há). */
  const teamsText = (member: MemberInfo): string => {
    const names = (member.teams ?? []).map((team) => team.name);
    return names.length > 0 ? names.join(", ") : t("membros:teams.noTeam");
  };

  /** A-9 (c): o gerente vê de quais equipes são os colaboradores ("… da Loja Centro e da Loja Norte"). */
  const managerSubtitle =
    !isOwner && managedTeams.length > 0
      ? t("membros:teams.managerSubtitle", {
          teams: joinNames(
            managedTeams.map((team, index) =>
              index === 0 ? team.name : t("membros:teams.managerSubtitleNext", { name: team.name }),
            ),
          ),
        })
      : undefined;

  const inviteLink = isOwner ? (
    <Link to={paths.invitations()} className={buttonClasses({ variant: "secondary", size: "sm" })}>
      <UserPlus aria-hidden="true" className="size-5" />
      {t("membros:invite")}
    </Link>
  ) : undefined;

  return (
    <>
      <PageHeader title={t("membros:title")} subtitle={managerSubtitle} backTo={paths.company()} actions={inviteLink} />
      {isOwner && plan && (
        <PlanUsage
          kind="members"
          used={plan.usage.members}
          reserved={plan.usage.reservedSeats}
          limit={plan.limits.maxMembers}
          className="mb-4"
        />
      )}

      <div className="mb-4 flex flex-col gap-3 lg:flex-row lg:items-end">
        <SegmentedControl
          label={t("membros:statusFilter")}
          value={status}
          onChange={(value) => setParam(STATUS_PARAM, value === "inactive" ? INACTIVE_VALUE : null)}
          options={[
            { value: "active", label: t("membros:activeTab", { count: activeCount }) },
            { value: "inactive", label: t("membros:inactiveTab", { count: inactiveCount }) },
          ]}
          className="lg:flex-1"
        />
        {teamOptions.length > 0 && (
          <Select
            label={t("membros:teamFilter")}
            value={teamId !== null ? String(teamId) : ""}
            onChange={(event) => setParam(TEAM_PARAM, event.target.value || null)}
            containerClassName="lg:w-64"
          >
            <option value="">{t("aprovacoes:allTeams")}</option>
            {teamOptions.map((team) => (
              <option key={team.teamId} value={team.teamId}>
                {team.name}
              </option>
            ))}
          </Select>
        )}
        <Select
          label={t("membros:positionFilter")}
          value={positionId !== null ? String(positionId) : ""}
          onChange={(event) => setParam(POSITION_PARAM, event.target.value || null)}
          containerClassName="lg:w-64"
        >
          <option value="">{t("aprovacoes:allPositions")}</option>
          {positions.map((position) => (
            <option key={position.positionId} value={position.positionId}>
              {position.name}
            </option>
          ))}
        </Select>
      </div>

      <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={timeZone} className="mb-4" />

      {loading && members.length === 0 ? (
        <LoadingState lines={5} />
      ) : error && members.length === 0 ? (
        <ErrorState message={error} onRetry={() => void load("all", positionId, teamId)} retrying={loading} />
      ) : shown.length === 0 ? (
        <EmptyState
          icon={Users}
          title={status === "active" ? t("membros:emptyActive") : t("membros:emptyInactive")}
          description={status === "active" && isOwner ? t("membros:emptyText") : undefined}
        />
      ) : (
        isDesktop ? (
          // ≥ 1024 px: tabela Nome · Cargo · Papel · Desde · Situação (components.md §11, I-17)
          <div className="overflow-hidden rounded-card border border-separator bg-surface shadow-sm">
            <table className="w-full border-collapse text-left text-body-sm">
              <caption className="sr-only">{t("membros:table.caption")}</caption>
              <thead className="border-b border-separator bg-surface-2 text-caption font-semibold text-muted">
                <tr>
                  <th scope="col" className="py-2.5 pr-3 pl-4 font-semibold">
                    {t("membros:table.name")}
                  </th>
                  <th scope="col" className="px-3 py-2.5 font-semibold">
                    {t("membros:table.position")}
                  </th>
                  <th scope="col" className="px-3 py-2.5 font-semibold">
                    {t("membros:table.teams")}
                  </th>
                  <th scope="col" className="px-3 py-2.5 font-semibold">
                    {t("membros:table.role")}
                  </th>
                  <th scope="col" className="px-3 py-2.5 font-semibold">
                    {t("membros:table.since")}
                  </th>
                  <th scope="col" className="py-2.5 pr-4 pl-3 font-semibold">
                    {t("membros:table.status")}
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-separator">
                {shown.map((member) => (
                  // A linha toda é clicável pelo `after:` do link do nome (alvo acessível único)
                  <tr key={member.memberId} className="relative hover:bg-surface-2 active:bg-pressed">
                    <td className="py-2.5 pr-3 pl-4 align-middle">
                      <span className="flex items-center gap-3">
                        <Avatar name={member.name} inactive={member.status === "inactive"} />
                        <Link
                          to={paths.member(member.memberId)}
                          className="min-w-0 font-bold break-words text-text no-underline after:absolute after:inset-0 hover:underline"
                        >
                          {member.name}
                          {member.memberId === myMemberId && (
                            <span className="font-medium text-muted"> {t("membros:you")}</span>
                          )}
                        </Link>
                      </span>
                    </td>
                    <td className="px-3 py-2.5 align-middle break-words text-text">
                      {member.position?.name ?? t("empresa:hub.noPosition")}
                    </td>
                    <td
                      className={cn(
                        "px-3 py-2.5 align-middle break-words",
                        (member.teams ?? []).length > 0 ? "text-text" : "text-muted",
                      )}
                    >
                      {teamsText(member)}
                    </td>
                    <td className="px-3 py-2.5 align-middle">
                      {/* "Inativo" fica na coluna Situação */}
                      <RoleBadges member={{ ...member, status: "active" }} />
                    </td>
                    <td className="px-3 py-2.5 align-middle whitespace-nowrap tabular-nums text-muted">
                      {formatYmdNumeric(toYmdInZone(member.joinedAt, timeZone))}
                    </td>
                    <td className="py-2.5 pr-4 pl-3 align-middle text-text">
                      {member.status === "active" ? t("membros:table.active") : t("membros:table.inactive")}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : (
          <ul className="divide-y divide-separator overflow-hidden rounded-card border border-separator bg-surface shadow-sm">
            {shown.map((member) => (
              <li key={member.memberId}>
                <Link
                  to={paths.member(member.memberId)}
                  className="flex min-h-16 items-center gap-3 py-2.5 pr-3 pl-4 text-text hover:bg-surface-2 active:bg-pressed"
                >
                  <Avatar name={member.name} inactive={member.status === "inactive"} />
                  {/* Nome quebra linha, nunca reticências (B-03); papel na linha do cargo; "desde" à parte */}
                  <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                    <span className="font-bold break-words">
                      {member.name}
                      {member.memberId === myMemberId && (
                        <span className="font-medium text-muted"> {t("membros:you")}</span>
                      )}
                    </span>
                    <span className="flex flex-wrap items-center gap-x-2 gap-y-1 text-body-sm text-muted">
                      {/* A-9: "Cargo · Equipes" */}
                      <span className="break-words">
                        {member.position?.name ?? t("empresa:hub.noPosition")} · {teamsText(member)}
                      </span>
                      <RoleBadges member={member} />
                    </span>
                    <span className="text-caption text-muted">
                      {t("membros:since", { date: formatYmdNumeric(toYmdInZone(member.joinedAt, timeZone)) })}
                    </span>
                  </span>
                  <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-muted" />
                </Link>
              </li>
            ))}
          </ul>
        )
      )}
    </>
  );
};

export default MembersPage;

import { useCallback, useEffect, useId, useMemo, useRef, useState } from "react";
import type { KeyboardEvent } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Check, ChevronLeft, LayoutGrid, Plus, Settings2, UserPlus, Users } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useRole } from "../hooks/useRole";
import { useTeam } from "../hooks/useTeam";
import { QUERY, QUERY_VALUES, paths } from "../routes/paths";
import { toErrorMessage } from "../Services/apiClient";
import type { CollaboratorStatus } from "../types/team";
import { cn } from "../utils/cn";
import { DEFAULT_TIME_ZONE, formatYmdShort, todayInZone } from "../utils/dateTime";
import { notifyError, notifySuccess } from "../utils/notify";
import { pendingWindow } from "../utils/pendingWindow";
import { planOf } from "../utils/plan";
import { matchesSearch } from "../utils/search";
import { Button } from "./Button";
import { buttonClasses } from "./buttonStyles";
import { COLLABORATOR_GRID, CollaboratorRow } from "./CollaboratorRow";
import { EmptyState } from "./EmptyState";
import { ErrorState } from "./ErrorState";
import { LoadingState } from "./LoadingState";
import { Notice } from "./Notice";
import { SearchField } from "./SearchField";
import { StaleDataNotice } from "./StaleDataNotice";
import { TeamCard } from "./TeamCard";
import { UpgradeLink } from "./UpgradeLink";

/** Parâmetros de URL da aba "Equipes" (components.md §12.3; feature 009 R-03). */
export const TEAM_PARAM = QUERY.team;
export const SEARCH_PARAM = QUERY.q;
export const SITUATION_PARAM = QUERY.status;
/** Valor de `?team=` do grupo de membros sem equipe (só o responsável). */
export const UNASSIGNED_KEY = QUERY_VALUES.noTeam;
/**
 * `?list=1`: o responsável numa empresa com uma equipe só pediu a lista ("Todas as equipes");
 * enquanto estiver na URL, a aba não volta sozinha ao resumo direto (FR-022).
 */
export const LIST_PARAM = QUERY.list;

type Situation = "all" | "no-punch" | "pending";
const SITUATIONS: Situation[] = ["all", "no-punch", "pending"];

/** Equipe aberta: id, grupo "Sem equipe" ou nenhuma (lista). */
type OpenTeam = number | typeof UNASSIGNED_KEY | null;

const isSituation = (value: string | null): value is Situation =>
  value !== null && (SITUATIONS as string[]).includes(value);

const matchesSituation = (item: CollaboratorStatus, situation: Situation): boolean =>
  situation === "no-punch"
    ? item.daySituation === "missing"
    : situation === "pending"
      ? // Feature 011 (FR-009): dias com pendência na janela ou marcações aguardando aprovação
        item.pendingDays > 0 || item.pendingPunches > 0
      : true;

interface SituationChipsProps {
  value: Situation;
  counts: Record<Situation, number>;
  onChange: (value: Situation) => void;
}

/** Filtro rápido "Todos · Sem marcação · Com pendência" (chips `radio`, setas do teclado). */
const SituationChips = ({ value, counts, onChange }: SituationChipsProps) => {
  const { t } = useTranslation();
  const labelId = useId();
  const refs = useRef<Array<HTMLButtonElement | null>>([]);

  const move = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const last = SITUATIONS.length - 1;
    const next =
      event.key === "ArrowRight" || event.key === "ArrowDown"
        ? index === last
          ? 0
          : index + 1
        : event.key === "ArrowLeft" || event.key === "ArrowUp"
          ? index === 0
            ? last
            : index - 1
          : event.key === "Home"
            ? 0
            : event.key === "End"
              ? last
              : null;
    const target = next === null ? undefined : SITUATIONS[next];
    if (next === null || !target) return;
    event.preventDefault();
    onChange(target);
    refs.current[next]?.focus();
  };

  return (
    <div className="flex flex-col gap-1.5">
      <span id={labelId} className="text-label text-text">
        {t("equipes:view.situation")}
      </span>
      <div role="radiogroup" aria-labelledby={labelId} className="flex flex-wrap gap-2">
        {SITUATIONS.map((item, index) => {
          const checked = item === value;
          return (
            <button
              key={item}
              ref={(element) => {
                refs.current[index] = element;
              }}
              type="button"
              role="radio"
              aria-checked={checked}
              tabIndex={checked ? 0 : -1}
              onClick={() => onChange(item)}
              onKeyDown={(event) => move(event, index)}
              className={cn(
                "inline-flex min-h-touch items-center gap-1.5 rounded-full border px-3.5 text-body-sm font-semibold",
                checked
                  ? "border-primary bg-primary-soft text-primary"
                  : "border-border bg-surface text-text hover:bg-surface-2 active:bg-pressed",
              )}
            >
              {checked && <Check aria-hidden="true" className="size-4" />}
              {t(`equipes:view.chips.${item}`, { count: counts[item] })}
            </button>
          );
        })}
      </div>
    </div>
  );
};

/**
 * Aba "Equipes" da tela principal (components.md §12.3, mockup home.html; US4, FR-021–FR-023).
 * Sem props: lê `useRole` e a URL (`?team=:teamId|no-team`, `?list=`, `?q=`,
 * `?status=`). Abre direto o resumo da equipe quando há exatamente uma visível (FR-022): o
 * gerente de uma equipe só (e não responsável), ou o responsável numa empresa com uma equipe só
 * (contada no resumo das equipes; "Sem equipe" não conta). Nesse caso o responsável vê "Todas as
 * equipes" quando existe o grupo "Sem equipe". Numa empresa sem nenhuma equipe (e com membros), o
 * responsável abre direto no resumo de todos os colaboradores ("Colaboradores", dados do grupo "Sem
 * equipe"), sem cartões, sem "Todas as equipes" e com o atalho "Criar equipes". Os demais veem a
 * lista de equipes (o responsável
 * também "Sem equipe") e abrem uma equipe pelo cartão. Mostra o aviso de migração dispensável ao
 * responsável, `StaleDataNotice` sem conexão e estados carregando/vazio/erro.
 */
export const TeamsView = () => {
  const { t } = useTranslation();
  const [searchParams, setSearchParams] = useSearchParams();
  const { activeCompany, dismissTeamsMigrationNotice } = useCompany();
  // Feature 004: no Grátis (`maxTeams === 0`) "Criar equipes" vira o caminho de upgrade
  const teamsNotAllowed = planOf(activeCompany)?.limits.maxTeams === 0;
  const { isOnline } = useConnectivity();
  const { isOwner, managedTeams } = useRole();
  const { overview, collaborators, collaboratorsTeamId, error, stale, fetchedAt, loadOverview, loadCollaborators } =
    useTeam();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const myMemberId = activeCompany?.myAccess.memberId ?? null;
  const offline = !isOnline;
  const headingId = useId();
  const migrationTitleId = useId();

  /** Gerente de uma equipe só, sem ser responsável: resumo direto, sem lista nem "voltar". */
  const singleTeam = !isOwner && managedTeams.length === 1 ? (managedTeams[0] ?? null) : null;

  const realTeams = useMemo(() => overview.filter((item) => item.teamId !== null), [overview]);
  const unassigned = overview.find((item) => item.teamId === null) ?? null;
  /**
   * Responsável numa empresa com uma equipe só (pelo resumo das equipes; "Sem equipe" não conta).
   * Vale também quando ele é gerente: conta a empresa, não as equipes que gerencia.
   */
  const ownerSingleTeamId = isOwner && realTeams.length === 1 ? (realTeams[0]?.teamId ?? null) : null;
  /**
   * Responsável numa empresa sem nenhuma equipe, mas com membros (FR-022): todos os membros ativos
   * formam uma equipe só (o grupo "Sem equipe" do resumo). Overview vazio mantém o estado vazio.
   */
  const ownerNoTeams = isOwner && realTeams.length === 0 && (unassigned?.collaborators ?? 0) > 0;

  const rawTeam = searchParams.get(TEAM_PARAM);
  const listRequested = searchParams.get(LIST_PARAM) !== null;
  const urlTeam: OpenTeam = (() => {
    if (rawTeam === UNASSIGNED_KEY) return isOwner ? UNASSIGNED_KEY : null;
    const id = Number(rawTeam);
    return rawTeam !== null && Number.isInteger(id) && id > 0 ? id : null;
  })();
  /** Responsável que abre direto na única equipe (sem equipe na URL e sem ter pedido a lista) */
  const ownerDirect = urlTeam === null && !listRequested && ownerSingleTeamId !== null;
  /**
   * Responsável sem equipes: resumo de todos os colaboradores, sem cartões nem "voltar". Vale também
   * com `?team=no-team` (volta dos pontos de um colaborador), desde que a lista não foi pedida.
   */
  const allCollaborators =
    ownerNoTeams && !listRequested && (urlTeam === null || urlTeam === UNASSIGNED_KEY);
  /** Resumo aberto sem escolha do usuário: sem "voltar" e sem roubar o foco ao abrir */
  const direct = singleTeam !== null || ownerDirect || allCollaborators;
  const openTeam: OpenTeam = singleTeam
    ? singleTeam.teamId
    : ownerDirect
      ? ownerSingleTeamId
      : allCollaborators
        ? UNASSIGNED_KEY
        : urlTeam;
  const viewKey = openTeam === null ? "lista" : String(openTeam);
  const search = searchParams.get(SEARCH_PARAM) ?? "";
  const rawSituation = searchParams.get(SITUATION_PARAM);
  const situation: Situation = isSituation(rawSituation) ? rawSituation : "all";

  const [readyKey, setReadyKey] = useState<string | null>(null);
  const [dismissing, setDismissing] = useState(false);
  const ready = readyKey === viewKey;
  /**
   * Responsável ainda sem o resumo das equipes e sem equipe na URL: não sabe se abre a lista ou o
   * resumo direto. Mostra só o carregando (sem o cabeçalho da lista piscando antes do resumo).
   */
  const deciding = isOwner && urlTeam === null && !listRequested && overview.length === 0 && !ready;
  const headingRef = useRef<HTMLHeadingElement>(null);
  const rootRef = useRef<HTMLDivElement>(null);
  const previousKey = useRef<string>(viewKey);
  const wasDeciding = useRef(deciding);
  const returnFocusTo = useRef<string | null>(null);
  /** Só decide se o nome da equipe precisa vir do resumo (não repete a carga quando muda) */
  const hasOverview = useRef(overview.length > 0);
  hasOverview.current = overview.length > 0;

  const companyId = activeCompany?.companyId ?? null;

  const refresh = useCallback(async () => {
    // Sem empresa carregada ainda: nada a buscar (evita mostrar "vazio" antes da hora)
    if (companyId === null) return;
    if (openTeam === null) {
      await loadOverview();
    } else {
      // Responsável abrindo uma equipe direto pela URL: o nome vem do resumo das equipes
      if (isOwner && !hasOverview.current) void loadOverview();
      await loadCollaborators(openTeam === UNASSIGNED_KEY ? null : openTeam);
    }
    setReadyKey(viewKey);
  }, [companyId, openTeam, viewKey, isOwner, loadOverview, loadCollaborators]);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  // Foco: abrir uma equipe leva ao título dela; voltar devolve o foco ao cartão de origem. O
  // resumo direto que aparece ao terminar a primeira carga não rouba o foco.
  useEffect(() => {
    const previous = previousKey.current;
    const fromDeciding = wasDeciding.current;
    previousKey.current = viewKey;
    if (previous === viewKey) return;
    if (viewKey !== "lista") {
      if (!fromDeciding) headingRef.current?.focus();
    } else returnFocusTo.current = previous;
  }, [viewKey]);

  // Depois do efeito de foco: ele precisa ver o valor da renderização anterior
  useEffect(() => {
    wasDeciding.current = deciding;
  }, [deciding]);

  useEffect(() => {
    if (viewKey !== "lista" || !ready || !returnFocusTo.current) return;
    rootRef.current?.querySelector<HTMLElement>(`[data-team-key="${returnFocusTo.current}"]`)?.focus();
    returnFocusTo.current = null;
  }, [viewKey, ready]);

  const updateParams = (changes: Record<string, string | null>) => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        for (const [key, value] of Object.entries(changes)) {
          if (value) params.set(key, value);
          else params.delete(key);
        }
        return params;
      },
      { replace: true },
    );
  };

  const teamHref = (key: number | null): string => {
    const params = new URLSearchParams(searchParams);
    params.set(TEAM_PARAM, key === null ? UNASSIGNED_KEY : String(key));
    params.delete(SEARCH_PARAM);
    params.delete(SITUATION_PARAM);
    return `?${params.toString()}`;
  };

  /** Endereço da lista de equipes pedida pelo responsável ("Todas as equipes") */
  const listHref = (): string => {
    const params = new URLSearchParams(searchParams);
    params.set(LIST_PARAM, QUERY_VALUES.on);
    params.delete(TEAM_PARAM);
    params.delete(SEARCH_PARAM);
    params.delete(SITUATION_PARAM);
    return `?${params.toString()}`;
  };

  const backToList = () => {
    setSearchParams(
      (previous) => {
        const params = new URLSearchParams(previous);
        params.delete(TEAM_PARAM);
        params.delete(SEARCH_PARAM);
        params.delete(SITUATION_PARAM);
        // Responsável de uma equipe só ou sem equipes: sem `?list=` a aba voltaria ao resumo direto
        if (ownerSingleTeamId !== null || ownerNoTeams) params.set(LIST_PARAM, QUERY_VALUES.on);
        return params;
      },
      { replace: false },
    );
  };

  const handleDismiss = async () => {
    setDismissing(true);
    try {
      await dismissTeamsMigrationNotice();
      notifySuccess(t("equipes:migration.dismissed"));
      requestAnimationFrame(() => headingRef.current?.focus());
    } catch (err) {
      notifyError(toErrorMessage(err));
    } finally {
      setDismissing(false);
    }
  };

  const teamCollaborators = useMemo(() => {
    const expected = openTeam === UNASSIGNED_KEY ? null : openTeam;
    return ready && openTeam !== null && collaboratorsTeamId === expected ? collaborators : [];
  }, [ready, openTeam, collaboratorsTeamId, collaborators]);

  const searched = useMemo(
    () => teamCollaborators.filter((item) => matchesSearch(item.name, search)),
    [teamCollaborators, search],
  );
  const shown = useMemo(() => searched.filter((item) => matchesSituation(item, situation)), [searched, situation]);
  const counts: Record<Situation, number> = {
    all: searched.length,
    "no-punch": searched.filter((item) => matchesSituation(item, "no-punch")).length,
    pending: searched.filter((item) => matchesSituation(item, "pending")).length,
  };

  const migrationNotice = isOwner && activeCompany?.myAccess.teamsMigrationNotice && (
    <Notice variant="warning" role="region" aria-labelledby={migrationTitleId}>
      <p id={migrationTitleId} className="font-bold">
        {t("equipes:migration.title")}
      </p>
      <p className="mt-1">{t("equipes:migration.text")}</p>
      <div className="mt-2.5 flex flex-wrap items-center gap-2">
        <Link to={paths.teams()} className={buttonClasses({ size: "sm" })}>
          <Users aria-hidden="true" className="size-4" />
          {t("equipes:migration.create")}
        </Link>
        <Button
          variant="tertiary"
          size="sm"
          disabled={offline}
          aria-describedby={offline ? "equipes-migracao-offline" : undefined}
          loading={dismissing}
          loadingText={t("equipes:migration.dismissing")}
          onClick={() => void handleDismiss()}
        >
          {t("equipes:migration.dismiss")}
        </Button>
        {offline && (
          <span id="equipes-migracao-offline" className="text-caption text-muted">
            {t("comum:availableOnline")}
          </span>
        )}
      </div>
    </Notice>
  );

  const manageLink = (to: string, label: string, describedById: string, Icon: LucideIcon = Settings2) =>
    offline ? (
      <span className="flex flex-col items-start gap-0.5">
        <Button
          variant="secondary"
          size="sm"
          disabled
          aria-describedby={describedById}
          icon={<Icon aria-hidden="true" className="size-4" />}
        >
          {label}
        </Button>
        <span id={describedById} className="text-caption text-muted">
          {t("comum:availableOnline")}
        </span>
      </span>
    ) : (
      <Link to={to} className={buttonClasses({ variant: "secondary", size: "sm" })}>
        <Icon aria-hidden="true" className="size-4" />
        {label}
      </Link>
    );

  const retry = (
    <ErrorState message={error} onRetry={() => void refresh()} />
  );

  // --- Lista de equipes ---------------------------------------------------------------------
  if (openTeam === null) {
    if (deciding) {
      return (
        <div ref={rootRef} className="flex flex-col gap-4">
          {migrationNotice}
          <LoadingState lines={6} label={t("equipes:loading")} />
        </div>
      );
    }
    return (
      <div ref={rootRef} className="flex flex-col gap-4">
        {migrationNotice}
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="flex min-w-0 flex-col gap-0.5">
            <h2 ref={headingRef} id={headingId} tabIndex={-1} className="text-title text-text">
              {t("equipes:title")}
            </h2>
            <p className="text-body-sm text-muted">{t("equipes:view.today", { date: formatYmdShort(todayInZone(timeZone)) })}</p>
          </div>
          {manageLink(paths.teams(), t("equipes:view.manageAll"), "equipes-gerenciar-offline")}
        </div>
        <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={timeZone} />

        {!ready && overview.length === 0 ? (
          <LoadingState lines={6} label={t("equipes:loading")} />
        ) : error && overview.length === 0 ? (
          retry
        ) : (
          <>
            <ul aria-labelledby={headingId} className="grid grid-cols-1 gap-3 lg:grid-cols-[repeat(auto-fill,minmax(300px,1fr))]">
              {realTeams.length === 0 && (
                <li className="rounded-card border border-separator bg-surface shadow-sm">
                  <EmptyState
                    icon={Users}
                    title={t("equipes:empty")}
                    description={isOwner ? t("equipes:emptyText") : undefined}
                    action={
                      isOwner ? (
                        teamsNotAllowed ? (
                          <span className="flex flex-col items-center gap-1">
                            <span className="text-body-sm text-muted">{t("plano:limit.noTeams")}</span>
                            <UpgradeLink canManage />
                          </span>
                        ) : (
                          <Link to={paths.teams()} className={buttonClasses({ variant: "secondary", size: "sm" })}>
                            <Plus aria-hidden="true" className="size-4" />
                            {t("equipes:form.create")}
                          </Link>
                        )
                      ) : undefined
                    }
                  />
                </li>
              )}
              {realTeams.map((item) => (
                <li key={item.teamId}>
                  <TeamCard team={item} href={teamHref(item.teamId)} className="h-full" />
                </li>
              ))}
              {isOwner && unassigned && (
                <li>
                  <TeamCard team={unassigned} href={teamHref(null)} className="h-full" />
                </li>
              )}
            </ul>
            {realTeams.length > 0 && <p className="text-caption text-muted">{t("equipes:view.countsHint")}</p>}
          </>
        )}
      </div>
    );
  }

  // --- Resumo de uma equipe -----------------------------------------------------------------
  const isUnassigned = openTeam === UNASSIGNED_KEY;
  const teamName = allCollaborators
    ? t("equipes:view.allCollaborators")
    : isUnassigned
      ? t("equipes:view.unassigned")
      : (overview.find((item) => item.teamId === openTeam)?.name ??
        managedTeams.find((item) => item.teamId === openTeam)?.name ??
        t("equipes:detail.title"));
  const missingCount = teamCollaborators.filter((item) => item.daySituation === "missing").length;
  const pendingCount = teamCollaborators.reduce((total, item) => total + item.pendingPunches, 0);
  const subtitle = ready
    ? [
        isUnassigned && !allCollaborators
          ? t("equipes:card.members", { count: teamCollaborators.length })
          : t("equipes:collaborators", { count: teamCollaborators.length }),
        t("equipes:card.missingToday", { count: missingCount }),
        t("equipes:card.pending", { count: pendingCount }),
      ].join(" · ")
    : null;
  // Feature 011: com dias com pendência, a linha (e a indicação dentro dela) abre as marcações do
  // colaborador já filtradas por `issues` na mesma janela de 30 dias do contador (R-04/R-07)
  const issuesWindow = pendingWindow(todayInZone(timeZone));
  const rowHref = (item: CollaboratorStatus) =>
    paths.collaboratorPunches(
      isUnassigned ? UNASSIGNED_KEY : String(openTeam),
      item.memberId,
      item.pendingDays > 0
        ? { [QUERY.filter]: "issues", [QUERY.start]: issuesWindow.start, [QUERY.end]: issuesWindow.end }
        : undefined,
    );
  const filtered = search.trim() !== "" || situation !== "all";

  return (
    <div ref={rootRef} className="flex flex-col gap-4">
      {migrationNotice}
      {direct ? (
        ownerDirect &&
        unassigned && (
          <div>
            <Link to={listHref()} className={buttonClasses({ variant: "tertiary", size: "sm", className: "-ml-3" })}>
              <LayoutGrid aria-hidden="true" className="size-5" />
              {t("equipes:view.allTeams")}
            </Link>
          </div>
        )
      ) : (
        <div>
          <Button
            variant="tertiary"
            size="sm"
            className="-ml-3"
            onClick={backToList}
            icon={<ChevronLeft aria-hidden="true" className="size-5" />}
          >
            {t("equipes:title")}
          </Button>
        </div>
      )}
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex min-w-0 flex-col gap-0.5">
          <h2 ref={headingRef} id={headingId} tabIndex={-1} className="text-title break-words text-text">
            {teamName}
          </h2>
          {subtitle && <p className="text-body-sm text-muted">{subtitle}</p>}
        </div>
        {allCollaborators
          ? // Atalho discreto para criar a primeira equipe (o aviso de migração já traz o mesmo link);
            // no Grátis vira o caminho de upgrade (feature 004)
            !migrationNotice &&
            (teamsNotAllowed ? (
              <span className="flex flex-col items-start gap-0.5">
                <span className="text-caption text-muted">{t("plano:limit.noTeams")}</span>
                <UpgradeLink canManage />
              </span>
            ) : (
              manageLink(paths.teams(), t("equipes:view.createTeams"), "equipes-criar-offline", Plus)
            ))
          : !isUnassigned &&
            manageLink(paths.team(String(openTeam)), t("equipes:view.manage"), "equipe-gerenciar-offline")}
      </div>
      <StaleDataNotice stale={stale} fetchedAt={fetchedAt} timeZone={timeZone} />

      {!ready ? (
        <LoadingState lines={6} label={t("equipes:view.loadingCollaborators")} />
      ) : error && teamCollaborators.length === 0 ? (
        retry
      ) : teamCollaborators.length === 0 ? (
        <div className="rounded-card border border-separator bg-surface shadow-sm">
          <EmptyState
            icon={UserPlus}
            title={
              allCollaborators
                ? t("equipes:view.emptyAllCollaborators")
                : isUnassigned
                  ? t("equipes:view.emptyUnassigned")
                  : t("equipes:detail.emptyCollaborators")
            }
            action={
              isUnassigned ? undefined : (
                <Link
                  to={paths.team(String(openTeam))}
                  className={buttonClasses({ variant: "secondary", size: "sm" })}
                >
                  <UserPlus aria-hidden="true" className="size-4" />
                  {t("equipes:detail.include")}
                </Link>
              )
            }
          />
        </div>
      ) : (
        <>
          <div className="grid grid-cols-1 gap-3 lg:grid-cols-2 lg:items-start">
            <SearchField
              label={t("equipes:search.collaborator")}
              placeholder={t("equipes:search.placeholder")}
              value={search}
              onChange={(value) => updateParams({ [SEARCH_PARAM]: value || null })}
            />
            <SituationChips
              value={situation}
              counts={counts}
              onChange={(value) => updateParams({ [SITUATION_PARAM]: value === "all" ? null : value })}
            />
          </div>
          <p className={cn("text-body-sm text-muted", !filtered && "sr-only")} aria-live="polite">
            {search.trim()
              ? t("equipes:search.found", { count: shown.length, term: search.trim() })
              : t("equipes:collaborators", { count: shown.length })}
          </p>
          {shown.length === 0 ? (
            <div className="rounded-card border border-separator bg-surface shadow-sm">
              {search.trim() ? (
                <EmptyState
                  icon={Users}
                  title={t("equipes:search.empty", { term: search.trim() })}
                  action={
                    <Button variant="secondary" size="sm" onClick={() => updateParams({ [SEARCH_PARAM]: null })}>
                      {t("equipes:search.clear")}
                    </Button>
                  }
                />
              ) : (
                <EmptyState
                  icon={Users}
                  title={t("equipes:view.emptySituation")}
                  action={
                    <Button variant="secondary" size="sm" onClick={() => updateParams({ [SITUATION_PARAM]: null })}>
                      {t("equipes:view.showAll")}
                    </Button>
                  }
                />
              )}
            </div>
          ) : (
            <div className="overflow-hidden rounded-card border border-separator bg-surface shadow-sm">
              <div
                aria-hidden="true"
                className={cn(
                  "hidden gap-3 border-b border-separator bg-surface-2 py-2 pr-3 pl-4 text-caption font-semibold text-muted",
                  COLLABORATOR_GRID,
                )}
              >
                <span />
                <span>{t("equipes:view.columns.collaborator")}</span>
                <span>{t("equipes:view.columns.situation")}</span>
                <span>{t("equipes:view.columns.pending")}</span>
                <span />
              </div>
              <ul aria-labelledby={headingId} className="divide-y divide-separator">
                {shown.map((item) => (
                  <li key={item.memberId}>
                    <CollaboratorRow item={item} href={rowHref(item)} isSelf={item.memberId === myMemberId} />
                  </li>
                ))}
              </ul>
            </div>
          )}
        </>
      )}
    </div>
  );
};

export default TeamsView;

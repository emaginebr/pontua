import { useCallback, useEffect, useState } from "react";
import type { ReactNode } from "react";
import { useLocation, useNavigate, useParams } from "react-router-dom";
import { Trans, useTranslation } from "react-i18next";
import { CalendarX2 } from "lucide-react";
import { Button } from "../components/Button";
import { EmptyState } from "../components/EmptyState";
import { ErrorState } from "../components/ErrorState";
import { FormActionBar } from "../components/FormActionBar";
import { JustifyDayForm } from "../components/JustifyDayForm";
import type { JustifyDayInput, JustifyDayMode } from "../components/JustifyDayForm";
import { LoadingState } from "../components/LoadingState";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { useApprovals } from "../hooks/useApprovals";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { useHistory } from "../hooks/useHistory";
import { useMembers } from "../hooks/useMembers";
import { usePunch } from "../hooks/usePunch";
import { useRole } from "../hooks/useRole";
import { useTeam } from "../hooks/useTeam";
import { isInternalPath } from "../routes/isInternalPath";
import { QUERY_VALUES, paths } from "../routes/paths";
import { toErrorMessage } from "../Services/apiClient";
import type { DayJustification } from "../types/justification";
import type { MemberInfo } from "../types/member";
import {
  DEFAULT_TIME_ZONE,
  applyServerOffset,
  formatYmdLong,
  formatYmdShort,
  isValidYmd,
  toYmdInZone,
  todayInZone,
} from "../utils/dateTime";
import { isInManualWindow, manualWindow } from "../utils/manualWindow";
import { isCompanyBlocked } from "../utils/plan";

const FORM_ID = "justify-day-form";
const OFFLINE_NOTE_ID = "justify-day-offline";

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null;

/** Tela que abriu o formulário (com período e filtros na query), validada contra open redirect. */
const fromState = (state: unknown): string | null =>
  isRecord(state) && isInternalPath(state.from) ? state.from : null;

const lowerFirst = (text: string): string => text.charAt(0).toLocaleLowerCase("pt-BR") + text.slice(1);

/** `:teamId` válido: id positivo ou "Sem equipe" (só o responsável), como em Pontos do colaborador. */
const isValidTeamKey = (raw: string | undefined, isOwner: boolean): boolean => {
  if (raw === QUERY_VALUES.noTeam) return isOwner;
  const id = Number(raw);
  return Number.isInteger(id) && id > 0;
};

/**
 * "Justificar dia" em página própria (feature 012, components.md §23): `/history/days/:date/justify`
 * (o próprio colaborador; pedido, ou registro direto do dono) e
 * `/teams/:teamId/members/:memberId/days/:date/justify` (responsável/gerente; registro direto).
 * Corpo do `JustifyDayForm` num card + `FormActionBar`; a volta (sucesso, "Cancelar", link, 409)
 * usa `navigate(-1)` quando veio de uma tela do app (`state.from`), senão a origem natural.
 */
const JustifyDayPage = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const { date: rawDate, teamId: rawTeam, memberId: rawMember } = useParams();
  const { activeCompany, me } = useCompany();
  const { isOwner } = useRole();
  const { isOnline, serverOffset } = useConnectivity();
  const { justify } = useHistory();
  const { loadPendingDays } = usePunch();
  const { selected, get } = useMembers();
  const { loadCollaborators } = useTeam();
  const { refreshCount } = useApprovals();
  const [sending, setSending] = useState(false);

  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const offline = !isOnline;
  const companyBlocked = isCompanyBlocked(activeCompany);

  const date = rawDate ?? "";
  const validDate = isValidYmd(date);
  const forMember = rawMember !== undefined;
  const memberId = Number(rawMember);
  const validMember = forMember && Number.isInteger(memberId) && memberId > 0 && isValidTeamKey(rawTeam, isOwner);
  const teamId = rawTeam === QUERY_VALUES.noTeam ? null : Number(rawTeam);

  const [loadingMember, setLoadingMember] = useState(validMember && validDate);
  const [memberError, setMemberError] = useState<string | null>(null);
  const member: MemberInfo | null = validMember && selected?.memberId === memberId ? selected : null;

  const natural = !forMember
    ? paths.history()
    : validMember && rawTeam
      ? paths.collaboratorPunches(rawTeam, memberId)
      : paths.appTeams();
  const from = fromState(location.state);
  const backTo = from ?? natural;
  const originLabel = !forMember ? t("historico:title") : (member?.name ?? t("equipes:title"));
  const canGoBack = from !== null && location.key !== "default";

  /** Volta à origem: com histórico, `navigate(-1)` (mesmos filtros e rolagem); senão, substitui. */
  const leave = useCallback(() => {
    if (canGoBack) navigate(-1);
    else navigate(backTo, { replace: true });
  }, [canGoBack, navigate, backTo]);

  const loadMember = useCallback(async () => {
    if (!validMember || !validDate) return;
    try {
      setLoadingMember(true);
      setMemberError(null);
      await get(memberId);
    } catch (err) {
      setMemberError(toErrorMessage(err));
    } finally {
      setLoadingMember(false);
    }
  }, [validMember, validDate, memberId, get]);

  useEffect(() => {
    void loadMember();
  }, [loadMember]);

  /** Mesmos refrescos do modal; o período a origem recarrega ao remontar. */
  const refreshAfterJustification = () => {
    if (forMember) {
      void loadCollaborators(teamId);
      void refreshCount();
    } else {
      void loadPendingDays();
    }
  };

  const finish = () => {
    refreshAfterJustification();
    leave();
  };

  const submit = (input: JustifyDayInput): Promise<DayJustification> =>
    justify(forMember ? memberId : null, { date, ...input });

  const handleSending = useCallback((value: boolean) => setSending(value), []);

  // --- Cabeçalho -----------------------------------------------------------------------------
  const title = validDate
    ? t("justificativa:modal.title", { date: lowerFirst(formatYmdLong(date)) })
    : t("justificativa:actions.justify");
  const documentTitle = validDate ? t("justificativa:modal.title", { date: formatYmdShort(date) }) : title;
  const mode: JustifyDayMode = forMember || isOwner ? "direct" : "request";

  const backButton = (
    <Button variant="secondary" onClick={leave}>
      {t("justificativa:page.backTo", { origin: originLabel })}
    </Button>
  );

  // --- Corpo ---------------------------------------------------------------------------------
  let subtitle: ReactNode = null;
  let body: ReactNode = null;
  let bar: ReactNode = null;

  /** Regra conhecida no cliente que impede justificar (o formulário não aparece). */
  const unavailableReason = (): string | null => {
    const today = todayInZone(timeZone, applyServerOffset(serverOffset));
    const isSelf = member !== null && member.memberId === activeCompany?.myAccess.memberId;
    if (companyBlocked) return t("empresa:blocked.createReason");
    if (!forMember) {
      const range = manualWindow(today, activeCompany?.manualRetroDays ?? 0, me?.joinedAt, timeZone);
      return isInManualWindow(date, range) ? null : t("justificativa:page.outOfWindow");
    }
    // Mesma permissão da análise: gerente não justifica o próprio dia; o responsável pode
    if (isSelf && !isOwner) return t("justificativa:modal.errorForbidden");
    if (member && date < toYmdInZone(member.joinedAt, timeZone))
      return t("justificativa:page.beforeJoined", { name: member.name });
    return null;
  };

  if (forMember && !validMember) {
    body = (
      <ErrorState title={t("equipes:collaborator.notFound")} message={t("equipes:collaborator.notFoundText")} />
    );
  } else if (!validDate) {
    body = (
      <EmptyState
        icon={CalendarX2}
        title={t("justificativa:page.invalidDay")}
        action={backButton}
        className="rounded-card border border-separator bg-surface shadow-sm"
      />
    );
  } else if (forMember && !member && (loadingMember || !memberError)) {
    body = <LoadingState lines={4} />;
    bar = (
      <FormActionBar aboveTabBar>
        <Button variant="secondary" onClick={leave}>
          {t("comum:cancel")}
        </Button>
        <Button aria-disabled="true">{t("justificativa:modal.submitDirect")}</Button>
      </FormActionBar>
    );
  } else if (forMember && !member) {
    body = <ErrorState message={memberError} onRetry={() => void loadMember()} retrying={loadingMember} />;
  } else {
    const reason = unavailableReason();
    if (reason !== null) {
      body = <Notice variant="warning">{reason}</Notice>;
      bar = <FormActionBar aboveTabBar>{backButton}</FormActionBar>;
    } else {
      subtitle =
        mode === "request" ? (
          t("justificativa:modal.descriptionRequest")
        ) : member ? (
          <Trans
            i18nKey="justificativa:modal.descriptionDirectMember"
            values={{ name: member.name }}
            components={{ strong: <strong className="font-bold text-text" /> }}
          />
        ) : (
          t("justificativa:modal.descriptionDirectSelf")
        );
      body = (
        <div className="rounded-card border border-separator bg-surface p-4 shadow-sm lg:p-6">
          <JustifyDayForm
            id={FORM_ID}
            mode={mode}
            memberName={member?.name}
            submit={submit}
            onDone={finish}
            onConflict={finish}
            onSendingChange={handleSending}
          />
        </div>
      );
      bar = (
        <FormActionBar
          aboveTabBar
          note={offline ? t("comum:availableOnline") : undefined}
          noteId={offline ? OFFLINE_NOTE_ID : undefined}
        >
          <Button
            variant="secondary"
            aria-disabled={sending || undefined}
            onClick={() => {
              if (!sending) leave();
            }}
          >
            {t("comum:cancel")}
          </Button>
          <Button
            type="submit"
            form={FORM_ID}
            loading={sending}
            loadingText={
              mode === "direct" ? t("justificativa:modal.submittingDirect") : t("justificativa:modal.submittingRequest")
            }
            aria-disabled={offline || undefined}
            aria-describedby={offline ? OFFLINE_NOTE_ID : undefined}
            onClick={(event) => {
              // Sem conexão: a ação fica indisponível (o formulário e o que foi digitado continuam)
              if (offline) event.preventDefault();
            }}
          >
            {mode === "direct" ? t("justificativa:modal.submitDirect") : t("justificativa:modal.submitRequest")}
          </Button>
        </FormActionBar>
      );
    }
  }

  return (
    <div className="flex max-w-form flex-col">
      <PageHeader
        title={title}
        documentTitle={documentTitle}
        subtitle={subtitle ?? undefined}
        backTo={backTo}
        backLabel={originLabel}
        onBack={leave}
        backDisabled={sending}
      />
      {body}
      {bar}
    </div>
  );
};

export default JustifyDayPage;

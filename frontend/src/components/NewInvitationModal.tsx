import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Check, CircleCheck, Copy, Link as LinkIcon, Mail, Share2 } from "lucide-react";
import { useCompany } from "../hooks/useCompany";
import { useInvitations } from "../hooks/useInvitations";
import { useInviteSharing } from "../hooks/useInviteSharing";
import { usePositions } from "../hooks/usePositions";
import { useRole } from "../hooks/useRole";
import { fieldErrorsOf, isPlanLimitError, toErrorMessage } from "../Services/apiClient";
import type { InvitationInfo } from "../types/invitation";
import type { TeamRef } from "../types/team";
import { DEFAULT_TIME_ZONE, formatYmdNumeric, toYmdInZone } from "../utils/dateTime";
import { notifySuccess } from "../utils/notify";
import { freeSeats, planOf } from "../utils/plan";
import { isValidEmail } from "../utils/validation";
import { Button } from "./Button";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { NoActivePositionsHelp } from "./NoActivePositionsHelp";
import { Notice } from "./Notice";
import { NumberStepper } from "./NumberStepper";
import { PlanLimitError } from "./PlanLimitError";
import { PlanUsage } from "./PlanUsage";
import { Select } from "./Select";
import { TextField } from "./TextField";
import { UpgradeLink } from "./UpgradeLink";

export const INVITE_MIN_DAYS = 1;
export const INVITE_MAX_DAYS = 30;
const DEFAULT_DAYS = 7;
/** Vagas por convite (feature 004): 1–500, padrão 1. */
export const INVITE_MIN_USES = 1;
export const INVITE_MAX_USES = 500;
/** "Copiado" volta a "Copiar link" depois de 2 s. */
const COPIED_FEEDBACK_MS = 2_000;

interface NewInviteErrors {
  positionId?: string;
  teamId?: string;
  expiresInDays?: string;
  maxUses?: string;
  inviteeEmail?: string;
}

export interface NewInvitationModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Equipe fixa (gestão da equipe): campo somente leitura "Equipe" */
  team?: TeamRef | null;
  /** Equipes da seleção opcional "Equipe" (responsável em `/company/invitations`) */
  teamOptions?: TeamRef[];
}

/**
 * Gerar convite (components.md §11/§12.11, mockup teams.html 8): cargo, equipe (fixa ou
 * opcional) e validade 1–30 dias; depois mostra o link para copiar/compartilhar.
 */
export const NewInvitationModal = ({ open, onOpenChange, team = null, teamOptions = [] }: NewInvitationModalProps) => {
  const { t } = useTranslation();
  const { activeCompany, reloadActiveCompany } = useCompany();
  const { isOwner } = useRole();
  const { create } = useInvitations();
  // Só cargos ativos (padrão `status=active`): arquivados não recebem convites
  const { positions, loaded: positionsLoaded, load: loadPositions, loading: positionsLoading } = usePositions();
  const { share, copy, shareSupported } = useInviteSharing();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const companyName = activeCompany?.name ?? "";

  const [positionId, setPositionId] = useState("");
  const [teamId, setTeamId] = useState("");
  const [days, setDays] = useState(String(DEFAULT_DAYS));
  const [uses, setUses] = useState(String(INVITE_MIN_USES));
  const [inviteeEmail, setInviteeEmail] = useState("");
  const [errors, setErrors] = useState<NewInviteErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  /** Recusa por limite do plano (422 `plan_limit_members`) */
  const [limitError, setLimitError] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [created, setCreated] = useState<InvitationInfo | null>(null);
  const [copied, setCopied] = useState(false);
  const positionRef = useRef<HTMLSelectElement>(null);
  const teamRef = useRef<HTMLSelectElement>(null);
  const daysRef = useRef<HTMLInputElement>(null);
  const usesRef = useRef<HTMLInputElement>(null);
  const emailRef = useRef<HTMLInputElement>(null);
  // Feature 007 (§17.11): com email válido o botão vira "Gerar e enviar convite"
  const trimmedEmail = inviteeEmail.trim();
  const sendsEmail = trimmedEmail !== "" && isValidEmail(trimmedEmail);

  // Vagas livres do plano (feature 004): máximo do campo = min(500, vagas livres)
  const plan = planOf(activeCompany);
  const seats = plan ? freeSeats(plan.limits.maxMembers, plan.usage) : null;
  const maxUses = seats === null ? INVITE_MAX_USES : Math.min(INVITE_MAX_USES, seats);
  const noSeats = seats !== null && seats <= 0;

  // Cada abertura começa um convite novo
  useEffect(() => {
    if (!open) return;
    setCreated(null);
    setCopied(false);
    setErrors({});
    setFormError(null);
    setLimitError(null);
    setUses(String(INVITE_MIN_USES));
    setDays(String(DEFAULT_DAYS));
    setPositionId("");
    setTeamId("");
    setInviteeEmail("");
    void loadPositions();
  }, [open, loadPositions]);

  useEffect(() => {
    if (!copied) return undefined;
    const timer = setTimeout(() => setCopied(false), COPIED_FEEDBACK_MS);
    return () => clearTimeout(timer);
  }, [copied]);

  const chosenTeam: TeamRef | null = team ?? teamOptions.find((item) => String(item.teamId) === teamId) ?? null;
  const chosenPosition = positions.find((item) => String(item.positionId) === positionId) ?? null;

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (noSeats) return;
    setFormError(null);
    setLimitError(null);
    const next: NewInviteErrors = {};
    const parsedDays = Number(days);
    const parsedUses = Number(uses);
    if (!positionId) next.positionId = t("convites:errors.position");
    if (!Number.isInteger(parsedDays) || parsedDays < INVITE_MIN_DAYS || parsedDays > INVITE_MAX_DAYS)
      next.expiresInDays = t("convites:errors.days", { min: INVITE_MIN_DAYS, max: INVITE_MAX_DAYS });
    if (uses.trim() === "" || !Number.isInteger(parsedUses) || parsedUses < INVITE_MIN_USES || parsedUses > maxUses)
      next.maxUses = t("convites:errors.maxUses", { count: maxUses });
    if (trimmedEmail !== "" && !isValidEmail(trimmedEmail)) next.inviteeEmail = t("convites:inviteeEmailError");
    setErrors(next);
    if (next.positionId) {
      positionRef.current?.focus();
      return;
    }
    if (next.expiresInDays) {
      daysRef.current?.focus();
      return;
    }
    if (next.maxUses) {
      usesRef.current?.focus();
      return;
    }
    if (next.inviteeEmail) {
      emailRef.current?.focus();
      return;
    }
    setCreating(true);
    try {
      const invitation = await create({
        positionId: Number(positionId),
        ...(chosenTeam ? { teamId: chosenTeam.teamId } : {}),
        expiresInDays: parsedDays,
        maxUses: parsedUses,
        ...(sendsEmail ? { inviteeEmail: trimmedEmail } : {}),
      });
      setCreated(invitation);
      notifySuccess(t("convites:created"));
      // Vagas reservadas mudaram: atualiza `company.plan`
      void reloadActiveCompany();
    } catch (err) {
      if (isPlanLimitError(err)) {
        setErrors({});
        setLimitError(err.mensagem);
        return;
      }
      const fields = fieldErrorsOf(err);
      const apiErrors: NewInviteErrors = {
        positionId: fields.positionid,
        teamId: fields.teamid,
        expiresInDays: fields.expiresindays,
        maxUses: fields.maxuses,
        inviteeEmail: fields.inviteeemail,
      };
      setErrors(apiErrors);
      if (apiErrors.teamId && !team) teamRef.current?.focus();
      else if (apiErrors.maxUses) usesRef.current?.focus();
      else if (apiErrors.inviteeEmail) emailRef.current?.focus();
      // Equipe fixa não tem campo editável: o erro dela vai para o aviso geral
      if (
        !apiErrors.positionId &&
        !apiErrors.expiresInDays &&
        !apiErrors.maxUses &&
        !apiErrors.inviteeEmail &&
        (!apiErrors.teamId || team)
      ) {
        setFormError(apiErrors.teamId ?? toErrorMessage(err));
      }
    } finally {
      setCreating(false);
    }
  };

  const handleCopy = async (invitation: InvitationInfo) => {
    if (await copy(invitation)) setCopied(true);
  };

  const positionLabel = (name: string, recordsPunches: boolean | undefined): string =>
    recordsPunches === false ? t("convites:fields.positionNoPunch", { position: name }) : name;

  return (
    <Modal open={open} onOpenChange={onOpenChange}>
      <ModalContent>
        {created ? (
          <>
            <ModalHeader>
              <ModalTitle>{t("convites:createdTitle")}</ModalTitle>
              <ModalDescription>
                {created.team
                  ? t("convites:createdTextTeam", {
                      company: companyName,
                      position: created.position.name,
                      team: created.team.name,
                      date: formatYmdNumeric(toYmdInZone(created.expiresAt, timeZone)),
                    })
                  : t("convites:createdText", {
                      company: companyName,
                      position: created.position.name,
                      date: formatYmdNumeric(toYmdInZone(created.expiresAt, timeZone)),
                    })}
              </ModalDescription>
            </ModalHeader>
            <ModalBody>
              {created.inviteeEmail && (
                <Notice variant="success" icon={CircleCheck} role={null}>
                  <span className="[overflow-wrap:anywhere]">
                    <Trans
                      i18nKey="convites:emailSentNotice"
                      values={{ email: created.inviteeEmail }}
                      components={{ strong: <strong className="font-bold" /> }}
                    />
                  </span>
                </Notice>
              )}
              <TextField
                label={t("convites:link")}
                readOnly
                value={created.url}
                className="font-mono text-[0.8125rem] break-all"
                onFocus={(event) => event.target.select()}
              />
              <p role="status" className="text-caption text-muted">
                {copied ? t("convites:copiedStatus") : ""}
              </p>
            </ModalBody>
            <ModalFooter>
              <Button
                variant="secondary"
                onClick={() => void handleCopy(created)}
                icon={copied ? <Check aria-hidden="true" className="size-5" /> : <Copy aria-hidden="true" className="size-5" />}
              >
                {copied ? t("convites:copiedButton") : t("convites:copy")}
              </Button>
              {shareSupported && (
                <Button onClick={() => void share(created)} icon={<Share2 aria-hidden="true" className="size-5" />}>
                  {t("convites:shareButton")}
                </Button>
              )}
            </ModalFooter>
          </>
        ) : (
          <>
            <ModalHeader>
              <ModalTitle>{t("convites:newTitle")}</ModalTitle>
              <ModalDescription>{team ? t("convites:newDescriptionTeam") : t("convites:newDescription")}</ModalDescription>
            </ModalHeader>
            <form noValidate onSubmit={(event) => void handleSubmit(event)}>
              <ModalBody>
                {formError && (
                  <p role="alert" className="text-body-sm font-[550] text-danger">
                    {formError}
                  </p>
                )}
                {team ? (
                  <TextField label={t("convites:fields.team")} readOnly value={team.name} />
                ) : (
                  teamOptions.length > 0 && (
                    <Select
                      ref={teamRef}
                      label={t("convites:fields.team")}
                      optional
                      value={teamId}
                      onChange={(event) => setTeamId(event.target.value)}
                      error={errors.teamId}
                      help={t("convites:fields.teamHelp")}
                    >
                      <option value="">{t("convites:fields.noTeam")}</option>
                      {teamOptions.map((item) => (
                        <option key={item.teamId} value={item.teamId}>
                          {item.name}
                        </option>
                      ))}
                    </Select>
                  )
                )}
                <Select
                  ref={positionRef}
                  label={t("convites:fields.position")}
                  value={positionId}
                  onChange={(event) => setPositionId(event.target.value)}
                  error={errors.positionId}
                  help={
                    positionsLoading && positions.length === 0 ? (
                      t("comum:loading")
                    ) : positionsLoaded.active && positions.length === 0 ? (
                      <NoActivePositionsHelp />
                    ) : undefined
                  }
                >
                  <option value="">{t("convites:fields.positionPlaceholder")}</option>
                  {positions.map((position) => (
                    <option key={position.positionId} value={position.positionId}>
                      {positionLabel(position.name, position.recordsPunches)}
                    </option>
                  ))}
                </Select>
                <TextField
                  ref={daysRef}
                  label={t("convites:fields.days")}
                  type="number"
                  inputMode="numeric"
                  min={INVITE_MIN_DAYS}
                  max={INVITE_MAX_DAYS}
                  help={t("convites:fields.daysHelp", { min: INVITE_MIN_DAYS, max: INVITE_MAX_DAYS })}
                  value={days}
                  onChange={(event) => setDays(event.target.value)}
                  error={errors.expiresInDays}
                />
                {noSeats ? (
                  <div className="flex flex-col gap-0.5 rounded-control bg-surface-2 px-3.5 py-3">
                    <p id="convite-sem-vagas" className="text-body-sm text-text">
                      {plan && plan.usage.reservedSeats > 0
                        ? t("plano:limit.noSeats", {
                            members: plan.usage.members,
                            reserved: plan.usage.reservedSeats,
                            limit: plan.limits.maxMembers ?? 0,
                          })
                        : t("plano:limit.noSeatsNoReserved", {
                            members: plan?.usage.members ?? 0,
                            limit: plan?.limits.maxMembers ?? 0,
                          })}
                    </p>
                    <UpgradeLink canManage={isOwner} />
                  </div>
                ) : (
                  <div className="flex flex-col gap-3">
                    <NumberStepper
                      ref={usesRef}
                      label={t("convites:fields.maxUses")}
                      value={uses}
                      onChange={(value) => {
                        setUses(value);
                        setLimitError(null);
                      }}
                      min={INVITE_MIN_USES}
                      max={maxUses}
                      decreaseLabel={t("convites:fields.decrease")}
                      increaseLabel={t("convites:fields.increase")}
                      help={
                        seats === null
                          ? t("convites:fields.maxUsesHelpUnlimited", { max: maxUses })
                          : t("convites:fields.maxUsesHelp", { max: maxUses })
                      }
                      error={errors.maxUses}
                    />
                    {/* Uso do plano para todos os papéis — o gerente não vê em outro lugar (REVIEW T050, A-11) */}
                    {plan && (
                      <PlanUsage
                        kind="members"
                        used={plan.usage.members}
                        reserved={plan.usage.reservedSeats}
                        limit={plan.limits.maxMembers}
                        showBar={false}
                      />
                    )}
                  </div>
                )}
                <TextField
                  ref={emailRef}
                  label={t("convites:inviteeEmail")}
                  optional
                  type="email"
                  name="inviteeEmail"
                  autoComplete="off"
                  inputMode="email"
                  maxLength={254}
                  help={t("convites:inviteeEmailHelp")}
                  value={inviteeEmail}
                  onChange={(event) => {
                    setInviteeEmail(event.target.value);
                    if (errors.inviteeEmail) setErrors((previous) => ({ ...previous, inviteeEmail: undefined }));
                  }}
                  error={errors.inviteeEmail}
                />
                {chosenTeam && chosenPosition && (
                  <Notice variant="info">
                    {t("convites:teamPreview", {
                      company: companyName,
                      position: chosenPosition.name,
                      team: chosenTeam.name,
                    })}
                  </Notice>
                )}
                {limitError && <PlanLimitError message={limitError} canManage={isOwner} />}
              </ModalBody>
              <ModalFooter>
                <Button variant="secondary" onClick={() => onOpenChange(false)} disabled={creating}>
                  {t("comum:cancel")}
                </Button>
                <Button
                  type="submit"
                  loading={creating}
                  loadingText={t("convites:creating")}
                  aria-disabled={noSeats || undefined}
                  aria-describedby={noSeats ? "convite-sem-vagas" : undefined}
                  icon={
                    sendsEmail ? (
                      <Mail aria-hidden="true" className="size-5" />
                    ) : (
                      <LinkIcon aria-hidden="true" className="size-5" />
                    )
                  }
                >
                  {sendsEmail ? t("convites:createAndSend") : t("convites:createLink")}
                </Button>
              </ModalFooter>
            </form>
          </>
        )}
      </ModalContent>
    </Modal>
  );
};

export default NewInvitationModal;

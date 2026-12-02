import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Check, Copy, Share2 } from "lucide-react";
import { useCompany } from "../hooks/useCompany";
import { useInvitations } from "../hooks/useInvitations";
import { useInviteSharing } from "../hooks/useInviteSharing";
import { usePositions } from "../hooks/usePositions";
import { fieldErrorsOf, toErrorMessage } from "../Services/apiClient";
import type { InvitationInfo } from "../types/invitation";
import type { TeamRef } from "../types/team";
import { DEFAULT_TIME_ZONE, formatYmdNumeric, toYmdInZone } from "../utils/dateTime";
import { notifySuccess } from "../utils/notify";
import { Button } from "./Button";
import { Modal, ModalBody, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { Notice } from "./Notice";
import { Select } from "./Select";
import { TextField } from "./TextField";

export const INVITE_MIN_DAYS = 1;
export const INVITE_MAX_DAYS = 30;
const DEFAULT_DAYS = 7;
/** "Copiado" volta a "Copiar link" depois de 2 s. */
const COPIED_FEEDBACK_MS = 2_000;

interface NewInviteErrors {
  positionId?: string;
  teamId?: string;
  expiresInDays?: string;
}

export interface NewInvitationModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Equipe fixa (gestão da equipe): campo somente leitura "Equipe" */
  team?: TeamRef | null;
  /** Equipes da seleção opcional "Equipe" (responsável em `/empresa/convites`) */
  teamOptions?: TeamRef[];
}

/**
 * Gerar convite (components.md §11/§12.11, mockup teams.html 8): cargo, equipe (fixa ou
 * opcional) e validade 1–30 dias; depois mostra o link para copiar/compartilhar.
 */
export const NewInvitationModal = ({ open, onOpenChange, team = null, teamOptions = [] }: NewInvitationModalProps) => {
  const { t } = useTranslation();
  const { activeCompany } = useCompany();
  const { create } = useInvitations();
  const { positions, load: loadPositions, loading: positionsLoading } = usePositions();
  const { share, copy, shareSupported } = useInviteSharing();
  const timeZone = activeCompany?.timeZone ?? DEFAULT_TIME_ZONE;
  const companyName = activeCompany?.name ?? "";

  const [positionId, setPositionId] = useState("");
  const [teamId, setTeamId] = useState("");
  const [days, setDays] = useState(String(DEFAULT_DAYS));
  const [errors, setErrors] = useState<NewInviteErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [created, setCreated] = useState<InvitationInfo | null>(null);
  const [copied, setCopied] = useState(false);
  const positionRef = useRef<HTMLSelectElement>(null);
  const teamRef = useRef<HTMLSelectElement>(null);
  const daysRef = useRef<HTMLInputElement>(null);

  // Cada abertura começa um convite novo
  useEffect(() => {
    if (!open) return;
    setCreated(null);
    setCopied(false);
    setErrors({});
    setFormError(null);
    setDays(String(DEFAULT_DAYS));
    setPositionId("");
    setTeamId("");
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
    setFormError(null);
    const next: NewInviteErrors = {};
    const parsedDays = Number(days);
    if (!positionId) next.positionId = t("convites:errors.position");
    if (!Number.isInteger(parsedDays) || parsedDays < INVITE_MIN_DAYS || parsedDays > INVITE_MAX_DAYS)
      next.expiresInDays = t("convites:errors.days", { min: INVITE_MIN_DAYS, max: INVITE_MAX_DAYS });
    setErrors(next);
    if (next.positionId) {
      positionRef.current?.focus();
      return;
    }
    if (next.expiresInDays) {
      daysRef.current?.focus();
      return;
    }
    setCreating(true);
    try {
      const invitation = await create({
        positionId: Number(positionId),
        ...(chosenTeam ? { teamId: chosenTeam.teamId } : {}),
        expiresInDays: parsedDays,
      });
      setCreated(invitation);
      notifySuccess(t("convites:created"));
    } catch (err) {
      const fields = fieldErrorsOf(err);
      const apiErrors: NewInviteErrors = {
        positionId: fields.positionid,
        teamId: fields.teamid,
        expiresInDays: fields.expiresindays,
      };
      setErrors(apiErrors);
      if (apiErrors.teamId && !team) teamRef.current?.focus();
      // Equipe fixa não tem campo editável: o erro dela vai para o aviso geral
      if (!apiErrors.positionId && !apiErrors.expiresInDays && (!apiErrors.teamId || team)) {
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
                  help={positionsLoading && positions.length === 0 ? t("comum:loading") : undefined}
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
                {chosenTeam && chosenPosition && (
                  <Notice variant="info">
                    {t("convites:teamPreview", {
                      company: companyName,
                      position: chosenPosition.name,
                      team: chosenTeam.name,
                    })}
                  </Notice>
                )}
              </ModalBody>
              <ModalFooter>
                <Button variant="secondary" onClick={() => onOpenChange(false)} disabled={creating}>
                  {t("comum:cancel")}
                </Button>
                <Button type="submit" loading={creating} loadingText={t("convites:creating")}>
                  {t("convites:create")}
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

import { useCallback, useEffect, useId, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import "../i18n/gestao";
import { Check, Search, ShieldPlus, UserPlus, X } from "lucide-react";
import { useConnectivity } from "../hooks/useConnectivity";
import { useMembers } from "../hooks/useMembers";
import { useTeam } from "../hooks/useTeam";
import { toErrorMessage } from "../Services/apiClient";
import type { MemberInfo } from "../types/member";
import type { MemberPick } from "../types/team";
import { cn } from "../utils/cn";
import { joinNames, matchesSearch } from "../utils/search";
import { Avatar } from "./Avatar";
import { Button } from "./Button";
import { EmptyState } from "./EmptyState";
import { ErrorState } from "./ErrorState";
import { LoadingState } from "./LoadingState";
import { Modal, ModalBody, ModalClose, ModalContent, ModalDescription, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { Notice } from "./Notice";
import { SearchField } from "./SearchField";

/** Espera entre digitar e buscar no servidor (components.md §12.7). */
export const PICKER_SEARCH_DEBOUNCE_MS = 300;
/** Limite de candidatos devolvidos pela API. */
export const PICKER_MAX_RESULTS = 50;

export type MemberPickerMode = "multiple" | "single";
export type MemberPickerSource = "candidates" | "activeMembers";

export interface MemberPickerModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  teamId: number;
  teamName: string;
  /** `multiple` = caixas (incluir colaboradores); `single` = rádio (designar gerente) */
  mode?: MemberPickerMode;
  /**
   * `candidates` = `GET teams/{id}/candidates?search=` (busca no servidor);
   * `activeMembers` = `GET members?status=active` filtrado no cliente
   */
  source?: MemberPickerSource;
  /** Membros que não podem ser escolhidos (ex.: gerentes atuais) */
  excludeIds?: number[];
  /**
   * Confirma a seleção. Resolver fecha o modal; rejeitar mostra o erro no topo e mantém o modal
   * aberto com a seleção (ex.: 422 de membro desativado nesse meio-tempo).
   */
  onConfirm: (memberIds: number[]) => Promise<void>;
}

const NO_IDS: number[] = [];

const toPick = (member: MemberInfo): MemberPick => ({
  memberId: member.memberId,
  name: member.name,
  position: member.position?.name ?? null,
  teams: member.teams.map((team) => team.name),
});

/**
 * Escolha de membros para a equipe (components.md §12.7, mockup teams.html 6–7): busca com
 * foco inicial, chips dos selecionados, linhas de 56 px com o `input` nativo (caixa ou rádio)
 * e legenda "Cargo · também em …", contagem anunciada e rodapé com o motivo do botão
 * desabilitado.
 */
export const MemberPickerModal = ({
  open,
  onOpenChange,
  teamId,
  teamName,
  mode = "multiple",
  source = "candidates",
  excludeIds = NO_IDS,
  onConfirm,
}: MemberPickerModalProps) => {
  const { t } = useTranslation();
  const { isOnline } = useConnectivity();
  const { searchCandidates } = useTeam();
  const { members, load: loadMembers, loading: membersLoading, error: membersError } = useMembers();
  const listId = useId();
  const hintId = `${listId}-dica`;
  const offlineId = `${listId}-offline`;
  const searchRef = useRef<HTMLInputElement>(null);

  const [term, setTerm] = useState("");
  const [query, setQuery] = useState("");
  const [results, setResults] = useState<MemberPick[]>([]);
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selected, setSelected] = useState<MemberPick[]>([]);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [trackedOpen, setTrackedOpen] = useState(open);
  const requestId = useRef(0);
  const multiple = mode === "multiple";

  // Cada abertura começa limpa
  if (trackedOpen !== open) {
    setTrackedOpen(open);
    if (open) {
      setTerm("");
      setQuery("");
      setResults([]);
      setSelected([]);
      setLoadError(null);
      setSubmitError(null);
    }
  }

  // Debounce da busca no servidor
  useEffect(() => {
    if (!open || source !== "candidates") return undefined;
    const timer = setTimeout(() => setQuery(term), term === query ? 0 : PICKER_SEARCH_DEBOUNCE_MS);
    return () => clearTimeout(timer);
  }, [open, source, term, query]);

  const fetchCandidates = useCallback(
    async (search: string) => {
      const ticket = ++requestId.current;
      setLoading(true);
      setLoadError(null);
      try {
        const list = await searchCandidates(teamId, search);
        if (ticket === requestId.current) setResults(list);
      } catch (err) {
        if (ticket === requestId.current) setLoadError(toErrorMessage(err));
      } finally {
        if (ticket === requestId.current) setLoading(false);
      }
    },
    [searchCandidates, teamId],
  );

  const fetchMembers = useCallback(() => loadMembers("active"), [loadMembers]);

  useEffect(() => {
    if (!open || source !== "candidates") return;
    void fetchCandidates(query);
  }, [open, source, query, fetchCandidates]);

  useEffect(() => {
    if (!open || source !== "activeMembers") return;
    void fetchMembers();
  }, [open, source, fetchMembers]);

  const visible = useMemo<MemberPick[]>(() => {
    if (source === "candidates") return results.filter((item) => !excludeIds.includes(item.memberId));
    return members
      .filter((member) => member.status === "active" && !excludeIds.includes(member.memberId))
      .filter((member) => matchesSearch(member.name, term))
      .map(toPick);
  }, [source, results, members, excludeIds, term]);

  const totalAvailable = results.length;
  const listLoading = source === "candidates" ? loading : membersLoading;
  const listError = source === "candidates" ? loadError : membersError;
  const selectedIds = selected.map((item) => item.memberId);
  const count = selected.length;
  const searching = term.trim() !== "";
  const offline = !isOnline;
  const busy = submitting;

  const toggle = (item: MemberPick) => {
    setSubmitError(null);
    if (!multiple) {
      setSelected([item]);
      return;
    }
    setSelected((previous) =>
      previous.some((entry) => entry.memberId === item.memberId)
        ? previous.filter((entry) => entry.memberId !== item.memberId)
        : [...previous, item],
    );
  };

  const caption = (item: MemberPick): string => {
    const parts = [item.position ?? t("equipes:picker.noPosition")];
    parts.push(
      item.teams.length > 0
        ? t("equipes:picker.alsoIn", { teams: joinNames(item.teams) })
        : t("equipes:picker.noTeam"),
    );
    return parts.join(" · ");
  };

  const handleConfirm = async () => {
    if (count === 0 || busy || offline) return;
    setSubmitting(true);
    setSubmitError(null);
    try {
      await onConfirm(selectedIds);
      onOpenChange(false);
    } catch (err) {
      setSubmitError(toErrorMessage(err));
    } finally {
      setSubmitting(false);
    }
  };

  const clearSearch = () => {
    setTerm("");
    searchRef.current?.focus();
  };

  const title = multiple ? t("equipes:picker.includeTitle") : t("equipes:picker.managerTitle");
  const confirmLabel = multiple
    ? count > 0
      ? t("equipes:picker.include", { count })
      : t("equipes:picker.includeNone")
    : t("equipes:picker.designate");
  const disabledReason = offline ? t("comum:availableOnline") : count === 0 ? t("equipes:picker.selectHint", { context: mode }) : null;

  const list = (() => {
    if (listLoading && visible.length === 0) return <LoadingState lines={4} label={t("equipes:picker.loading")} />;
    if (listError && visible.length === 0) {
      return (
        <ErrorState
          message={listError}
          className="py-4"
          onRetry={() => void (source === "candidates" ? fetchCandidates(query) : fetchMembers())}
          retrying={listLoading}
        />
      );
    }
    if (visible.length === 0) {
      return searching ? (
        <div role="status">
          <EmptyState
            icon={Search}
            className="py-4"
            title={t("equipes:picker.emptySearch", { term: term.trim() })}
            description={source === "candidates" ? t("equipes:picker.emptySearchText") : undefined}
            action={
              <Button variant="secondary" size="sm" onClick={clearSearch}>
                {t("equipes:search.clear")}
              </Button>
            }
          />
        </div>
      ) : (
        <div role="status">
          <EmptyState
            icon={UserPlus}
            className="py-4"
            title={source === "candidates" ? t("equipes:picker.emptyAll") : t("equipes:picker.emptyManagers")}
          />
        </div>
      );
    }
    return (
      <fieldset aria-busy={listLoading || undefined} disabled={busy}>
        <legend className="sr-only">{t("equipes:picker.legend")}</legend>
        <ul className="flex flex-col">
          {visible.map((item) => {
            const checked = selectedIds.includes(item.memberId);
            const inputId = `${listId}-${item.memberId}`;
            return (
              <li key={item.memberId}>
                <label
                  htmlFor={inputId}
                  className={cn(
                    "flex min-h-14 cursor-pointer items-center gap-3 rounded-control px-2 py-2 hover:bg-surface-2 active:bg-pressed",
                    checked && "bg-primary-soft hover:bg-primary-soft",
                  )}
                >
                  <input
                    id={inputId}
                    type={multiple ? "checkbox" : "radio"}
                    name={multiple ? undefined : `${listId}-gerente`}
                    className="peer sr-only"
                    checked={checked}
                    onChange={() => toggle(item)}
                  />
                  <span
                    aria-hidden="true"
                    className={cn(
                      "grid size-checkbox shrink-0 place-items-center border-2 peer-focus-visible:outline-3 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-focus",
                      multiple ? "rounded-sm" : "rounded-full",
                      checked ? "border-primary bg-primary text-on-primary" : "border-border bg-surface",
                    )}
                  >
                    {checked &&
                      (multiple ? (
                        <Check className="size-4" strokeWidth={3} />
                      ) : (
                        <span className="size-2.5 rounded-full bg-on-primary" />
                      ))}
                  </span>
                  <Avatar name={item.name} />
                  <span className="flex min-w-0 flex-1 flex-col">
                    <span className="font-[650] break-words text-text">{item.name}</span>
                    <span className="text-caption text-muted">{caption(item)}</span>
                  </span>
                </label>
              </li>
            );
          })}
        </ul>
      </fieldset>
    );
  })();

  return (
    <Modal open={open} onOpenChange={(next) => (!busy || next ? onOpenChange(next) : undefined)}>
      <ModalContent
        onOpenAutoFocus={(event) => {
          event.preventDefault();
          searchRef.current?.focus();
        }}
      >
        <ModalHeader>
          <ModalTitle>{title}</ModalTitle>
          <ModalDescription>{t("equipes:picker.team", { name: teamName })}</ModalDescription>
        </ModalHeader>
        <ModalBody>
          {submitError && (
            <Notice variant="danger" role="alert">
              {submitError}
            </Notice>
          )}
          {offline && <Notice variant="offline">{t("comum:availableOnline")}</Notice>}
          <SearchField
            ref={searchRef}
            label={t("equipes:picker.search")}
            placeholder={t("equipes:search.placeholder")}
            value={term}
            onChange={setTerm}
            disabled={busy}
          />
          {multiple && count > 0 && (
            <div className="flex flex-wrap items-center gap-2">
              <span className="text-caption text-muted">{t("equipes:picker.selected")}</span>
              {selected.map((item) => (
                <span
                  key={item.memberId}
                  className="inline-flex min-h-touch items-center gap-1 rounded-sm bg-primary-soft pl-2.5 text-body-sm font-semibold text-primary"
                >
                  {item.name}
                  <button
                    type="button"
                    disabled={busy}
                    aria-label={t("equipes:picker.unselect", { name: item.name })}
                    onClick={() => toggle(item)}
                    className="inline-grid size-touch place-items-center rounded-full hover:bg-surface-2 active:bg-pressed"
                  >
                    <X aria-hidden="true" className="size-3.5" />
                  </button>
                </span>
              ))}
            </div>
          )}
          {list}
          {source === "candidates" && totalAvailable >= PICKER_MAX_RESULTS && (
            <p className="text-caption text-muted">{t("equipes:picker.limit", { max: PICKER_MAX_RESULTS })}</p>
          )}
          <p className="sr-only" aria-live="polite">
            {multiple ? t("equipes:picker.selectedCount", { count }) : (selected[0]?.name ?? "")}
          </p>
        </ModalBody>
        <ModalFooter>
          <ModalClose asChild>
            <Button variant="secondary" disabled={busy}>
              {t("comum:cancel")}
            </Button>
          </ModalClose>
          <div className="flex flex-col gap-1">
            <Button
              loading={submitting}
              loadingText={multiple ? t("equipes:picker.including") : t("equipes:picker.designating")}
              disabled={count === 0 || offline}
              aria-describedby={disabledReason ? (offline ? offlineId : hintId) : undefined}
              icon={
                multiple ? (
                  <UserPlus aria-hidden="true" className="size-5" />
                ) : (
                  <ShieldPlus aria-hidden="true" className="size-5" />
                )
              }
              onClick={() => void handleConfirm()}
              className="w-full"
            >
              {confirmLabel}
            </Button>
            {disabledReason && (
              <p id={offline ? offlineId : hintId} className="text-center text-caption text-muted">
                {disabledReason}
              </p>
            )}
          </div>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
};

export default MemberPickerModal;

import { useEffect, useState } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Barcode, CalendarClock, CircleArrowDown, CreditCard, Lock, Pencil, QrCode, TriangleAlert } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import "../i18n/pagamento";
import { useAuth } from "../hooks/useAuth";
import { useBilling } from "../hooks/useBilling";
import { usePlan } from "../hooks/usePlan";
import { toErrorMessage } from "../Services/apiClient";
import type { PaymentInfo, PaymentMethod } from "../types/payment";
import type { PlanOverview } from "../types/plan";
import { formatYmdDayMonth, formatYmdNumeric } from "../utils/dateTime";
import { notifyError, notifySuccess } from "../utils/notify";
import { formatCents } from "../utils/plan";
import { BillingProfileForm } from "./BillingProfileForm";
import { Button } from "./Button";
import { ConfirmModal } from "./ConfirmModal";
import { ErrorState } from "./ErrorState";
import { LoadingState } from "./LoadingState";
import { Modal, ModalClose, ModalContent, ModalFooter, ModalHeader, ModalTitle } from "./Modal";
import { Notice } from "./Notice";
import { PaymentMethodPicker } from "./PaymentMethodPicker";
import { PaymentStatusBadge } from "./PaymentStatusBadge";

const CARD = "flex flex-col gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm";
const DL = "grid grid-cols-[auto_1fr] gap-x-4 gap-y-1.5 text-body-sm";

// ---------------------------------------------------------------------------------------------
// Cobrança pendente
// ---------------------------------------------------------------------------------------------

export interface PendingPaymentCardProps {
  overview: PlanOverview;
  payment: PaymentInfo;
  offline: boolean;
  /** "Pagar": abre o modal direto nas instruções */
  onPay: () => void;
  /**
   * Empresa bloqueada (renovação vencida, components.md §15.6): aviso com `Lock` no topo e
   * "Mudar para o Grátis" ao lado de "Pagar"
   */
  onFree?: () => void;
}

/**
 * Bloco "Cobrança pendente" de `/empresa/plano` (components.md §15.6, 👑): troca pendente ou
 * renovação vencida, com "Pagar" e — só para troca — "Cancelar cobrança" (com confirmação).
 */
export const PendingPaymentCard = ({ overview, payment, offline, onPay, onFree }: PendingPaymentCardProps) => {
  const { t } = useTranslation();
  const { cancelPayment } = useBilling();
  const { refreshAfterPayment } = usePlan();
  const [confirmOpen, setConfirmOpen] = useState(false);
  const nameOf = (code: PaymentInfo["plan"]) => overview.plans.find((plan) => plan.code === code)?.name ?? t(`plano:names.${code}`);
  const planLabel = t("plano:planWithPeriod", {
    plan: nameOf(payment.plan),
    period: t(`plano:periodsLower.${payment.billingPeriod}`),
  });

  const handleCancel = async () => {
    try {
      await cancelPayment(payment.paymentId);
      notifySuccess(t("pagamento:page.canceled"));
      await refreshAfterPayment();
    } catch (err) {
      notifyError(toErrorMessage(err));
      throw err;
    }
  };

  return (
    <section aria-labelledby="pagamento-pendente" className={CARD}>
      {onFree && (
        <Notice variant="danger" icon={Lock} role={null}>
          {t("pagamento:blocked.pendingNotice")}
        </Notice>
      )}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="pagamento-pendente" className="text-title-sm text-text">
          {t("pagamento:page.pendingTitle")}
        </h2>
        <PaymentStatusBadge status={payment.status} />
      </div>
      <dl className={DL}>
        <dt className="text-muted">{t("pagamento:page.plan")}</dt>
        <dd className="font-[650] text-text">
          {payment.kind === "renewal" ? t("pagamento:page.planRenewal", { plan: planLabel }) : planLabel}
        </dd>
        <dt className="text-muted">{t("pagamento:page.value")}</dt>
        <dd className="font-[650] text-text tabular-nums">{formatCents(payment.amountCents)}</dd>
        <dt className="text-muted">{t("pagamento:page.due")}</dt>
        <dd className="font-[650] text-text tabular-nums">{formatYmdNumeric(payment.dueDate)}</dd>
        <dt className="text-muted">{t("pagamento:page.method")}</dt>
        <dd className="font-[650] text-text">{t(`pagamento:methods.${payment.method}`)}</dd>
      </dl>
      {payment.kind !== "renewal" && (
        <p className="text-caption text-muted">
          {t("pagamento:page.pendingHint", { plan: nameOf(overview.subscription.plan) })}
        </p>
      )}
      <div className="flex flex-col gap-2 lg:flex-row">
        <Button
          aria-disabled={offline || undefined}
          aria-describedby={offline ? "pagamento-pendente-offline" : undefined}
          onClick={() => {
            if (!offline) onPay();
          }}
        >
          {t("pagamento:page.pay")}
        </Button>
        {onFree && (
          <Button variant="secondary" icon={<CircleArrowDown aria-hidden="true" className="size-5" />} onClick={onFree}>
            {t("pagamento:blocked.toFree")}
          </Button>
        )}
        {payment.kind !== "renewal" && (
          <Button
            variant="tertiary"
            aria-disabled={offline || undefined}
            aria-describedby={offline ? "pagamento-pendente-offline" : undefined}
            onClick={() => {
              if (!offline) setConfirmOpen(true);
            }}
          >
            {t("pagamento:page.cancelCharge")}
          </Button>
        )}
      </div>
      {offline && (
        <p id="pagamento-pendente-offline" className="text-caption text-muted">
          {t("comum:availableOnline")}
        </p>
      )}
      <ConfirmModal
        open={confirmOpen}
        onOpenChange={setConfirmOpen}
        onConfirm={handleCancel}
        title={t("pagamento:page.cancelConfirmTitle", { plan: planLabel })}
        description={t("pagamento:page.cancelConfirmText")}
        confirmLabel={t("pagamento:page.cancelCharge")}
        confirmLoadingLabel={t("pagamento:page.canceling")}
        cancelLabel={t("pagamento:page.keep")}
        variant="danger"
      />
    </section>
  );
};

// ---------------------------------------------------------------------------------------------
// Dados de cobrança
// ---------------------------------------------------------------------------------------------

/**
 * Bloco "Dados de cobrança" (components.md §15.6, 👑): nome, CPF/CNPJ mascarado e e-mail, com
 * "Editar" em modal (`BillingProfileForm`). Carrega o perfil ao aparecer (404 = sem perfil).
 */
export const BillingProfileCard = ({ offline }: { offline: boolean }) => {
  const { t } = useTranslation();
  const { user } = useAuth();
  const { profile, profileLoaded, loading, error, loadProfile } = useBilling();
  const { loadOverview } = usePlan();
  const [editOpen, setEditOpen] = useState(false);

  useEffect(() => {
    if (!profileLoaded) void loadProfile();
  }, [profileLoaded, loadProfile]);

  const editButton = (
    <Button
      variant="secondary"
      size="sm"
      aria-label={profile ? t("pagamento:page.editLabel") : undefined}
      aria-disabled={offline || undefined}
      aria-describedby={offline ? "pagamento-dados-offline" : undefined}
      icon={profile ? <Pencil aria-hidden="true" className="size-4" /> : undefined}
      onClick={() => {
        if (!offline) setEditOpen(true);
      }}
    >
      {profile ? t("pagamento:page.edit") : t("pagamento:page.add")}
    </Button>
  );

  return (
    <section aria-labelledby="pagamento-dados" className={CARD}>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="pagamento-dados" className="text-title-sm text-text">
          {t("pagamento:page.profileTitle")}
        </h2>
        {profileLoaded && profile && editButton}
      </div>
      {!profileLoaded && loading ? (
        <LoadingState lines={3} label={t("pagamento:page.loading")} />
      ) : !profileLoaded && error ? (
        <ErrorState message={error} onRetry={() => void loadProfile()} retrying={loading} className="py-4" />
      ) : profile ? (
        <dl className={DL}>
          <dt className="text-muted">{t("pagamento:page.name")}</dt>
          <dd className="font-[650] text-text">{profile.name}</dd>
          <dt className="text-muted">{t("pagamento:page.document")}</dt>
          <dd className="font-[650] text-text tabular-nums">{profile.cpfCnpjMasked}</dd>
          <dt className="text-muted">{t("pagamento:page.email")}</dt>
          <dd className="font-[650] text-text">{profile.email}</dd>
        </dl>
      ) : profileLoaded ? (
        <div className="flex flex-col items-start gap-3">
          <p className="text-body-sm text-muted">{t("pagamento:page.empty")}</p>
          {editButton}
        </div>
      ) : null}
      {offline && profileLoaded && (
        <p id="pagamento-dados-offline" className="text-caption text-muted">
          {t("comum:availableOnline")}
        </p>
      )}

      <Modal open={editOpen} onOpenChange={setEditOpen}>
        <ModalContent aria-describedby={undefined}>
          <ModalHeader>
            <ModalTitle>{t("pagamento:page.profileTitle")}</ModalTitle>
          </ModalHeader>
          <BillingProfileForm
            initial={profile}
            defaultEmail={user?.email ?? ""}
            onSaved={() => {
              notifySuccess(t("pagamento:profile.saved"));
              setEditOpen(false);
              void loadOverview();
            }}
            footer={({ busy, failed, offline: formOffline }) => (
              <ModalFooter className="mt-2">
                <ModalClose asChild>
                  <Button variant="tertiary" disabled={busy}>
                    {t("comum:cancel")}
                  </Button>
                </ModalClose>
                <Button type="submit" loading={busy} loadingText={t("comum:saving")} aria-disabled={formOffline || undefined}>
                  {failed ? t("comum:retry") : t("pagamento:profile.save")}
                </Button>
              </ModalFooter>
            )}
          />
        </ModalContent>
      </Modal>
    </section>
  );
};

// ---------------------------------------------------------------------------------------------
// Renovação (US2)
// ---------------------------------------------------------------------------------------------

/**
 * Aviso discreto da renovação ainda não vencida (components.md §15.6): "Sua renovação de R$ 39,90
 * vence em 10/12." + "Pagar"; no cartão, só o aviso da cobrança automática.
 */
export const RenewalNotice = ({ payment, onPay }: { payment: PaymentInfo; onPay: () => void }) => {
  const { t } = useTranslation();
  const value = formatCents(payment.amountCents);
  const card = payment.method === "creditCard";
  return (
    <Notice variant="info" icon={CalendarClock} role={null}>
      <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
        <span className="flex-1 tabular-nums">
          {t(card ? "empresa:renewal.dueCard" : "empresa:renewal.due", { value, date: formatYmdDayMonth(payment.dueDate) })}
        </span>
        {!card && (
          <Button variant="secondary" size="sm" aria-label={t("empresa:renewal.payLabel", { value })} onClick={onPay}>
            {t("empresa:renewal.pay")}
          </Button>
        )}
      </div>
    </Notice>
  );
};

/**
 * Assinatura paga herdada do simulado (R-10, `renewalPaymentRequired`): o responsável paga a
 * renovação escolhendo a forma de pagamento — `POST plan/change` no mesmo plano (202, `renewal`).
 */
export const RenewalRequiredNotice = ({
  planLabel,
  periodEnd,
  offline,
  onPay,
}: {
  planLabel: string;
  periodEnd: string | null;
  offline: boolean;
  onPay: () => void;
}) => {
  const { t } = useTranslation();
  return (
    <Notice variant="warning" icon={TriangleAlert} role={null}>
      <p>{t("pagamento:renewalRequired.text", { plan: planLabel, date: periodEnd ? formatYmdNumeric(periodEnd) : "" })}</p>
      <Button
        variant="secondary"
        size="sm"
        className="mt-2"
        aria-disabled={offline || undefined}
        aria-describedby={offline ? "renovacao-exigida-offline" : undefined}
        onClick={() => {
          if (!offline) onPay();
        }}
      >
        {t("pagamento:renewalRequired.pay")}
      </Button>
      {offline && (
        <p id="renovacao-exigida-offline" className="mt-1 text-caption text-muted">
          {t("comum:availableOnline")}
        </p>
      )}
    </Notice>
  );
};

const METHOD_ICONS: Record<PaymentMethod, LucideIcon> = { pix: QrCode, boleto: Barcode, creditCard: CreditCard };

/**
 * Meio das renovações em "Seu plano" (components.md §15.3 uso 2 e §15.6): "Renovação por PIX" +
 * "Alterar", que abre o seletor em modal e salva com `PUT plan/payment-method`.
 */
export const RenewalMethod = ({ method, offline }: { method: PaymentMethod; offline: boolean }) => {
  const { t } = useTranslation();
  const { changePaymentMethod } = usePlan();
  const [open, setOpen] = useState(false);
  const [value, setValue] = useState<PaymentMethod>(method);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const Icon = METHOD_ICONS[method];

  const save = async () => {
    if (saving || offline) return;
    setSaving(true);
    setFormError(null);
    try {
      await changePaymentMethod({ paymentMethod: value });
      notifySuccess(t("pagamento:method.saved"));
      setOpen(false);
    } catch (err) {
      setFormError(toErrorMessage(err));
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="mt-4 flex flex-wrap items-center justify-between gap-2 border-t border-separator pt-3">
      <p className="flex items-center gap-1.5 text-body-sm text-text">
        <Icon aria-hidden="true" className="size-4 shrink-0 text-muted" />
        <span>
          <Trans
            i18nKey="pagamento:method.renewalBy"
            values={{ method: t(`pagamento:methods.${method}`) }}
            components={{ strong: <strong className="font-bold" /> }}
          />
        </span>
      </p>
      <Button
        variant="secondary"
        size="sm"
        aria-label={t("pagamento:method.changeLabel")}
        aria-disabled={offline || undefined}
        aria-describedby={offline ? "meio-renovacao-offline" : undefined}
        icon={<Pencil aria-hidden="true" className="size-4" />}
        onClick={() => {
          if (offline) return;
          setValue(method);
          setFormError(null);
          setOpen(true);
        }}
      >
        {t("pagamento:method.change")}
      </Button>
      {offline && (
        <p id="meio-renovacao-offline" className="basis-full text-right text-caption text-muted">
          {t("comum:availableOnline")}
        </p>
      )}
      <Modal open={open} onOpenChange={(next) => (!saving || next ? setOpen(next) : undefined)}>
        <ModalContent aria-describedby={undefined}>
          <ModalHeader>
            <ModalTitle>{t("pagamento:method.title")}</ModalTitle>
          </ModalHeader>
          <div className="flex flex-col gap-3">
            <PaymentMethodPicker
              value={value}
              onChange={setValue}
              label={t("pagamento:method.title")}
              disabled={saving}
              showFooter={false}
            />
            <p className="text-caption text-muted">{t("pagamento:method.hint")}</p>
            {formError && (
              <Notice variant="danger" role="alert">
                {formError}
              </Notice>
            )}
          </div>
          <ModalFooter>
            <ModalClose asChild>
              <Button variant="tertiary" disabled={saving}>
                {t("comum:cancel")}
              </Button>
            </ModalClose>
            <Button loading={saving} loadingText={t("comum:saving")} onClick={() => void save()}>
              {t("pagamento:method.save")}
            </Button>
          </ModalFooter>
        </ModalContent>
      </Modal>
    </div>
  );
};

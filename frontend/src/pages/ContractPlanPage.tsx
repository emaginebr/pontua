// Primeiro import: registra os textos da contratação (chunk fora do precache) antes do render
import "../i18n/contratacao";
import { useCallback, useEffect, useId, useMemo, useRef, useState } from "react";
import { Link, Navigate, useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Building2, ChevronRight, LoaderCircle } from "lucide-react";
import { Button } from "../components/Button";
import { buttonClasses } from "../components/buttonStyles";
import { ChosenPlanCard } from "../components/ChosenPlanCard";
import { ErrorState } from "../components/ErrorState";
import { Notice } from "../components/Notice";
import { PageHeader } from "../components/PageHeader";
import { useCompany } from "../hooks/useCompany";
import { useConnectivity } from "../hooks/useConnectivity";
import { usePlanIntent } from "../hooks/usePlanIntent";
import { paths } from "../routes/paths";
import { toErrorMessage } from "../Services/apiClient";
import { cn } from "../utils/cn";
import { notifyInfo } from "../utils/notify";
import { attachCompany, clearPlanIntent, contractPathFor } from "../utils/planIntent";

const OPTION_CLASSES =
  "flex min-h-[88px] w-full items-center gap-3.5 rounded-card border border-separator bg-surface p-4 text-left text-text shadow-sm";

/**
 * `/subscribe` (feature 006, R-03, components.md §16.4): resolve para onde segue a contratação do
 * plano escolhido na landing. Sem intenção → `/app`; nenhuma empresa como responsável → criar empresa;
 * uma (ou a já vinculada à intenção) → seleciona e abre a contratação na `PlanPage`; várias → lista
 * para escolher. Casca simples (sem empresa obrigatória); chunk fora do precache.
 */
const ContractPlanPage = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const intent = usePlanIntent();
  // A casca (`NoCompanyLayout`) já espera a primeira carga; a página não decide antes dela
  const { companies, initialized, selectCompany } = useCompany();
  const { isOnline } = useConnectivity();
  const offline = !isOnline;
  const [resolving, setResolving] = useState(false);
  /** Empresa cuja seleção falhou ("Tentar de novo") */
  const [failed, setFailed] = useState<{ companyId: number; message: string } | null>(null);
  const autoStarted = useRef(false);
  const listRef = useRef<HTMLDivElement>(null);
  const offlineId = useId();
  const listTitleId = useId();

  // Só empresas em que a pessoa é responsável (as de colaborador não contratam), em ordem alfabética
  const owned = useMemo(
    () => companies.filter((item) => item.isOwner).sort((a, b) => a.name.localeCompare(b.name, "pt-BR")),
    [companies],
  );

  const plan = intent?.plan ?? null;
  const period = intent?.period ?? null;

  const go = useCallback(
    async (companyId: number) => {
      if (!plan || !period) return;
      // A escolha manual vincula a empresa à intenção: o caminho automático não repete a seleção
      autoStarted.current = true;
      setResolving(true);
      setFailed(null);
      attachCompany(companyId);
      try {
        await selectCompany(companyId);
        navigate(contractPathFor({ plan, period }), { replace: true });
      } catch (err) {
        setResolving(false);
        setFailed({ companyId, message: toErrorMessage(err) });
      }
    },
    [plan, period, selectCompany, navigate],
  );

  // Uma empresa só, ou a já vinculada à intenção (voltou depois): segue direto
  const autoTarget =
    intent === null
      ? null
      : (owned.find((item) => item.companyId === intent.companyId)?.companyId ??
        (owned.length === 1 ? (owned[0]?.companyId ?? null) : null));

  useEffect(() => {
    if (!initialized || autoTarget === null || autoStarted.current || offline) return;
    autoStarted.current = true;
    void go(autoTarget);
  }, [initialized, autoTarget, offline, go]);

  // Lista para escolher (§16.4): o foco vai para o título ao aparecer
  const showList =
    initialized && intent !== null && owned.length > 0 && !failed && !resolving && (autoTarget === null || offline);
  useEffect(() => {
    if (showList) listRef.current?.querySelector<HTMLElement>("h1")?.focus();
  }, [showList]);

  if (!intent) return <Navigate to={paths.app()} replace />;
  // Só colaborador (ou sem empresa): cria a própria empresa já com o plano (US3-3)
  if (initialized && owned.length === 0) return <Navigate to={paths.companyNew()} replace />;

  const keepFree = () => {
    clearPlanIntent();
    notifyInfo(t("plano:contract.keptFree"));
    navigate(paths.app(), { replace: true });
  };

  // Falha ao selecionar a empresa (a lista já carregou): mensagem própria e saída pelo Grátis,
  // para ninguém ficar preso (REVIEW S5)
  if (failed) {
    return (
      <>
        <PageHeader title={t("plano:contract.title")} hideTitle />
        <ErrorState
          title={t("plano:contract.selectError")}
          message={failed.message}
          onRetry={() => void go(failed.companyId)}
          retrying={resolving}
        />
        <div className="flex justify-center">
          <Button variant="tertiary" size="sm" onClick={keepFree}>
            {t("plano:contract.keepFree")}
          </Button>
        </div>
      </>
    );
  }

  if (!initialized || resolving || (autoTarget !== null && !offline)) {
    return (
      <>
        {/* Título da aba já é o final desde o carregamento (REVIEW S6): não muda duas vezes */}
        <PageHeader title={t("plano:contract.loading")} documentTitle={t("plano:contract.title")} hideTitle />
        <div
          role="status"
          aria-live="polite"
          className="flex flex-col items-center gap-3 rounded-card bg-surface px-4 py-10 text-center shadow-sm"
        >
          <LoaderCircle aria-hidden="true" className="size-8 animate-spin text-primary motion-reduce:animate-none" />
          <p className="text-body text-text">{t("plano:contract.loading")}</p>
        </div>
      </>
    );
  }

  const planWithPeriod = t("plano:planWithPeriod", {
    plan: t(`plano:names.${intent.plan}`),
    period: t(`plano:periodsLower.${intent.period}`),
  });

  return (
    <div ref={listRef} className="flex flex-col gap-4">
      <PageHeader title={t("plano:contract.title")} subtitle={t("plano:contract.lead", { planWithPeriod })} className="mb-0" />

      {offline && (
        <Notice id={offlineId} variant="offline">
          {t("plano:contract.offline")}
        </Notice>
      )}

      <ChosenPlanCard plan={intent.plan} period={intent.period} context="contract" />

      {/* Rótulo só no `ul` (o `h2` oculto nomeia a lista; a `section` sem nome não repete o rótulo) */}
      <section>
        <h2 id={listTitleId} className="sr-only">
          {t("plano:contract.listLabel")}
        </h2>
        <ul aria-labelledby={listTitleId} className="flex flex-col gap-3">
          {owned.map((company) => (
            <li key={company.companyId}>
              <button
                type="button"
                aria-disabled={offline || undefined}
                aria-describedby={offline ? offlineId : undefined}
                onClick={() => {
                  if (!offline) void go(company.companyId);
                }}
                className={cn(OPTION_CLASSES, offline ? "cursor-not-allowed text-muted" : "hover:bg-surface-2 active:bg-pressed")}
              >
                <span className="grid size-12 shrink-0 place-items-center rounded-[14px] bg-primary-soft text-primary">
                  <Building2 aria-hidden="true" className="size-6" />
                </span>
                <span className="min-w-0 flex-1 text-body font-bold break-words">{company.name}</span>
                {!offline && <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-muted" />}
              </button>
            </li>
          ))}
        </ul>
      </section>

      <div className="-ml-3 flex flex-col items-start">
        <Link to={paths.companyNew()} className={buttonClasses({ variant: "tertiary", size: "sm" })}>
          {t("plano:contract.newCompany")}
        </Link>
        <Button variant="tertiary" size="sm" onClick={keepFree}>
          {t("plano:contract.keepFree")}
        </Button>
      </div>
    </div>
  );
};

export default ContractPlanPage;

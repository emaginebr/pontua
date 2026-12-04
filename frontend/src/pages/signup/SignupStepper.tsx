import { useTranslation } from "react-i18next";
import { Check, Minus } from "lucide-react";
import "../../i18n/cadastro";
import { cn } from "../../utils/cn";

/** Passo do assistente de cadastro (1 = dados básicos … 6 = concluir). */
export type SignupStep = 1 | 2 | 3 | 4 | 5 | 6;

/** Chaves dos nomes dos passos, na ordem (`cadastro:steps.*`). */
const STEP_KEYS = ["account", "verify", "company", "plan", "payment", "done"] as const;
const TOTAL = STEP_KEYS.length;
/** Pagamento: "Não se aplica" quando o Grátis foi escolhido. */
const PAYMENT_STEP = 5;

type StepState = "done" | "current" | "todo" | "skipped";

export interface SignupStepperProps {
  current: SignupStep;
  /** Grátis escolhido: o passo 5 vira "Não se aplica no plano Grátis" */
  skipPayment?: boolean;
  /** `rail`: trilho vertical no painel navy (≥ 1024 px) · `compact`: "Passo X de 6" + barra */
  variant: "rail" | "compact";
}

const stateOf = (step: number, current: number, skipPayment: boolean): StepState => {
  if (step === PAYMENT_STEP && skipPayment) return "skipped";
  if (step < current) return "done";
  return step === current ? "current" : "todo";
};

/**
 * Indicador das etapas do cadastro (components.md §17.1): só informativo, não clicável.
 * `nav` + `ol` com os 6 passos, `aria-current="step"` no atual e a situação sempre escrita
 * ("Concluído", "Agora", "Não se aplica no plano Grátis"). No `compact`, a mesma lista fica
 * só para leitores de tela e o resumo visual ("Passo 2 de 6" + barra) é `aria-hidden`.
 */
export const SignupStepper = ({ current, skipPayment = false, variant }: SignupStepperProps) => {
  const { t } = useTranslation();
  const rail = variant === "rail";
  const states = STEP_KEYS.map((_, index) => stateOf(index + 1, current, skipPayment));

  const list = (
    <ol className={rail ? "flex flex-col" : "sr-only"}>
      {STEP_KEYS.map((key, index) => {
        const step = index + 1;
        const state = states[index] ?? "todo";
        const caption =
          state === "done"
            ? t("cadastro:stepper.done")
            : state === "current"
              ? t("cadastro:stepper.current")
              : state === "skipped"
                ? t("cadastro:stepper.notApplicable")
                : null;
        const last = step === TOTAL;
        return (
          <li key={key} aria-current={state === "current" ? "step" : undefined} className="relative flex gap-3 pb-6 last:pb-0">
            {rail && !last && (
              // Conector decorativo; verde abaixo de passos concluídos
              <span
                aria-hidden="true"
                className={cn(
                  "absolute top-9 bottom-1 left-[15px] w-0.5",
                  state === "done" ? "bg-brand-leaf" : "bg-white/20",
                )}
              />
            )}
            {rail && (
              <span
                aria-hidden="true"
                className={cn(
                  "grid size-8 shrink-0 place-items-center rounded-full text-body-sm font-[800]",
                  state === "done" && "bg-brand-leaf text-brand-navy",
                  state === "current" && "bg-surface text-brand-navy",
                  state === "todo" && "border-2 border-on-dark-muted text-on-dark-muted",
                  state === "skipped" && "border-2 border-dashed border-on-dark-muted text-on-dark-muted",
                )}
              >
                {state === "done" ? (
                  <Check className="size-4" />
                ) : state === "skipped" ? (
                  <Minus className="size-4" />
                ) : (
                  step
                )}
              </span>
            )}
            <span className="flex min-w-0 flex-col justify-center">
              <span
                className={cn(
                  rail && (state === "current" ? "font-[750] text-white" : "font-[650] text-on-dark-muted"),
                )}
              >
                {t(`cadastro:steps.${key}`)}
              </span>
              {caption && (
                <span className={cn("text-caption", rail && "text-on-dark-muted")}>{caption}</span>
              )}
            </span>
          </li>
        );
      })}
    </ol>
  );

  if (rail) {
    return <nav aria-label={t("cadastro:stepper.label")}>{list}</nav>;
  }

  const currentKey = STEP_KEYS[current - 1] ?? "account";
  return (
    <nav aria-label={t("cadastro:stepper.label")} className="border-b border-separator bg-surface px-4 py-3">
      {list}
      <div aria-hidden="true" className="flex flex-col gap-1">
        <p className="text-caption font-[650] text-muted">{t("cadastro:stepper.counter", { current, total: TOTAL })}</p>
        <p className="text-title-sm font-bold text-text">{t(`cadastro:steps.${currentKey}`)}</p>
        <div className="mt-1 grid grid-cols-6 gap-1">
          {states.map((state, index) => (
            <span
              key={STEP_KEYS[index]}
              className={cn(
                "h-1.5 rounded-full",
                state === "done" || state === "current"
                  ? "bg-primary"
                  : state === "skipped"
                    ? "border border-dashed border-border"
                    : "bg-surface-3",
              )}
            />
          ))}
        </div>
      </div>
    </nav>
  );
};

export default SignupStepper;

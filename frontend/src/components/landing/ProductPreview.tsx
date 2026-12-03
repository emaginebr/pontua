import { useTranslation } from "react-i18next";
import { Check, Clock, CloudUpload } from "lucide-react";
import { cn } from "../../utils/cn";

type StepState = "done" | "next" | "todo";

/**
 * Prévia do app no hero (components.md §14.4): painel do relógio com data/hora fixas, botão de
 * ponto reduzido (anel em 50 %) e a pílula da fila offline. **Decorativa**: `aria-hidden`, sem
 * foco e sem botões reais (só `span`), sem animação.
 */
export const ProductPreview = () => {
  const { t } = useTranslation();
  const steps: Array<{ key: string; name: string; time: string; state: StepState }> = [
    { key: "in", name: t("landing:preview.in"), time: "08:02", state: "done" },
    { key: "break", name: t("landing:preview.break"), time: "12:01", state: "done" },
    { key: "back", name: t("landing:preview.back"), time: "13:00", state: "next" },
    { key: "out", name: t("landing:preview.out"), time: "17:00", state: "todo" },
  ];

  return (
    <div aria-hidden="true" className="relative flex justify-center pt-2 pb-1">
      {/* Folha em primary-soft girada −8° atrás da moldura */}
      <span className="pointer-events-none absolute inset-x-[8%] top-6 bottom-0 -rotate-[8deg] rounded-[100%_0_100%_0] bg-primary-soft" />
      <div className="relative flex w-full max-w-[300px] flex-col gap-1 rounded-[32px] border border-separator bg-surface px-3 pt-3 pb-4 shadow-lg lg:max-w-[340px]">
        <div className="on-dark relative overflow-hidden rounded-xl bg-[linear-gradient(160deg,var(--pt-brand-navy)_0%,var(--pt-brand-navy-2)_100%)] px-4 pt-3.5 pb-3 text-on-dark">
          <p className="text-body-sm font-[550] text-on-dark-muted">{t("landing:preview.date")}</p>
          <span className="mt-1 mb-0.5 block text-[2.75rem] leading-none font-[750] tracking-tight tabular-nums lg:text-[3.25rem]">
            {t("landing:preview.time")}
          </span>
          <p className="text-caption text-on-dark-muted">{t("landing:preview.zone")}</p>
          <ol className="mt-2.5 grid grid-cols-4 gap-1 border-t border-white/14 pt-2.5">
            {steps.map(({ key, name, time, state }) => (
              <li key={key} className="flex min-w-0 flex-col gap-0.5 text-[0.8125rem] leading-4">
                <span className={cn("font-semibold", state === "next" ? "text-white" : "text-on-dark-muted")}>{name}</span>
                <span
                  className={cn(
                    "flex items-center gap-1 text-[0.9375rem] tabular-nums",
                    state === "todo" ? "font-semibold text-on-dark-muted" : "font-[750]",
                    state === "next" && "text-brand-leaf",
                  )}
                >
                  {state === "done" && <Check className="size-3.5 text-brand-leaf" strokeWidth={2.5} />}
                  {time}
                </span>
              </li>
            ))}
          </ol>
          <span className="pointer-events-none absolute -right-10 -bottom-15 h-30 w-45 -rotate-[18deg] rounded-[100%_0_100%_0] bg-brand-leaf opacity-[0.08]" />
        </div>

        <div className="flex flex-col items-center gap-2 pt-3">
          <span className="relative grid size-[152px] place-items-center lg:size-[176px]">
            <svg viewBox="0 0 100 100" className="absolute inset-0 size-full -rotate-90">
              <circle cx="50" cy="50" r="46" fill="none" strokeWidth="3.5" className="stroke-surface-3" />
              <circle
                cx="50"
                cy="50"
                r="46"
                fill="none"
                strokeWidth="3.5"
                pathLength={100}
                strokeDasharray="50 100"
                strokeLinecap="round"
                className="stroke-brand-green"
              />
            </svg>
            <span className="flex size-[124px] flex-col items-center justify-center gap-0.5 rounded-full bg-[radial-gradient(circle_at_50%_30%,#1765ab_0%,var(--pt-primary)_60%)] p-4 text-white shadow-punch lg:size-[148px]">
              <Clock className="size-6" />
              <span className="text-center text-base leading-5 font-[750]">{t("landing:preview.punch")}</span>
              <span className="text-center text-xs font-semibold text-[#d6e6f6]">{t("landing:preview.next")}</span>
            </span>
          </span>
          <span className="inline-flex min-h-8 items-center gap-2 rounded-full bg-offline-soft px-3 text-[0.8125rem] font-[650] text-offline">
            <CloudUpload className="size-4" />
            {t("landing:preview.queue")}
          </span>
        </div>
      </div>
    </div>
  );
};

export default ProductPreview;

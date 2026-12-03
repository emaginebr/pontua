import { useTranslation } from "react-i18next";
import { Building2, Clock, CloudOff, Download, Lock, ShieldCheck, UserPlus } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { SectionHeading } from "./SectionHeading";

const FEATURES: Array<{ key: string; icon: LucideIcon }> = [
  { key: "punch", icon: Clock },
  { key: "offline", icon: CloudOff },
  { key: "nsr", icon: Lock },
  { key: "teams", icon: ShieldCheck },
];

const FACTS: Array<{ key: string; icon: LucideIcon }> = [
  { key: "factInvites", icon: UserPlus },
  { key: "factCompanies", icon: Building2 },
  { key: "factDevices", icon: Download },
];

/**
 * "Como funciona" (components.md §14.5): quatro cartões (1 coluna < 600 · 2 ≥ 600 · 4 ≥ 1024,
 * ícone em cima) e a linha de fatos curtos. Só recursos que o produto já tem.
 */
export const FeatureGrid = () => {
  const { t } = useTranslation();
  return (
    <section id="como-funciona" aria-labelledby="cf-t" className="px-4 pt-2 pb-10 lg:px-6 lg:pb-[72px]">
      <div className="mx-auto w-full max-w-content">
        <SectionHeading id="cf-t" label={t("landing:features.label")} title={t("landing:features.title")} />
        <ul className="grid grid-cols-1 gap-3 min-[600px]:grid-cols-2 lg:grid-cols-4 lg:gap-4">
          {FEATURES.map(({ key, icon: Icon }) => (
            <li
              key={key}
              className="flex items-start gap-3.5 rounded-card border border-separator bg-surface p-4 shadow-sm lg:flex-col lg:p-5"
            >
              <span className="grid size-12 shrink-0 place-items-center rounded-[14px] bg-primary-soft text-primary">
                <Icon aria-hidden="true" className="size-6" />
              </span>
              <div>
                <h3 className="text-title-sm font-bold text-text">{t(`landing:features.${key}Title`)}</h3>
                <p className="mt-1 text-[0.9375rem] leading-[1.375rem] text-muted">{t(`landing:features.${key}Text`)}</p>
              </div>
            </li>
          ))}
        </ul>
        <ul className="mt-5 flex flex-wrap gap-x-4 gap-y-1.5 text-body-sm font-[550] text-muted">
          {FACTS.map(({ key, icon: Icon }) => (
            <li key={key} className="inline-flex items-center gap-1.5">
              <Icon aria-hidden="true" className="size-4 text-success" />
              {t(`landing:features.${key}`)}
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
};

export default FeatureGrid;

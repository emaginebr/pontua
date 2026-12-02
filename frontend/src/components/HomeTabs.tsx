import { useRef } from "react";
import type { KeyboardEvent } from "react";
import { useTranslation } from "react-i18next";
import { Clock, Users } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { cn } from "../utils/cn";
import { HOME_TAB_IDS, HOME_TABS } from "./homeTabIds";
import type { HomeTab } from "./homeTabIds";
import { PendingCounter } from "./PendingCounter";

const ICONS: Record<HomeTab, LucideIcon> = { ponto: Clock, equipes: Users };

export interface HomeTabsProps {
  value: HomeTab;
  onChange: (value: HomeTab) => void;
  /** Soma de `pendingPunches` das equipes; o contador some quando 0 ou desconhecido */
  teamsPending?: number;
  className?: string;
}

/**
 * Abas da tela principal (components.md §12.2): `tablist` com ativação automática — ←/→ vão para
 * a aba anterior/próxima (circular) e já a selecionam; Home/End, primeira/última; `Tab` sai da
 * lista para o painel. No celular a barra sangra até as bordas e gruda sob a barra superior; o
 * anel de foco é interno para não ser cortado. A aba "Equipes" leva o contador de pendências
 * (número `aria-hidden` + texto oculto ", 5 pendências").
 */
export const HomeTabs = ({ value, onChange, teamsPending, className }: HomeTabsProps) => {
  const { t } = useTranslation();
  const refs = useRef<Partial<Record<HomeTab, HTMLButtonElement | null>>>({});

  const select = (tab: HomeTab) => {
    onChange(tab);
    refs.current[tab]?.focus();
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const last = HOME_TABS.length - 1;
    const nextIndex =
      event.key === "ArrowRight"
        ? index === last
          ? 0
          : index + 1
        : event.key === "ArrowLeft"
          ? index === 0
            ? last
            : index - 1
          : event.key === "Home"
            ? 0
            : event.key === "End"
              ? last
              : null;
    const target = nextIndex === null ? undefined : HOME_TABS[nextIndex];
    if (!target) return;
    event.preventDefault();
    select(target);
  };

  const pending = teamsPending !== undefined && teamsPending > 0 ? teamsPending : 0;

  return (
    <div
      role="tablist"
      aria-label={t("inicio:tabs.label")}
      className={cn(
        // < 1024: largura total (anula o padding do `main`), grudada sob a TopBar
        "sticky top-topbar z-(--z-sticky) -mx-4 flex border-b border-separator bg-surface",
        // ≥ 1024: alinhada à esquerda, sem fundo, não grudada
        "lg:static lg:mx-0 lg:bg-transparent",
        className,
      )}
    >
      {HOME_TABS.map((tab, index) => {
        const selected = tab === value;
        const Icon = ICONS[tab];
        return (
          <button
            key={tab}
            ref={(element) => {
              refs.current[tab] = element;
            }}
            type="button"
            role="tab"
            id={HOME_TAB_IDS[tab].tab}
            aria-selected={selected}
            aria-controls={HOME_TAB_IDS[tab].panel}
            tabIndex={selected ? 0 : -1}
            onClick={() => onChange(tab)}
            onKeyDown={(event) => handleKeyDown(event, index)}
            className={cn(
              "relative flex h-tabs flex-1 items-center justify-center gap-2 px-3 text-button",
              "hover:bg-surface-2 active:bg-surface-3 lg:min-w-[168px] lg:flex-none lg:rounded-t-md",
              // Foco interno (não é cortado pelo contêiner grudado)
              "focus-visible:outline-offset-[-5px]",
              selected ? "font-[750] text-primary" : "font-[650] text-muted",
            )}
          >
            <Icon aria-hidden="true" className="size-5 shrink-0" strokeWidth={selected ? 2.25 : 2} />
            <span>
              {t(`inicio:tabs.${tab}`)}
              {tab === "equipes" && pending > 0 && (
                <span className="sr-only">{t("inicio:tabs.pendingSuffix", { count: pending })}</span>
              )}
            </span>
            {tab === "equipes" && <PendingCounter count={pending} />}
            {/* Barra da aba ativa (pista além da cor e do peso) */}
            {selected && (
              <span
                aria-hidden="true"
                className="absolute inset-x-3 bottom-0 h-(--pt-tab-indicator) rounded-t-sm bg-primary"
              />
            )}
          </button>
        );
      })}
    </div>
  );
};

export default HomeTabs;

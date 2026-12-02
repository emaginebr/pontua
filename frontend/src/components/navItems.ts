import { Building2, ClipboardCheck, Clock, History, House, Users } from "lucide-react";
import type { LucideIcon } from "lucide-react";

/** Destino da navegação principal (research R-10, contracts/ui-routes.md). */
export interface NavItem {
  key: "clock" | "history" | "approvals" | "teams" | "company";
  to: string;
  icon: LucideIcon;
  /** Só para quem supervisiona (responsável ou gerente de equipe — `canSupervise`) */
  supervisorsOnly: boolean;
  /**
   * Só no menu lateral (≥ 1024 px): a barra inferior fica com no máximo 4 destinos; no celular
   * "Equipes" é acessado pelo hub `/empresa` (components.md §12.1)
   */
  sideOnly: boolean;
  /** Ativo só na rota exata */
  end: boolean;
  /**
   * Outras áreas em que o destino também fica ativo (prefixos). Ex.: os pontos do colaborador
   * (`/equipes/...`) são abertos pela aba "Equipes" da tela principal, então "Início" fica ativo
   * (REVIEW T065, A-1)
   */
  activeAlso?: string[];
}

export const NAV_ITEMS: NavItem[] = [
  { key: "clock", to: "/", icon: Clock, supervisorsOnly: false, sideOnly: false, end: true, activeAlso: ["/equipes"] },
  { key: "history", to: "/historico", icon: History, supervisorsOnly: false, sideOnly: false, end: false },
  { key: "approvals", to: "/aprovacoes", icon: ClipboardCheck, supervisorsOnly: true, sideOnly: false, end: false },
  { key: "teams", to: "/empresa/equipes", icon: Users, supervisorsOnly: true, sideOnly: true, end: false },
  { key: "company", to: "/empresa", icon: Building2, supervisorsOnly: false, sideOnly: false, end: false },
];

/** `pathname` é `base` ou fica abaixo dele. */
const isUnder = (pathname: string, base: string): boolean => pathname === base || pathname.startsWith(`${base}/`);

/**
 * Destino ativo na rota atual. `side` = menu lateral, onde "Equipes" (`/empresa/equipes…`) tem
 * destino próprio e "Empresa" deixa de ficar ativo ali; na barra inferior "Empresa" cobre as duas.
 */
export const isNavItemActive = (item: NavItem, pathname: string, side: boolean): boolean => {
  const own = item.end ? pathname === item.to : isUnder(pathname, item.to);
  const also = (item.activeAlso ?? []).some((base) => pathname.startsWith(`${base}/`));
  if (item.key === "company" && side && isUnder(pathname, "/empresa/equipes")) return false;
  return own || also;
};

/**
 * Destinos visíveis para o papel (`canSupervise` de `useRole`; membro comum vê 3). `side` inclui
 * os destinos só do menu lateral.
 */
export const visibleNavItems = (canSupervise: boolean, side = false): NavItem[] =>
  NAV_ITEMS.filter((item) => (!item.supervisorsOnly || canSupervise) && (side || !item.sideOnly));

/**
 * Primeiro destino (`/`, components.md §12.1): "Ponto" (`Clock`) só para quem registra ponto e
 * não tem visão de equipes; nos outros casos a tela principal é "Início" (`House`).
 */
export const homeNavIsClock = (hasClock: boolean, hasTeamsView: boolean): boolean => hasClock && !hasTeamsView;

/** Rótulo (chave `comum:nav.*`) e ícone do destino, com a troca "Ponto" → "Início". */
export const navItemDisplay = (
  item: NavItem,
  homeIsClock: boolean,
): { labelKey: string; icon: LucideIcon } =>
  item.key === "clock" && !homeIsClock
    ? { labelKey: "comum:nav.home", icon: House }
    : { labelKey: `comum:nav.${item.key}`, icon: item.icon };

/** Texto do contador (99+ acima de 99). */
export const formatCounter = (count: number): string => (count > 99 ? "99+" : String(count));

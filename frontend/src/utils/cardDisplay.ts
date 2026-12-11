/**
 * Exibição do cartão (components.md §19.1): bandeira escrita (nunca só logo ou cor) e o final com
 * quatro "•" (U+2022). Só bandeira e final — o número nunca chega ao app depois do envio.
 */
import type { CardInfo } from "../types/payment";

const BRAND_NAMES: Record<string, string> = {
  VISA: "Visa",
  MASTERCARD: "Mastercard",
  ELO: "Elo",
  AMEX: "American Express",
  HIPERCARD: "Hipercard",
  DINERS: "Diners",
  DISCOVER: "Discover",
  JCB: "JCB",
};

/** Final do cartão como aparece na tela. */
export const CARD_DOTS = "••••";

/** Nome da bandeira (`VISA` → "Visa"); `null` para bandeira desconhecida ou vazia. */
export const brandName = (brand: string | null | undefined): string | null =>
  brand ? (BRAND_NAMES[brand.trim().toUpperCase()] ?? null) : null;

/** "Visa •••• 4242" (bandeira desconhecida: "Cartão •••• 4242"). `fallback` = "Cartão". */
export const cardText = (card: CardInfo, fallback: string): string =>
  `${brandName(card.brand) ?? fallback} ${CARD_DOTS} ${card.last4}`;

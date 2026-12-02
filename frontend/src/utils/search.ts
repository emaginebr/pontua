/** Busca por nome no cliente (components.md §12.3): sem acento e sem diferenciar maiúsculas. */
import i18n from "../i18n";

/** "João  Lima" → "joao lima". */
export const normalizeSearch = (value: string): string =>
  value
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .trim()
    .replace(/\s+/g, " ")
    .toLocaleLowerCase("pt-BR");

/** "Loja Norte", "Loja Norte e Eventos", "A, B e C". */
export const joinNames = (names: string[]): string => {
  if (names.length <= 1) return names[0] ?? "";
  return i18n.t("equipes:listJoin", { first: names.slice(0, -1).join(", "), last: names[names.length - 1] ?? "" });
};

/** O nome contém o termo (termo vazio = tudo). */
export const matchesSearch = (name: string, term: string): boolean => {
  const needle = normalizeSearch(term);
  return needle === "" || normalizeSearch(name).includes(needle);
};

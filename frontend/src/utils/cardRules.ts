/**
 * Regras locais do pagamento com cartão (008, contracts/api.md › Bloco de pagamento — espelho das
 * regras da API). Só orientam quem digita: a API valida de novo e é a fonte da verdade. Funções
 * puras: nada aqui guarda, registra ou transmite os valores recebidos.
 */
import type { CreditCardHolderInfo, CreditCardInfo } from "../types/payment";
import { isValidCpfCnpj } from "./cpfCnpj";
import { isValidEmail } from "./validation";

export const CARD_NUMBER_MIN_LENGTH = 13;
export const CARD_NUMBER_MAX_LENGTH = 19;
export const HOLDER_NAME_MIN_LENGTH = 2;
export const HOLDER_NAME_MAX_LENGTH = 100;
export const POSTAL_CODE_LENGTH = 8;
export const PHONE_MIN_LENGTH = 10;
export const PHONE_MAX_LENGTH = 11;
export const ADDRESS_NUMBER_MAX_LENGTH = 10;

/** Só os dígitos (espaços, pontos e traços de máscara são ignorados). */
export const onlyDigits = (value: string): string => value.replace(/\D/g, "");

/** Dígitos do número do cartão, no máximo 19 (para o campo enquanto digita). */
export const cardNumberDigits = (value: string): string => onlyDigits(value).slice(0, CARD_NUMBER_MAX_LENGTH);

/** Soma de verificação de Luhn (módulo 10) sobre uma sequência só de dígitos. */
export const passesLuhn = (digits: string): boolean => {
  if (!/^\d+$/.test(digits)) return false;
  let sum = 0;
  let double = false;
  for (let index = digits.length - 1; index >= 0; index -= 1) {
    let digit = Number(digits[index]);
    if (double) {
      digit *= 2;
      if (digit > 9) digit -= 9;
    }
    sum += digit;
    double = !double;
  }
  return sum % 10 === 0;
};

/** Número do cartão com 13–19 dígitos e Luhn válido (aceita espaços/traços da máscara). */
export const isValidCardNumber = (value: string): boolean => {
  const digits = onlyDigits(value);
  if (digits.length !== value.replace(/[\s-]/g, "").length) return false;
  return digits.length >= CARD_NUMBER_MIN_LENGTH && digits.length <= CARD_NUMBER_MAX_LENGTH && passesLuhn(digits);
};

/** Nome impresso no cartão com 2–100 caracteres (sem contar espaços nas pontas). */
export const isValidHolderName = (value: string): boolean => {
  const length = value.trim().length;
  return length >= HOLDER_NAME_MIN_LENGTH && length <= HOLDER_NAME_MAX_LENGTH;
};

/** Ano da validade com 2 (`30` → 2030) ou 4 dígitos; `null` fora desse formato. */
export const parseExpiryYear = (value: string): number | null => {
  const trimmed = value.trim();
  if (/^\d{2}$/.test(trimmed)) return 2000 + Number(trimmed);
  if (/^\d{4}$/.test(trimmed)) return Number(trimmed);
  return null;
};

/** Mês da validade 1–12 (com ou sem zero à esquerda); `null` fora disso. */
export const parseExpiryMonth = (value: string): number | null => {
  const trimmed = value.trim();
  if (!/^\d{1,2}$/.test(trimmed)) return null;
  const month = Number(trimmed);
  return month >= 1 && month <= 12 ? month : null;
};

/**
 * Validade não vencida: o cartão vale até o último dia do mês impresso, então o mês corrente é
 * válido. `now` é injetável para os testes.
 */
export const isValidExpiry = (month: string, year: string, now: Date = new Date()): boolean => {
  const parsedMonth = parseExpiryMonth(month);
  const parsedYear = parseExpiryYear(year);
  if (parsedMonth === null || parsedYear === null) return false;
  const currentYear = now.getFullYear();
  const currentMonth = now.getMonth() + 1;
  return parsedYear > currentYear || (parsedYear === currentYear && parsedMonth >= currentMonth);
};

/** Código de segurança com 3 ou 4 dígitos. */
export const isValidCvv = (value: string): boolean => /^\d{3,4}$/.test(value.trim());

/** CEP com 8 dígitos (com ou sem traço). */
export const isValidPostalCode = (value: string): boolean => {
  const trimmed = value.trim();
  return /^[\d.\s-]+$/.test(trimmed) && onlyDigits(trimmed).length === POSTAL_CODE_LENGTH;
};

/** Telefone com DDD: 10 ou 11 dígitos (parênteses, espaços e traços são ignorados). */
export const isValidPhone = (value: string): boolean => {
  const trimmed = value.trim();
  if (!/^[\d()\s+-]+$/.test(trimmed)) return false;
  const length = onlyDigits(trimmed).length;
  return length >= PHONE_MIN_LENGTH && length <= PHONE_MAX_LENGTH;
};

/** Número do endereço com 1–10 caracteres. */
export const isValidAddressNumber = (value: string): boolean => {
  const length = value.trim().length;
  return length >= 1 && length <= ADDRESS_NUMBER_MAX_LENGTH;
};

/** Bandeiras reconhecidas pelo prefixo (só para exibição). */
export type CardBrand = "VISA" | "MASTERCARD" | "AMEX" | "ELO" | "HIPERCARD" | "DINERS" | "DISCOVER" | "JCB";

/** Faixas de prefixo de 6 dígitos da Elo (checadas antes de Visa e Discover, que se sobrepõem). */
const ELO_RANGES: ReadonlyArray<readonly [number, number]> = [
  [401178, 401179],
  [431274, 431274],
  [438935, 438935],
  [451416, 451416],
  [457393, 457393],
  [457631, 457632],
  [504175, 504175],
  [506699, 506778],
  [509000, 509999],
  [627780, 627780],
  [636297, 636297],
  [636368, 636368],
  [650031, 650033],
  [650035, 650051],
  [650405, 650439],
  [650485, 650538],
  [650541, 650598],
  [650700, 650718],
  [650720, 650727],
  [650901, 650978],
  [651652, 651679],
  [655000, 655019],
  [655021, 655058],
];

const HIPERCARD_PREFIXES: readonly string[] = ["606282", "637095", "637568", "637599", "637609", "637612", "384100", "384140", "384160"];

const inRange = (value: number, [min, max]: readonly [number, number]): boolean => value >= min && value <= max;

/** Prefixo numérico com `length` dígitos (ou `null` se ainda não há dígitos suficientes). */
const prefixOf = (digits: string, length: number): number | null =>
  digits.length >= length ? Number(digits.slice(0, length)) : null;

/**
 * Bandeira pelo prefixo do número, para mostrar o ícone/nome enquanto digita. Não valida nada
 * (a aceitação é decidida pela API); `null` quando não reconhece.
 */
export const detectCardBrand = (value: string): CardBrand | null => {
  const digits = onlyDigits(value);
  if (digits.length === 0) return null;

  const six = prefixOf(digits, 6);
  if (six !== null && ELO_RANGES.some((range) => inRange(six, range))) return "ELO";
  if (HIPERCARD_PREFIXES.some((prefix) => digits.startsWith(prefix))) return "HIPERCARD";

  const two = prefixOf(digits, 2);
  const three = prefixOf(digits, 3);
  const four = prefixOf(digits, 4);

  if (two === 34 || two === 37) return "AMEX";
  if ((three !== null && three >= 300 && three <= 305) || two === 36 || two === 38 || two === 39) return "DINERS";
  if (four !== null && four >= 3528 && four <= 3589) return "JCB";
  if ((two !== null && two >= 51 && two <= 55) || (four !== null && four >= 2221 && four <= 2720)) return "MASTERCARD";
  if (digits.startsWith("4")) return "VISA";
  if (four === 6011 || (three !== null && three >= 644 && three <= 649) || two === 65) return "DISCOVER";
  return null;
};

/** Número agrupado para o campo: 4-6-5 na Amex; blocos de 4 nas demais. */
export const formatCardNumber = (value: string): string => {
  const digits = cardNumberDigits(value);
  if (detectCardBrand(digits) === "AMEX") {
    return [digits.slice(0, 4), digits.slice(4, 10), digits.slice(10, 15)].filter(Boolean).join(" ");
  }
  return digits.replace(/(\d{4})(?=\d)/g, "$1 ");
};

/** Validade no formato `MM/AA` enquanto digita (a barra entra depois do mês). */
export const formatExpiry = (value: string): string => {
  const digits = onlyDigits(value).slice(0, 4);
  return digits.length > 2 ? `${digits.slice(0, 2)}/${digits.slice(2)}` : digits;
};

/** `MM/AA` → mês (`05`) e ano com 4 dígitos (`2030`), como a API espera; vazio se incompleto. */
export const splitExpiry = (value: string): { month: string; year: string } => {
  const digits = onlyDigits(value);
  if (digits.length !== 4) return { month: digits.slice(0, 2), year: "" };
  return { month: digits.slice(0, 2), year: `20${digits.slice(2)}` };
};

/** Código de segurança: só dígitos, no máximo 4. */
export const cvvDigits = (value: string): string => onlyDigits(value).slice(0, 4);

/** CEP `00000-000` enquanto digita. */
export const formatPostalCode = (value: string): string => {
  const digits = onlyDigits(value).slice(0, POSTAL_CODE_LENGTH);
  return digits.length > 5 ? `${digits.slice(0, 5)}-${digits.slice(5)}` : digits;
};

/** Telefone `(11) 3456-7890` / `(11) 91234-5678` enquanto digita. */
export const formatPhone = (value: string): string => {
  const digits = onlyDigits(value).slice(0, PHONE_MAX_LENGTH);
  if (digits.length === 0) return "";
  if (digits.length <= 2) return `(${digits}`;
  const area = digits.slice(0, 2);
  const rest = digits.slice(2);
  const split = digits.length === PHONE_MAX_LENGTH ? 5 : 4;
  return rest.length > split ? `(${area}) ${rest.slice(0, split)}-${rest.slice(split)}` : `(${area}) ${rest}`;
};

/** Campos do formulário do cartão, na ordem de exibição. */
export type CardField =
  | "number"
  | "holderName"
  | "expiry"
  | "ccv"
  | "name"
  | "email"
  | "cpfCnpj"
  | "postalCode"
  | "addressNumber"
  | "phone";

/** Campo opcional do titular: vazio vale (o servidor usa os dados de cobrança); preenchido, confere. */
const optionalValid = (value: string | undefined, check: (filled: string) => boolean): boolean => {
  const trimmed = (value ?? "").trim();
  return trimmed.length === 0 || check(trimmed);
};

/**
 * Campos inválidos do cartão e do titular, na ordem do formulário (o foco vai para o primeiro).
 * Nome, e-mail e CPF/CNPJ do titular são opcionais (vazios, valem os dados de cobrança). As
 * mensagens ficam com a tela (i18n), iguais às fixas da API.
 */
export const invalidCardFields = (
  card: CreditCardInfo,
  holder: CreditCardHolderInfo,
  now: Date = new Date(),
): CardField[] => {
  const checks: ReadonlyArray<readonly [CardField, boolean]> = [
    ["number", isValidCardNumber(card.number)],
    ["holderName", isValidHolderName(card.holderName)],
    ["expiry", isValidExpiry(card.expiryMonth, card.expiryYear, now)],
    ["ccv", isValidCvv(card.ccv)],
    ["name", optionalValid(holder.name, (filled) => filled.length <= HOLDER_NAME_MAX_LENGTH)],
    ["email", optionalValid(holder.email, isValidEmail)],
    ["cpfCnpj", optionalValid(holder.cpfCnpj, isValidCpfCnpj)],
    ["postalCode", isValidPostalCode(holder.postalCode)],
    ["addressNumber", isValidAddressNumber(holder.addressNumber)],
    ["phone", isValidPhone(holder.phone)],
  ];
  return checks.filter(([, valid]) => !valid).map(([field]) => field);
};

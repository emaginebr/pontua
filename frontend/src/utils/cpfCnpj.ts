/**
 * CPF/CNPJ dos dados de cobrança (feature 005, components.md §15.2): máscara enquanto digita e
 * dígitos verificadores. Só orienta o usuário — a API valida de novo (e a instituição de pagamento parceira também).
 */

export const CPF_LENGTH = 11;
export const CNPJ_LENGTH = 14;

/** Só os dígitos, no máximo 14. */
export const documentDigits = (value: string): string => value.replace(/\D/g, "").slice(0, CNPJ_LENGTH);

/**
 * Máscara pela quantidade de dígitos: até 11 → `000.000.000-00`; 12 a 14 → `00.000.000/0000-00`.
 * Aplicada parcialmente enquanto digita (colar com ou sem máscara funciona).
 */
export const formatCpfCnpj = (value: string): string => {
  const digits = documentDigits(value);
  if (digits.length <= CPF_LENGTH) {
    return digits
      .replace(/^(\d{3})(\d)/, "$1.$2")
      .replace(/^(\d{3})\.(\d{3})(\d)/, "$1.$2.$3")
      .replace(/^(\d{3})\.(\d{3})\.(\d{3})(\d)/, "$1.$2.$3-$4");
  }
  return digits
    .replace(/^(\d{2})(\d)/, "$1.$2")
    .replace(/^(\d{2})\.(\d{3})(\d)/, "$1.$2.$3")
    .replace(/^(\d{2})\.(\d{3})\.(\d{3})(\d)/, "$1.$2.$3/$4")
    .replace(/^(\d{2})\.(\d{3})\.(\d{3})\/(\d{4})(\d)/, "$1.$2.$3/$4-$5");
};

const allSame = (digits: string): boolean => /^(\d)\1*$/.test(digits);

/** Dígito verificador pelo módulo 11 com os pesos informados. */
const checkDigit = (digits: string, weights: number[]): number => {
  const sum = weights.reduce((acc, weight, index) => acc + Number(digits[index]) * weight, 0);
  const rest = sum % 11;
  return rest < 2 ? 0 : 11 - rest;
};

/** CPF com 11 dígitos e dígitos verificadores válidos. */
export const isValidCpf = (value: string): boolean => {
  const digits = value.replace(/\D/g, "");
  if (digits.length !== CPF_LENGTH || allSame(digits)) return false;
  const first = checkDigit(digits, [10, 9, 8, 7, 6, 5, 4, 3, 2]);
  const second = checkDigit(digits, [11, 10, 9, 8, 7, 6, 5, 4, 3, 2]);
  return first === Number(digits[9]) && second === Number(digits[10]);
};

/** CNPJ com 14 dígitos e dígitos verificadores válidos. */
export const isValidCnpj = (value: string): boolean => {
  const digits = value.replace(/\D/g, "");
  if (digits.length !== CNPJ_LENGTH || allSame(digits)) return false;
  const first = checkDigit(digits, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]);
  const second = checkDigit(digits, [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]);
  return first === Number(digits[12]) && second === Number(digits[13]);
};

/** CPF (11 dígitos) ou CNPJ (14 dígitos) válido. */
export const isValidCpfCnpj = (value: string): boolean => {
  const digits = value.replace(/\D/g, "");
  return digits.length === CPF_LENGTH ? isValidCpf(digits) : isValidCnpj(digits);
};

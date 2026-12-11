import type { CreditCardHolderInfo, CreditCardInfo } from "../../types/payment";
import {
  cvvDigits,
  detectCardBrand,
  formatCardNumber,
  formatExpiry,
  formatPhone,
  formatPostalCode,
  invalidCardFields,
  splitExpiry,
  isValidAddressNumber,
  isValidCardNumber,
  isValidCvv,
  isValidExpiry,
  isValidHolderName,
  isValidPhone,
  isValidPostalCode,
  parseExpiryYear,
  passesLuhn,
} from "../cardRules";

/** Dezembro de 2026 (mês 11 no `Date`). */
const NOW = new Date(2026, 11, 10, 12, 0, 0);

const CARD: CreditCardInfo = {
  holderName: "MARIA S SOUZA",
  number: "5162306219378829",
  expiryMonth: "05",
  expiryYear: "2030",
  ccv: "318",
};

const HOLDER: CreditCardHolderInfo = {
  name: "Maria Souza",
  email: "maria@padaria.com",
  cpfCnpj: "12345678909",
  postalCode: "01310100",
  addressNumber: "100",
  phone: "11987654321",
};

describe("utils/cardRules", () => {
  it("Luhn: aceita números de teste válidos e recusa dígito errado", () => {
    expect(passesLuhn("4111111111111111")).toBe(true);
    expect(passesLuhn("5162306219378829")).toBe(true);
    expect(passesLuhn("378282246310005")).toBe(true);
    expect(passesLuhn("4111111111111112")).toBe(false);
    expect(passesLuhn("")).toBe(false);
    expect(passesLuhn("4111 1111")).toBe(false);
  });

  it("número do cartão: 13–19 dígitos com Luhn; espaços e traços da máscara são aceitos", () => {
    expect(isValidCardNumber("4111111111111111")).toBe(true);
    expect(isValidCardNumber("4111 1111 1111 1111")).toBe(true);
    expect(isValidCardNumber("4111-1111-1111-1111")).toBe(true);
    expect(isValidCardNumber("4222222222222")).toBe(true); // 13 dígitos
    expect(isValidCardNumber("378282246310005")).toBe(true); // 15 dígitos
    expect(isValidCardNumber("000000000000")).toBe(false); // 12 dígitos, Luhn ok
    expect(isValidCardNumber("00000000000000000000")).toBe(false); // 20 dígitos, Luhn ok
    expect(isValidCardNumber("4111111111111112")).toBe(false);
    expect(isValidCardNumber("4111a11111111111")).toBe(false);
    expect(isValidCardNumber("")).toBe(false);
  });

  it("nome impresso: 2–100 caracteres", () => {
    expect(isValidHolderName("MARIA S SOUZA")).toBe(true);
    expect(isValidHolderName("  A  ")).toBe(false);
    expect(isValidHolderName("A".repeat(100))).toBe(true);
    expect(isValidHolderName("A".repeat(101))).toBe(false);
  });

  it("validade: mês corrente vale, mês passado não; ano com 2 ou 4 dígitos", () => {
    expect(isValidExpiry("12", "2026", NOW)).toBe(true);
    expect(isValidExpiry("12", "26", NOW)).toBe(true);
    expect(isValidExpiry("11", "2026", NOW)).toBe(false);
    expect(isValidExpiry("01", "27", NOW)).toBe(true);
    expect(isValidExpiry("1", "2027", NOW)).toBe(true);
    expect(isValidExpiry("12", "2025", NOW)).toBe(false);
    expect(isValidExpiry("13", "2030", NOW)).toBe(false);
    expect(isValidExpiry("0", "2030", NOW)).toBe(false);
    expect(isValidExpiry("05", "203", NOW)).toBe(false);
    expect(isValidExpiry("", "", NOW)).toBe(false);
    expect(parseExpiryYear("30")).toBe(2030);
    expect(parseExpiryYear("2030")).toBe(2030);
    expect(parseExpiryYear("2")).toBeNull();
  });

  it("CVV: 3 ou 4 dígitos", () => {
    expect(isValidCvv("123")).toBe(true);
    expect(isValidCvv("1234")).toBe(true);
    expect(isValidCvv("12")).toBe(false);
    expect(isValidCvv("12345")).toBe(false);
    expect(isValidCvv("12a")).toBe(false);
  });

  it("CEP: 8 dígitos, com ou sem traço", () => {
    expect(isValidPostalCode("01310100")).toBe(true);
    expect(isValidPostalCode("01310-100")).toBe(true);
    expect(isValidPostalCode("0131010")).toBe(false);
    expect(isValidPostalCode("013101000")).toBe(false);
    expect(isValidPostalCode("0131O100")).toBe(false);
  });

  it("telefone: 10 ou 11 dígitos com DDD", () => {
    expect(isValidPhone("11987654321")).toBe(true);
    expect(isValidPhone("(11) 98765-4321")).toBe(true);
    expect(isValidPhone("1132654321")).toBe(true);
    expect(isValidPhone("113265432")).toBe(false);
    expect(isValidPhone("119876543210")).toBe(false);
    expect(isValidPhone("11 9876x4321")).toBe(false);
  });

  it("número do endereço: 1–10 caracteres", () => {
    expect(isValidAddressNumber("100")).toBe(true);
    expect(isValidAddressNumber("S/N")).toBe(true);
    expect(isValidAddressNumber("  ")).toBe(false);
    expect(isValidAddressNumber("12345678901")).toBe(false);
  });

  it("bandeira pelo prefixo (só exibição), com Elo e Hipercard antes das faixas sobrepostas", () => {
    expect(detectCardBrand("4111111111111111")).toBe("VISA");
    expect(detectCardBrand("4")).toBe("VISA");
    expect(detectCardBrand("5162306219378829")).toBe("MASTERCARD");
    expect(detectCardBrand("2221000000000009")).toBe("MASTERCARD");
    expect(detectCardBrand("378282246310005")).toBe("AMEX");
    expect(detectCardBrand("3412")).toBe("AMEX");
    expect(detectCardBrand("6362970000457013")).toBe("ELO");
    expect(detectCardBrand("4011780000000000")).toBe("ELO");
    expect(detectCardBrand("5067000000000000")).toBe("ELO");
    expect(detectCardBrand("6062825624254001")).toBe("HIPERCARD");
    expect(detectCardBrand("30569309025904")).toBe("DINERS");
    expect(detectCardBrand("3530111333300000")).toBe("JCB");
    expect(detectCardBrand("6011111111111117")).toBe("DISCOVER");
    expect(detectCardBrand("9999")).toBeNull();
    expect(detectCardBrand("")).toBeNull();
  });

  it("formata o número em blocos (4-6-5 na Amex) e corta em 19 dígitos", () => {
    expect(formatCardNumber("4111111111111111")).toBe("4111 1111 1111 1111");
    expect(formatCardNumber("411111")).toBe("4111 11");
    expect(formatCardNumber("378282246310005")).toBe("3782 822463 10005");
    expect(formatCardNumber("41111111111111111112222")).toBe("4111 1111 1111 1111 111");
  });

  it("invalidCardFields: nada com dados válidos; campos inválidos na ordem do formulário", () => {
    expect(invalidCardFields(CARD, HOLDER, NOW)).toEqual([]);
    expect(
      invalidCardFields(
        { ...CARD, number: "4111111111111112", expiryMonth: "11", expiryYear: "2026", ccv: "1" },
        { ...HOLDER, cpfCnpj: "12345678900", postalCode: "123", phone: "119" },
        NOW,
      ),
    ).toEqual(["number", "expiry", "ccv", "cpfCnpj", "postalCode", "phone"]);
    expect(invalidCardFields({ ...CARD, holderName: "" }, { ...HOLDER, name: " ", email: "maria", addressNumber: "" }, NOW)).toEqual([
      "holderName",
      "email",
      "addressNumber",
    ]);
  });

  it("invalidCardFields: nome, e-mail e CPF/CNPJ do titular vazios valem (o servidor usa os dados de cobrança)", () => {
    expect(invalidCardFields(CARD, { ...HOLDER, name: "", email: "", cpfCnpj: "" }, NOW)).toEqual([]);
    expect(
      invalidCardFields(CARD, { postalCode: HOLDER.postalCode, addressNumber: HOLDER.addressNumber, phone: HOLDER.phone }, NOW),
    ).toEqual([]);
  });

  it("máscaras: validade, CEP, telefone e divisão da validade para a API", () => {
    expect(formatExpiry("0")).toBe("0");
    expect(formatExpiry("082")).toBe("08/2");
    expect(formatExpiry("08/29")).toBe("08/29");
    expect(formatExpiry("082999")).toBe("08/29");
    expect(splitExpiry("08/29")).toEqual({ month: "08", year: "2029" });
    expect(splitExpiry("08/2")).toEqual({ month: "08", year: "" });
    expect(formatPostalCode("01310100")).toBe("01310-100");
    expect(formatPostalCode("0131")).toBe("0131");
    expect(formatPhone("1134567890")).toBe("(11) 3456-7890");
    expect(formatPhone("11912345678")).toBe("(11) 91234-5678");
    expect(formatPhone("119")).toBe("(11) 9");
    expect(cvvDigits("12a345")).toBe("1234");
  });
});

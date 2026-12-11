/**
 * Dados de cobrança da empresa (feature 005 — contracts/api.md › Dados de cobrança; nomes
 * conferidos em backend/Pontua.DTO/Billing/BillingProfile*.cs). CPF/CNPJ só volta mascarado.
 */
export type { PaymentMethod } from "./payment";

/** `individual` (CPF) ou `company` (CNPJ). */
export type BillingPersonType = "individual" | "company";

/** `GET/PUT billing-profile` (resposta). */
export interface BillingProfileInfo {
  /** Nome ou razão social */
  name: string;
  // Mascarado: `***.456.789-**` (CPF) ou `12.***.***/0001-**` (CNPJ)
  cpfCnpjMasked: string;
  personType: BillingPersonType;
  /** E-mail de cobrança */
  email: string;
  /** `YYYY-MM-DD` no fuso da empresa */
  updatedAt: string;
  /**
   * Só na resposta do `PUT` (008): `true` quando a troca do CPF/CNPJ apagou o cartão salvo.
   * Ausente no `GET`.
   */
  savedCardRemoved?: boolean;
}

/**
 * `PUT billing-profile` (corpo). `cpfCnpj` com ou sem máscara; obrigatório na criação e opcional
 * na edição (vazio/ausente mantém o documento atual).
 */
export interface BillingProfileInsertInfo {
  name: string;
  cpfCnpj?: string | null;
  email: string;
}

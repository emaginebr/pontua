/**
 * Sai do Pontua para uma URL externa **na mesma aba** (fatura do cartão no Asaas, components.md
 * §18.2). Isolado em um módulo para os testes simularem a saída (o jsdom não navega).
 */
export const assignExternalUrl = (url: string): void => {
  window.location.assign(url);
};

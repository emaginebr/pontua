/**
 * Neutralidade da instituição de pagamento (feature 008, US4 / SC-005, T042): nenhum arquivo de
 * `src` — código, textos de i18n, estilos, testes ou nome de arquivo — cita a instituição de
 * pagamento. O nome é montado em partes para que este próprio arquivo não o contenha.
 */
const FORBIDDEN = ["as", "aas"].join("");

/** Conteúdo de todos os arquivos de texto de `src` (o `?raw` não executa nada). */
const TEXT_FILES = import.meta.glob<string>("/src/**/*.{ts,tsx,js,jsx,mjs,json,css,html,md,svg,txt}", {
  query: "?raw",
  import: "default",
  eager: true,
});

/** Todos os arquivos de `src` (só os nomes; nada é carregado). */
const ALL_FILES = Object.keys(import.meta.glob("/src/**/*"));

const mentions = (text: string): boolean => text.toLowerCase().includes(FORBIDDEN);

describe("neutralidade da instituição de pagamento em src (SC-005)", () => {
  it("encontra os arquivos de src (a varredura não está vazia)", () => {
    expect(Object.keys(TEXT_FILES).length).toBeGreaterThan(100);
    expect(ALL_FILES).toContain("/src/i18n/pagamento.pt-BR.json");
    expect(ALL_FILES).toContain("/src/components/CreditCardForm.tsx");
  });

  it("nenhum nome de arquivo ou pasta cita a instituição", () => {
    expect(ALL_FILES.filter(mentions)).toEqual([]);
  });

  it("nenhum texto, chave, comentário ou teste cita a instituição", () => {
    const offenders = Object.entries(TEXT_FILES)
      .filter(([, content]) => mentions(content))
      .map(([path, content]) => {
        const lines = content
          .split(/\r?\n/)
          .map((line, index) => ({ line: index + 1, text: line }))
          .filter((item) => mentions(item.text))
          .map((item) => item.line);
        return `${path}:${lines.join(",")}`;
      });
    expect(offenders).toEqual([]);
  });
});

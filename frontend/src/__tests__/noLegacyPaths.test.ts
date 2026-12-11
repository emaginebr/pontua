/**
 * Guarda contra regressão (feature 009, FR-019, research R-11): nenhum arquivo `.ts`/`.tsx` de
 * `src` (código e testes) usa os endereços antigos em português — links internos vão direto aos
 * endereços novos de `routes/paths.ts`. Só o mapa de legados (US2) e a extração de convite (que
 * aceita links antigos colados) podem citá-los. Os padrões são montados em partes para que este
 * próprio arquivo não os contenha.
 */
const Q = `["'\`]`;
const LEGACY_PATTERNS: RegExp[] = [
  new RegExp(`${Q}/entrar${Q}`),
  new RegExp(`${Q}/cadastro`),
  new RegExp(`${Q}/convite/`),
  new RegExp(`${Q}/bem-vindo${Q}`),
  new RegExp(`${Q}/empresas/nova${Q}`),
  new RegExp(`${Q}/empresa`),
  new RegExp(`${Q}/contratar${Q}`),
  new RegExp(`${Q}/conta${Q}`),
  new RegExp(`${Q}/historico`),
  new RegExp(`${Q}/aprovacoes${Q}`),
  new RegExp(`${Q}/equipes/`),
  new RegExp(`${Q}/esqueci-senha${Q}`),
  new RegExp(`${Q}/redefinir-senha${Q}`),
  new RegExp(`${Q}/pagamento/retorno${Q}`),
  // Parâmetros da tela inicial antiga (`?aba=`, `?acao=`)
  new RegExp(`[?&]${["ab", "a="].join("")}`),
  new RegExp(`[?&]${["ac", "ao="].join("")}`),
];

/** Arquivos que podem citar os endereços antigos (tradução dos legados e links colados). */
const ALLOWED = [
  /^\/src\/routes\/legacy\.ts$/,
  /^\/src\/routes\/legacyEntry\.ts$/,
  /^\/src\/routes\/LegacyRedirect\.tsx$/,
  /^\/src\/routes\/__tests__\/[Ll]egacy[^/]*\.test\.tsx?$/,
  /^\/src\/utils\/invite\.ts$/,
  /^\/src\/utils\/__tests__\/invite\.test\.ts$/,
  /^\/src\/__tests__\/noLegacyPaths\.test\.ts$/,
];

/** Conteúdo dos `.ts`/`.tsx` de `src` (o `?raw` não executa nada). */
const SOURCE_FILES = import.meta.glob<string>("/src/**/*.{ts,tsx}", {
  query: "?raw",
  import: "default",
  eager: true,
});

describe("sem endereços antigos em src (FR-019)", () => {
  it("encontra os arquivos de src (a varredura não está vazia)", () => {
    expect(Object.keys(SOURCE_FILES).length).toBeGreaterThan(100);
    expect(Object.keys(SOURCE_FILES)).toContain("/src/routes/paths.ts");
  });

  it("nenhum literal de rota ou parâmetro antigo fora do mapa de legados", () => {
    const offenders = Object.entries(SOURCE_FILES)
      .filter(([path]) => !ALLOWED.some((pattern) => pattern.test(path)))
      .flatMap(([path, content]) =>
        content
          .split(/\r?\n/)
          .map((text, index) => ({ line: index + 1, text }))
          .filter((item) => LEGACY_PATTERNS.some((pattern) => pattern.test(item.text)))
          .map((item) => `${path}:${item.line}: ${item.text.trim()}`),
      );
    expect(offenders).toEqual([]);
  });
});

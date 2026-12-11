/**
 * Caminho interno seguro (feature 009, Princípio VI — sem open redirect): começa com `/`, não é
 * protocolo-relativo (`//host`) e não tem `\` nem caracteres de controle (o navegador trata `/\host`
 * como `//host` e descarta tabs/quebras de linha). Valida `state.from` e `returnTo`.
 */
const isUnsafeChar = (char: string): boolean => {
  const code = char.charCodeAt(0);
  return char === "\\" || code < 0x20 || code === 0x7f;
};

export const isInternalPath = (path: unknown): path is string =>
  typeof path === "string" &&
  path.startsWith("/") &&
  !path.startsWith("//") &&
  !Array.from(path).some(isUnsafeChar);

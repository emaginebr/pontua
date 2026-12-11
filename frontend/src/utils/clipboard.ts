import { notifyError, notifySuccess } from "./notify";

/** Seleciona o texto do elemento para a pessoa copiar à mão. */
const selectContents = (element: HTMLElement | null): void => {
  const selection = typeof window !== "undefined" ? window.getSelection() : null;
  if (!element || !selection) return;
  const range = document.createRange();
  range.selectNodeContents(element);
  selection.removeAllRanges();
  selection.addRange(range);
};

/**
 * Copia o código (PIX/linha digitável) e avisa por toast (skill `react-alert`). Sem área de
 * transferência, seleciona o código e avisa o erro.
 */
export const copyCode = async (text: string, element: HTMLElement | null, success: string, failure: string): Promise<void> => {
  try {
    if (!navigator.clipboard) throw new Error("clipboard");
    await navigator.clipboard.writeText(text);
    notifySuccess(success);
  } catch {
    selectContents(element);
    notifyError(failure);
  }
};

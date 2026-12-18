import { Suspense, lazy, useEffect, useState } from "react";
import type { ComponentType, LazyExoticComponent } from "react";
import { useTranslation } from "react-i18next";
import { RefreshCw } from "lucide-react";
import { useConnectivity } from "../hooks/useConnectivity";
import { Button } from "./Button";
import { LoadingState } from "./LoadingState";
import type { ScheduleEditorProps } from "./ScheduleEditor";

type EditorComponent = ComponentType<ScheduleEditorProps>;
type LazyEditor = LazyExoticComponent<EditorComponent>;

/** Placeholder enquanto `onFail` troca a tela pelo aviso de indisponível. */
const EmptyEditor: EditorComponent = () => null;

/** `lazy` novo a cada tentativa (o anterior guarda a falha). */
const createEditor = (onFail: () => void): LazyEditor =>
  lazy<EditorComponent>(async () => {
    try {
      const module = await import("./ScheduleEditor");
      return { default: module.ScheduleEditor };
    } catch {
      onFail();
      return { default: EmptyEditor };
    }
  });

/**
 * Editor de jornada carregado sob demanda e **fora do precache** do PWA (`vite.config.ts`,
 * `ONLINE_ONLY_PAGES`): editar a jornada (do cargo ou a própria do membro) só funciona com conexão
 * — salvar fica desabilitado offline. Sem rede e sem o chunk, mostra "Disponível com conexão" no
 * lugar dos campos; o resumo da jornada e o histórico continuam na tela (lidos do cache). Tenta de
 * novo ao reconectar ou por "Tentar de novo". Importar sempre por aqui, nunca `./ScheduleEditor`
 * direto (puxaria o chunk de volta para o precache).
 */
export const LazyScheduleEditor = (props: ScheduleEditorProps) => {
  const { isOnline } = useConnectivity();
  const [failed, setFailed] = useState(false);
  const [Editor, setEditor] = useState<LazyEditor>(() => createEditor(() => setFailed(true)));

  // Reconectou depois de uma falha: baixa de novo
  useEffect(() => {
    if (!failed || !isOnline) return;
    setFailed(false);
    setEditor(() => createEditor(() => setFailed(true)));
  }, [failed, isOnline]);

  if (failed) {
    return (
      <ScheduleEditorUnavailable
        onRetry={() => {
          setFailed(false);
          setEditor(() => createEditor(() => setFailed(true)));
        }}
      />
    );
  }
  return (
    <Suspense fallback={<LoadingState />}>
      <Editor {...props} />
    </Suspense>
  );
};

const ScheduleEditorUnavailable = ({ onRetry }: { onRetry: () => void }) => {
  const { t } = useTranslation();
  return (
    <section
      role="status"
      className="flex flex-col items-start gap-3 rounded-card border border-separator bg-surface p-4 shadow-sm"
    >
      <p className="text-body-sm text-muted">{t("comum:availableOnline")}</p>
      <Button variant="secondary" size="sm" icon={<RefreshCw aria-hidden="true" className="size-5" />} onClick={onRetry}>
        {t("comum:retry")}
      </Button>
    </section>
  );
};

export default LazyScheduleEditor;

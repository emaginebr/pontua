import i18n, { DEFAULT_LANGUAGE } from "./index";
import gestaoPtBR from "./gestao.pt-BR.json";

/**
 * Textos das ações de gestão que só funcionam com conexão: "Novo convite" e o aceite público do
 * convite (`convites.public`, `.fields`, `.errors` e os textos do convite criado), incluir/corrigir
 * marcação (`historico.manual`), incluir colaboradores/gerente (`equipes.picker`), nova/renomear
 * equipe (`equipes.form`), arquivar/excluir cargo (`cargos.archive`, `.delete`, `.deleted`,
 * `.noActive`) e "Trocar cargo" (`membros.position`). Ficam fora de `pt-BR.json` (precache, teto de
 * 900 KiB): só os modais e telas online-only importam este módulo (`NewInvitationModal`,
 * `ChangePositionModal`, `ManualPunchModal`, `MemberPickerModal`, `TeamFormModal`,
 * `PositionArchiveModals`, `NoActivePositionsHelp`, `InvitePage`, `SignupLayout`, `StepAccount`).
 * O que as telas da casca usam nessas mesmas áreas (botões, rótulos, "Pedido enviado", "Sem cargo")
 * continua em `pt-BR.json`. Mescla nos namespaces na avaliação do módulo, antes do primeiro render.
 * Idempotente.
 */
export const registerGestaoTranslations = (): void => {
  if (i18n.exists("convites:newTitle", { lng: DEFAULT_LANGUAGE })) return;
  for (const [namespace, resources] of Object.entries(gestaoPtBR)) {
    i18n.addResourceBundle(DEFAULT_LANGUAGE, namespace, resources, true, true);
  }
};

registerGestaoTranslations();

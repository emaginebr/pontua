import type { ReactElement } from "react";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";
import { JustifyDayModal } from "../JustifyDayModal";
import type { JustifyDayInput, JustifyDayModalProps } from "../JustifyDayModal";
import { ConnectivityProvider } from "../../Contexts/ConnectivityContext";
import { ApiError, NETWORK_ERROR_STATUS } from "../../Services/apiClient";
import type { DayJustification } from "../../types/justification";

const DATE = "2026-12-15";

const justification = (overrides: Partial<DayJustification> = {}): DayJustification => ({
  justificationId: 42,
  memberId: 7,
  date: DATE,
  type: "medical",
  status: "pending",
  note: null,
  createdBy: { memberId: 7, name: "Ana Souza" },
  createdAt: "2026-12-16T10:40:00Z",
  reviewedBy: null,
  reviewedAt: null,
  reviewNote: null,
  ...overrides,
});

const renderWithConnectivity = (ui: ReactElement) => render(<ConnectivityProvider>{ui}</ConnectivityProvider>);

const setup = (props: Partial<JustifyDayModalProps> = {}) => {
  const submit = vi.fn<(input: JustifyDayInput) => Promise<DayJustification>>().mockResolvedValue(justification());
  const onOpenChange = vi.fn<(open: boolean) => void>();
  const onDone = vi.fn<(result: DayJustification) => void>();
  const onConflict = vi.fn<() => void>();
  renderWithConnectivity(
    <JustifyDayModal
      open
      onOpenChange={onOpenChange}
      date={DATE}
      mode="request"
      submit={submit}
      onDone={onDone}
      onConflict={onConflict}
      {...props}
    />,
  );
  return { submit, onOpenChange, onDone, onConflict, user: userEvent.setup() };
};

describe("JustifyDayModal (feature 012, components.md §22.2)", () => {
  it("modo request: título, descrição, três tipos, aviso de aprovação e botão 'Enviar pedido', sem violações", async () => {
    setup();
    const dialog = await screen.findByRole("dialog", { name: /Justificar terça-feira, 15 de dezembro/i });

    expect(within(dialog).getByText(/O pedido vai para o responsável aprovar/)).toBeInTheDocument();
    const group = within(dialog).getByRole("group", { name: "Tipo" });
    expect(within(group).getAllByRole("radio")).toHaveLength(3);
    expect(within(group).getByRole("radio", { name: /Dispensa/ })).toBeInTheDocument();
    expect(within(group).getByRole("radio", { name: /Feriado/ })).toBeInTheDocument();
    expect(within(group).getByRole("radio", { name: /Justificativa médica/ })).toBeInTheDocument();
    expect(within(dialog).getByText(/aguardando aprovação/)).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Enviar pedido" })).toBeInTheDocument();
    expect(within(dialog).getByText("0/500")).toBeInTheDocument();

    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("modo direct com o nome do colaborador: texto de registro na hora e botão 'Justificar dia'", async () => {
    setup({ mode: "direct", memberName: "Ana Souza" });
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText("Ana Souza")).toBeInTheDocument();
    expect(within(dialog).getByText(/fica justificado na hora/)).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Justificar dia" })).toBeInTheDocument();
    expect(within(dialog).queryByRole("button", { name: "Enviar pedido" })).not.toBeInTheDocument();
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("modo direct sem nome (dono no próprio histórico): descrição do responsável", async () => {
    setup({ mode: "direct" });
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText(/Como você é o responsável/)).toBeInTheDocument();
  });

  it("enviar sem tipo mostra o erro no grupo, foca o primeiro rádio e não chama a API", async () => {
    const { submit, user } = setup();
    const dialog = await screen.findByRole("dialog");

    await user.click(within(dialog).getByRole("button", { name: "Enviar pedido" }));

    expect(await within(dialog).findByText("Escolha o tipo da justificativa.")).toBeInTheDocument();
    expect(within(dialog).getAllByRole("radio")[0]).toHaveFocus();
    expect(submit).not.toHaveBeenCalled();
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("envia tipo e observação; 201 fecha e chama onDone", async () => {
    const { submit, onDone, onOpenChange, user } = setup();
    const dialog = await screen.findByRole("dialog");

    await user.click(within(dialog).getByRole("radio", { name: /Justificativa médica/ }));
    await user.type(within(dialog).getByLabelText(/Observação/), "  Consulta às 10h  ");
    await user.click(within(dialog).getByRole("button", { name: "Enviar pedido" }));

    await waitFor(() => expect(submit).toHaveBeenCalledWith({ type: "medical", note: "Consulta às 10h" }));
    await waitFor(() => expect(onDone).toHaveBeenCalledTimes(1));
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("observação vazia vai como null e o contador limita a 500", async () => {
    const { submit, user } = setup();
    const dialog = await screen.findByRole("dialog");
    const note = within(dialog).getByLabelText(/Observação/);
    expect(note).toHaveAttribute("maxLength", "500");

    await user.click(within(dialog).getByRole("radio", { name: /Feriado/ }));
    await user.click(within(dialog).getByRole("button", { name: "Enviar pedido" }));
    await waitFor(() => expect(submit).toHaveBeenCalledWith({ type: "holiday", note: null }));
  });

  it.each([
    [400, "Não foi possível justificar este dia. Ele pode não ser um dia de trabalho ou estar fora do período do vínculo."],
    [403, "Você não tem permissão para justificar este dia."],
  ])("%i mostra o aviso de erro no modal, que continua aberto", async (status, text) => {
    const { submit, onOpenChange, user } = setup();
    submit.mockRejectedValueOnce(new ApiError(status, ""));
    const dialog = await screen.findByRole("dialog");

    await user.click(within(dialog).getByRole("radio", { name: /Dispensa/ }));
    await user.click(within(dialog).getByRole("button", { name: "Enviar pedido" }));

    const alert = await within(dialog).findByRole("alert");
    expect(alert).toHaveTextContent(text);
    expect(onOpenChange).not.toHaveBeenCalledWith(false);
    expect(await axe(document.body)).toHaveNoViolations();
  });

  it("falha de rede mostra 'Sem conexão' e preserva tipo e observação", async () => {
    const { submit, user } = setup();
    submit.mockRejectedValueOnce(new ApiError(NETWORK_ERROR_STATUS, "rede", [], true));
    const dialog = await screen.findByRole("dialog");

    await user.click(within(dialog).getByRole("radio", { name: /Dispensa/ }));
    await user.type(within(dialog).getByLabelText(/Observação/), "Troca de turno");
    await user.click(within(dialog).getByRole("button", { name: "Enviar pedido" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent(/Sem conexão/);
    expect(within(dialog).getByRole("radio", { name: /Dispensa/ })).toBeChecked();
    expect(within(dialog).getByLabelText(/Observação/)).toHaveValue("Troca de turno");
  });

  it("409 fecha o modal e chama onConflict", async () => {
    const { submit, onConflict, onDone, onOpenChange, user } = setup();
    submit.mockRejectedValueOnce(new ApiError(409, "Já existe."));
    const dialog = await screen.findByRole("dialog");

    await user.click(within(dialog).getByRole("radio", { name: /Dispensa/ }));
    await user.click(within(dialog).getByRole("button", { name: "Enviar pedido" }));

    await waitFor(() => expect(onConflict).toHaveBeenCalledTimes(1));
    expect(onOpenChange).toHaveBeenCalledWith(false);
    expect(onDone).not.toHaveBeenCalled();
  });
});

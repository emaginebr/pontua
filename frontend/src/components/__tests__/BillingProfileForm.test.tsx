import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { BillingProfileForm } from "../BillingProfileForm";
import type { BillingProfileFormProps } from "../BillingProfileForm";
import { Button } from "../Button";
import { codedErrorResponse, errorResponse, jsonResponse, mockFetch } from "../../test/fetchMock";
import type { MockRoute } from "../../test/fetchMock";
import { axeInAct, companyInfo, companySummary, memberInfo, renderRouteReady, seedSession } from "../../test/renderWithProviders";
import type { BillingProfileInfo } from "../../types/billing";
import { formatCpfCnpj, isValidCpfCnpj } from "../../utils/cpfCnpj";

const PROFILE_URL = "/api/companies/3/billing-profile";

const SAVED: BillingProfileInfo = {
  name: "Padaria Sol Ltda",
  cpfCnpjMasked: "12.***.***/0001-**",
  personType: "company",
  email: "financeiro@padariasol.com.br",
  updatedAt: "2026-12-03",
};

const setup = async (routes: MockRoute[] = [], props: Partial<BillingProfileFormProps> = {}) => {
  seedSession();
  const api = mockFetch([
    ...routes,
    { method: "GET", url: "/api/companies", response: jsonResponse([companySummary()]) },
    { method: "GET", url: "/api/companies/3", response: jsonResponse(companyInfo()) },
    { method: "GET", url: "/api/companies/3/members/me", response: jsonResponse(memberInfo()) },
  ]);
  const onSaved = vi.fn<(profile: BillingProfileInfo) => void>();
  const user = userEvent.setup();
  const view = await renderRouteReady(
    <BillingProfileForm
      defaultEmail="ana@ex.com"
      onSaved={onSaved}
      footer={({ busy, failed }) => (
        <Button type="submit" loading={busy} loadingText="Salvando…">
          {failed ? "Tentar de novo" : "Continuar"}
        </Button>
      )}
      {...props}
    />,
  );
  return { api, user, view, onSaved };
};

describe("cpfCnpj", () => {
  it("aplica a máscara pela quantidade de dígitos e confere os dígitos verificadores", () => {
    expect(formatCpfCnpj("52998224725")).toBe("529.982.247-25");
    expect(formatCpfCnpj("123456780001")).toBe("12.345.678/0001");
    expect(formatCpfCnpj("12.345.678/0001-95")).toBe("12.345.678/0001-95");
    expect(isValidCpfCnpj("529.982.247-25")).toBe(true);
    expect(isValidCpfCnpj("12.345.678/0001-95")).toBe(true);
    expect(isValidCpfCnpj("12.345.678/0001-00")).toBe(false);
    expect(isValidCpfCnpj("111.111.111-11")).toBe(false);
  });
});

describe("BillingProfileForm", () => {
  it("campos com autocomplete, e-mail do responsável e máscara enquanto digita, sem violações", async () => {
    const { user, view } = await setup();

    expect(screen.getByLabelText("Nome ou razão social")).toHaveAttribute("autocomplete", "name");
    expect(screen.getByLabelText("E-mail de cobrança")).toHaveValue("ana@ex.com");
    const document = screen.getByLabelText("CPF ou CNPJ");
    expect(document).toHaveAttribute("inputmode", "numeric");
    expect(document).toHaveAccessibleDescription("CPF para pessoa física, CNPJ para empresa.");

    await user.type(document, "12345678000195");
    expect(document).toHaveValue("12.345.678/0001-95");
    expect(document).toHaveAccessibleDescription("CNPJ.");
    expect(await axeInAct(view.container)).toHaveNoViolations();
  });

  it("CPF ou CNPJ inválido: erro no campo ao sair e no envio, sem chamar a API", async () => {
    const { api, user, onSaved } = await setup();

    await user.type(screen.getByLabelText("Nome ou razão social"), "Padaria Sol Ltda");
    const document = screen.getByLabelText("CPF ou CNPJ");
    await user.type(document, "12345678000100");
    await user.tab();
    expect(document).toHaveAttribute("aria-invalid", "true");
    expect(document).toHaveAccessibleDescription(expect.stringContaining("CPF ou CNPJ inválido."));

    await user.click(screen.getByRole("button", { name: "Continuar" }));
    expect(document).toHaveFocus();
    expect(api.requestsTo(PROFILE_URL, "PUT")).toHaveLength(0);
    expect(onSaved).not.toHaveBeenCalled();
  });

  it("salva só com os dígitos e devolve o perfil mascarado", async () => {
    const { api, user, onSaved } = await setup([{ method: "PUT", url: PROFILE_URL, response: jsonResponse(SAVED) }]);

    await user.type(screen.getByLabelText("Nome ou razão social"), "Padaria Sol Ltda");
    await user.type(screen.getByLabelText("CPF ou CNPJ"), "12.345.678/0001-95");
    await user.click(screen.getByRole("button", { name: "Continuar" }));

    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(SAVED));
    expect(api.requestsTo(PROFILE_URL, "PUT")[0]?.body).toEqual({
      name: "Padaria Sol Ltda",
      email: "ana@ex.com",
      cpfCnpj: "12345678000195",
    });
  });

  it("edição: documento opcional com o mascarado na dica; vazio mantém o atual", async () => {
    const { api, user, onSaved } = await setup([{ method: "PUT", url: PROFILE_URL, response: jsonResponse(SAVED) }], {
      initial: SAVED,
    });

    expect(screen.getByLabelText(/CPF ou CNPJ/)).toHaveAccessibleDescription(
      "Atual: 12.***.***/0001-**. Deixe em branco para manter.",
    );
    expect(screen.getByLabelText("Nome ou razão social")).toHaveValue("Padaria Sol Ltda");
    expect(screen.getByLabelText("E-mail de cobrança")).toHaveValue("financeiro@padariasol.com.br");

    await user.click(screen.getByRole("button", { name: "Continuar" }));

    await waitFor(() => expect(onSaved).toHaveBeenCalled());
    expect(api.requestsTo(PROFILE_URL, "PUT")[0]?.body).toEqual({
      name: "Padaria Sol Ltda",
      email: "financeiro@padariasol.com.br",
    });
  });

  it("recusa do Asaas (400 no campo) e serviço indisponível (503) em linha", async () => {
    const { api, user } = await setup([
      {
        method: "PUT",
        url: PROFILE_URL,
        once: true,
        response: errorResponse(400, "Dados inválidos", [{ campo: "cpfCnpj", mensagem: "O CPF/CNPJ informado é inválido." }]),
      },
      {
        method: "PUT",
        url: PROFILE_URL,
        response: codedErrorResponse(503, "Não foi possível falar com o serviço de pagamento. Tente de novo em instantes.", "payment_gateway_unavailable"),
      },
    ]);

    await user.type(screen.getByLabelText("Nome ou razão social"), "Padaria Sol Ltda");
    const document = screen.getByLabelText("CPF ou CNPJ");
    await user.type(document, "52998224725");
    await user.click(screen.getByRole("button", { name: "Continuar" }));

    await waitFor(() => expect(document).toHaveAccessibleDescription(expect.stringContaining("O CPF/CNPJ informado é inválido.")));
    expect(document).toHaveFocus();

    await user.click(screen.getByRole("button", { name: "Continuar" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Não foi possível falar com o serviço de pagamento.");
    expect(screen.getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();
    expect(api.requestsTo(PROFILE_URL, "PUT")).toHaveLength(2);
  });
});

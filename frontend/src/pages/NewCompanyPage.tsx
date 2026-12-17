import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { CompanyForm } from "../components/CompanyForm";
import { LazyChosenPlanCard } from "../components/LazyChosenPlanCard";
import { PageHeader } from "../components/PageHeader";
import { useCompany } from "../hooks/useCompany";
import { useKeepFree } from "../hooks/useKeepFree";
import { usePlanIntent } from "../hooks/usePlanIntent";
import { paths } from "../routes/paths";
import type { CompanyInfo } from "../types/company";
import { notifySuccess } from "../utils/notify";
import { attachCompany, contractPathFor, isLeadingIntent, readPlanIntent } from "../utils/planIntent";

/**
 * Criar empresa (`/companies/new`; US3-1): formulário compartilhado (`CompanyForm`, também usado
 * no passo 3 do assistente de cadastro). O criador vira responsável; a empresa é selecionada e o
 * app abre a tela de ponto. Com plano pago escolhido na landing (feature 006, §16.3): mostra o
 * plano, "Criar empresa e continuar" e segue para a troca de plano (`/company/plan/change?…`).
 */
const NewCompanyPage = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { companies } = useCompany();
  const [saving, setSaving] = useState(false);
  // Feature 006: plano pago escolhido na landing (components.md §16.3)
  // (adiada fica com a empresa dela e com o aviso da tela inicial)
  const storedIntent = usePlanIntent();
  const intent = isLeadingIntent(storedIntent) ? storedIntent : null;
  const { announcement, keepFree } = useKeepFree();

  const handleCreated = (info: CompanyInfo) => {
    const chosen = readPlanIntent();
    if (isLeadingIntent(chosen)) {
      // Feature 006 (R-04): segue para o pagamento do plano escolhido, sem toast (o modal de
      // boas-vindas anuncia a conclusão do cadastro)
      attachCompany(info.companyId);
      navigate(contractPathFor(chosen), { replace: true });
      return;
    }
    notifySuccess(t("empresa:new.created", { name: info.name }));
    navigate(paths.app(), { replace: true });
  };

  return (
    <div className="flex flex-col gap-4">
      <PageHeader
        title={t("empresa:newTitle")}
        subtitle={t("empresa:new.lead")}
        // Com plano escolhido não há "Voltar": `/welcome` levaria de novo à contratação (§16.3)
        backTo={intent ? undefined : companies.length > 0 ? paths.app() : paths.welcome()}
        className="mb-2"
      />
      {intent && (
        <LazyChosenPlanCard
          plan={intent.plan}
          period={intent.period}
          context="company"
          onKeepFree={keepFree}
          busy={saving}
        />
      )}
      <p className="sr-only" role="status" aria-live="polite">
        {announcement}
      </p>
      <CompanyForm
        submitLabel={intent ? t("empresa:newWithPlan.submit") : t("empresa:new.submit")}
        submittingLabel={intent ? t("empresa:newWithPlan.submitting") : t("empresa:new.submitting")}
        onCreated={handleCreated}
        onBusyChange={setSaving}
        stickyActions
      />
    </div>
  );
};

export default NewCompanyPage;

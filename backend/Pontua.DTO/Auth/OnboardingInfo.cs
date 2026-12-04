using System.Text.Json.Serialization;

namespace Pontua.DTO.Auth;

/// <summary>Estado do assistente de cadastro (007, R-08), derivado do servidor.</summary>
public class OnboardingInfo
{
    /// <summary>Assistente em andamento (<c>users.onboarding_completed_at</c> nulo).</summary>
    [JsonPropertyName("pending")]
    public bool Pending { get; set; }

    /// <summary>Passo atual: <c>verify</c> | <c>company</c> | <c>plan</c> | <c>payment</c> | <c>done</c> (<see cref="OnboardingSteps"/>).</summary>
    [JsonPropertyName("step")]
    public string Step { get; set; } = OnboardingSteps.DONE;

    /// <summary>Empresa criada no passo Empresa (retomada dos passos seguintes).</summary>
    [JsonPropertyName("companyId")]
    public long? CompanyId { get; set; }
}

/// <summary>Valores de <see cref="OnboardingInfo.Step"/>.</summary>
public static class OnboardingSteps
{
    public const string VERIFY = "verify";
    public const string COMPANY = "company";
    public const string PLAN = "plan";
    public const string PAYMENT = "payment";
    public const string DONE = "done";
}

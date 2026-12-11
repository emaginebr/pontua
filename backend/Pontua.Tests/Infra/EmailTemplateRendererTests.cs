using FluentAssertions;
using Microsoft.Extensions.Options;
using Pontua.Domain.Enums;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;

namespace Pontua.Tests.Infra;

/// <summary>T007 (R-04): templates embutidos e regras do renderizador (docs/design/emails/README.md).</summary>
public class EmailTemplateRendererTests
{
    private const string APP_URL = "https://pontua.app";
    private const string RECIPIENT = "ana.souza@gmail.com";

    private static EmailTemplateRenderer Sut(string frontendBaseUrl = APP_URL + "/") =>
        new(Options.Create(new AppSettings { FrontendBaseUrl = frontendBaseUrl }));

    /// <summary>Valores completos (inclusive as chaves opcionais) de cada tipo.</summary>
    public static Dictionary<string, string> FullValues(EmailType type) => type switch
    {
        EmailType.VerificationCode => new() { ["firstName"] = "Ana", ["code"] = "482913" },
        EmailType.PasswordReset => new() { ["firstName"] = "Ana", ["resetUrl"] = APP_URL + "/redefinir-senha#token=abc_DEF-123" },
        EmailType.PasswordResetGoogle => new() { ["firstName"] = "Ana" },
        EmailType.PasswordChanged => new() { ["firstName"] = "Ana", ["changedAt"] = "04/12/2026 às 09:15" },
        EmailType.AccountCreated => new() { ["firstName"] = "Ana" },
        EmailType.Invitation => new()
        {
            ["inviterName"] = "Carlos Lima", ["companyName"] = "Padaria Pão Quente", ["positionName"] = "Atendente",
            ["teamName"] = "Balcão", ["inviteUrl"] = APP_URL + "/convite/tok123", ["expiresAt"] = "11/12/2026"
        },
        EmailType.PlanUpgraded => new()
        {
            ["firstName"] = "Ana", ["companyName"] = "Padaria", ["previousPlan"] = "Grátis", ["newPlan"] = "Equipe mensal",
            ["amount"] = "R$ 99,90/mês", ["validUntil"] = "04/01/2027"
        },
        EmailType.PlanDowngradeScheduled => new()
        {
            ["firstName"] = "Ana", ["companyName"] = "Padaria", ["currentPlan"] = "Equipe mensal", ["newPlan"] = "Grátis",
            ["effectiveDate"] = "04/01/2027"
        },
        EmailType.PlanDowngradeCanceled => new()
        {
            ["firstName"] = "Ana", ["companyName"] = "Padaria", ["currentPlan"] = "Equipe mensal", ["canceledPlan"] = "Grátis"
        },
        // 008 (R-06): avisos de cobrança do próprio Pontua (firstName só para o responsável).
        EmailType.PaymentCreated => new()
        {
            ["firstName"] = "Ana", ["companyName"] = "Padaria", ["planName"] = "Equipe mensal", ["amount"] = "R$ 99,90",
            ["methodLabel"] = "PIX", ["dueDate"] = "04/01/2027"
        },
        EmailType.PaymentConfirmed => new()
        {
            ["firstName"] = "Ana", ["companyName"] = "Padaria", ["planName"] = "Equipe mensal", ["amount"] = "R$ 99,90",
            ["validUntil"] = "04/02/2027"
        },
        EmailType.PaymentOverdue => new()
        {
            ["firstName"] = "Ana", ["companyName"] = "Padaria", ["planName"] = "Equipe mensal", ["amount"] = "R$ 99,90",
            ["dueDate"] = "04/01/2027"
        },
        EmailType.PaymentRefused => new()
        {
            ["firstName"] = "Ana", ["companyName"] = "Padaria", ["planName"] = "Equipe mensal", ["amount"] = "R$ 99,90"
        },
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    /// <summary>Tipos de aviso de cobrança (008, R-06).</summary>
    private static readonly EmailType[] PAYMENT_TYPES =
        { EmailType.PaymentCreated, EmailType.PaymentConfirmed, EmailType.PaymentOverdue, EmailType.PaymentRefused };

    /// <summary>Chaves opcionais (README › Tipos e chaves).</summary>
    private static readonly Dictionary<EmailType, string[]> OPTIONAL = new()
    {
        [EmailType.Invitation] = new[] { "teamName" },
        [EmailType.PlanDowngradeScheduled] = new[] { "effectiveDate" },
        [EmailType.PaymentCreated] = new[] { "firstName" },
        [EmailType.PaymentConfirmed] = new[] { "firstName", "validUntil" },
        [EmailType.PaymentOverdue] = new[] { "firstName" },
        [EmailType.PaymentRefused] = new[] { "firstName" }
    };

    public static IEnumerable<object[]> AllTypes() => Enum.GetValues<EmailType>().Select(t => new object[] { t });

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void EveryEmailType_ShouldHaveEmbeddedHtmlAndTextWithSubject(EmailType type)
    {
        EmailTemplateRenderer.ResourceExists(type.TemplateName() + ".html").Should().BeTrue();
        EmailTemplateRenderer.ResourceExists(type.TemplateName() + ".txt").Should().BeTrue();
        EmailTemplateRenderer.ReadResource(type.TemplateName() + ".html").Should().StartWith("<!-- subject: ");

        var content = Sut().Render(type.TemplateName(), RECIPIENT, FullValues(type));

        content.Subject.Should().NotBeNullOrWhiteSpace();
        content.Html.Should().StartWith("<!doctype html>").And.Contain("Pontua · ponto eletrônico pelo celular");
        content.Text.Should().NotBeNullOrWhiteSpace().And.Contain("Pontua · ponto eletrônico pelo celular");
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void Render_ShouldLeaveNoPlaceholder_WithAllValues(EmailType type)
    {
        var content = Sut().Render(type.TemplateName(), RECIPIENT, FullValues(type));

        AssertNoPlaceholder(content);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void Render_ShouldLeaveNoPlaceholder_WithoutOptionalValues(EmailType type)
    {
        var values = FullValues(type);
        foreach (var key in OPTIONAL.GetValueOrDefault(type, Array.Empty<string>()))
            values.Remove(key);

        var content = Sut().Render(type.TemplateName(), RECIPIENT, values);

        AssertNoPlaceholder(content);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void Render_ShouldThrow_WhenARequiredValueIsMissing(EmailType type)
    {
        var optional = OPTIONAL.GetValueOrDefault(type, Array.Empty<string>());
        foreach (var key in FullValues(type).Keys.Where(k => !optional.Contains(k)))
        {
            var values = FullValues(type);
            values.Remove(key);

            var act = () => Sut().Render(type.TemplateName(), RECIPIENT, values);

            act.Should().Throw<InvalidOperationException>().WithMessage($"*'{key}'*");
        }
    }

    [Fact]
    public void Render_ShouldThrow_WhenARequiredValueIsBlank()
    {
        var values = FullValues(EmailType.VerificationCode);
        values["code"] = "  ";

        var act = () => Sut().Render("email-verification-code", RECIPIENT, values);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Render_ShouldThrow_WhenTemplateDoesNotExist()
    {
        var act = () => Sut().Render("nao-existe", RECIPIENT, new Dictionary<string, string>());

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Render_ShouldHtmlEncodeValuesInHtml_AndKeepThemPlainInText()
    {
        var values = FullValues(EmailType.Invitation);
        values["companyName"] = "<script>alert('x')</script> & Cia \"Ltda\"";

        var content = Sut().Render("invitation", RECIPIENT, values);

        content.Html.Should().NotContain("<script>")
            .And.Contain("&lt;script&gt;alert(&#39;x&#39;)&lt;/script&gt; &amp; Cia &quot;Ltda&quot;");
        content.Text.Should().Contain("<script>alert('x')</script> & Cia \"Ltda\"", "o texto simples não é codificado");
        content.Subject.Should().Be("Carlos Lima convidou você para <script>alert('x')</script> & Cia \"Ltda\" no Pontua",
            "o assunto vai ao provedor como texto puro");
        // No layout (title, aria-label) o assunto é codificado uma única vez.
        content.Html.Should().Contain("<title>Carlos Lima convidou você para &lt;script&gt;")
            .And.NotContain("&amp;lt;");
    }

    [Fact]
    public void Render_ShouldEncodeValuesInsideHref()
    {
        var values = FullValues(EmailType.PasswordReset);
        values["resetUrl"] = APP_URL + "/redefinir-senha#token=a\"b&c";

        var content = Sut().Render("password-reset", RECIPIENT, values);

        content.Html.Should().Contain("href=\"https://pontua.app/redefinir-senha#token=a&quot;b&amp;c\"")
            .And.NotContain("token=a\"b");
        content.Text.Should().Contain("https://pontua.app/redefinir-senha#token=a\"b&c");
    }

    [Fact]
    public void Render_ShouldFillGlobalKeys_AppUrlWithoutTrailingSlash_AndRecipient()
    {
        var content = Sut("https://pontua.app///").Render("account-created", RECIPIENT, FullValues(EmailType.AccountCreated));

        content.Html.Should().MatchRegex("<a href=\"https://pontua\\.app\" class=\"pt-text\"[^>]*>Pontua</a>",
                "o cabeçalho traz o wordmark \"Pontua\" em texto, linkado para o appUrl normalizado")
            .And.NotContain("<img", "os emails não usam imagens (o Gmail exibia a logo quebrada)")
            .And.NotContain("email-logo")
            .And.Contain(RECIPIENT)
            .And.NotContain("https://pontua.app//");
        content.Text.Should().Contain("Abrir o Pontua: https://pontua.app").And.Contain(RECIPIENT);
    }

    [Fact]
    public void Render_ShouldIgnoreGlobalKeysSentByTheCaller()
    {
        var values = FullValues(EmailType.AccountCreated);
        values["appUrl"] = "https://evil.example";
        values["recipientEmail"] = "outro@ex.com";

        var content = Sut().Render("account-created", RECIPIENT, values);

        content.Html.Should().NotContain("evil.example").And.NotContain("outro@ex.com");
    }

    [Fact]
    public void Render_ShouldExtractSubjectAndPreheader_AndRemoveThemFromTheBody()
    {
        var content = Sut().Render("email-verification-code", RECIPIENT, FullValues(EmailType.VerificationCode));

        content.Subject.Should().Be("Confirme seu email no Pontua");
        content.Html.Should().NotContain("<!-- subject:").And.NotContain("<!-- preheader:")
            .And.Contain("<title>Confirme seu email no Pontua</title>")
            .And.Contain("Use o código de 6 dígitos para continuar o cadastro.");
        content.Subject.Should().NotContain("482913", "o código nunca vai no assunto");
    }

    [Fact]
    public void Render_ShouldResolveSections_PositiveAndNegative()
    {
        var sut = Sut();
        var withDate = sut.Render("plan-downgrade-scheduled", RECIPIENT, FullValues(EmailType.PlanDowngradeScheduled));
        var values = FullValues(EmailType.PlanDowngradeScheduled);
        values.Remove("effectiveDate");
        var immediate = sut.Render("plan-downgrade-scheduled", RECIPIENT, values);

        withDate.Text.Should().Contain("Vale a partir de: 04/01/2027").And.NotContain("A mudança já vale");
        withDate.Html.Should().Contain("em 04/01/2027", "o pré-cabeçalho usa a seção positiva");
        immediate.Text.Should().Contain("Vale a partir de: agora").And.Contain("A mudança já vale");
        immediate.Html.Should().Contain("já está no plano Grátis");

        var invitation = FullValues(EmailType.Invitation);
        sut.Render("invitation", RECIPIENT, invitation).Text.Should().Contain("Equipe: Balcão");
        invitation.Remove("teamName");
        sut.Render("invitation", RECIPIENT, invitation).Text.Should().NotContain("Equipe:");
    }

    [Fact]
    public void Render_ShouldNotExpandPlaceholdersInsideValues()
    {
        var values = FullValues(EmailType.AccountCreated);
        values["firstName"] = "{{recipientEmail}}";

        var content = Sut().Render("account-created", RECIPIENT, values);

        content.Text.Should().Contain("Olá, {{recipientEmail}}.", "valores inseridos não são reprocessados");
    }

    [Fact]
    public void Templates_ShouldBeIdenticalToTheDesignSource()
    {
        var designDir = FindDesignEmailsDir();
        if (designDir == null)
            return; // fora do repositório (ex.: só os binários): nada a comparar

        foreach (var file in Directory.GetFiles(designDir).Where(f => f.EndsWith(".html") || f.EndsWith(".txt")))
        {
            var expected = File.ReadAllText(file).Replace("\r\n", "\n");
            EmailTemplateRenderer.ReadResource(Path.GetFileName(file)).Should().Be(expected,
                $"{Path.GetFileName(file)} é copiado sem alterar o texto (README dos emails)");
        }
    }

    // ---------- 008 (R-06): avisos de cobrança neutros ----------

    public static IEnumerable<object[]> PaymentTypes() => PAYMENT_TYPES.Select(t => new object[] { t });

    [Theory]
    [MemberData(nameof(PaymentTypes))]
    public void PaymentEmails_ShouldLinkToThePlanPage_AndNeverNameThePaymentInstitution(EmailType type)
    {
        var content = Sut().Render(type.TemplateName(), RECIPIENT, FullValues(type));

        content.Html.Should().Contain("href=\"https://pontua.app/empresa/plano\"");
        content.Text.Should().Contain("https://pontua.app/empresa/plano");
        foreach (var part in new[] { content.Subject, content.Html, content.Text })
            part.Should().NotContainEquivalentOf("asaas");
    }

    [Theory]
    [MemberData(nameof(PaymentTypes))]
    public void PaymentEmails_WithoutFirstName_ShouldGreetWithoutAName(EmailType type)
    {
        var values = FullValues(type);
        values.Remove("firstName");

        var content = Sut().Render(type.TemplateName(), RECIPIENT, values);

        content.Text.Should().Contain("Olá.").And.NotContain("Olá, ");
        AssertNoPlaceholder(content);
    }

    [Fact]
    public void PlanUpgraded_ShouldNotNameThePaymentInstitution()
    {
        var content = Sut().Render("plan-upgraded", RECIPIENT, FullValues(EmailType.PlanUpgraded));

        foreach (var part in new[] { content.Subject, content.Html, content.Text })
            part.Should().NotContainEquivalentOf("asaas");
    }

    private static void AssertNoPlaceholder(Pontua.DTO.Email.EmailContentInfo content)
    {
        content.Subject.Should().NotContain("{{").And.NotContain("}}");
        content.Html.Should().NotContain("{{"); // "}}" existe no CSS do layout
        content.Text.Should().NotContain("{{").And.NotContain("}}");
    }

    private static string? FindDesignEmailsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "design", "emails");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        return null;
    }
}

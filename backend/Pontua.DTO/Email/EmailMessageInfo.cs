namespace Pontua.DTO.Email;

/// <summary>
/// Email já renderizado, pronto para o provedor (007, R-01/R-04): assunto, HTML e texto vêm do renderizador de
/// templates do Pontua (<c>IEmailTemplateRenderer</c>); o provedor só entrega.
/// </summary>
public class EmailMessageInfo
{
    public string ToEmail { get; set; } = string.Empty;
    public string? ToName { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string Html { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    /// <summary>Nome do template (ex.: <c>invitation</c>) — vira tag na MailerSend e aparece no log.</summary>
    public string Template { get; set; } = string.Empty;

    /// <summary>
    /// O conteúdo carrega um segredo (código de verificação, link de redefinição): o provedor <c>log</c> só mostra o
    /// texto em Development.
    /// </summary>
    public bool ContainsSecret { get; set; }
}

/// <summary>Conteúdo renderizado de um template: assunto, HTML e texto simples.</summary>
public class EmailContentInfo
{
    public string Subject { get; set; } = string.Empty;
    public string Html { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}

/// <summary>Envio aceito pelo provedor.</summary>
public class EmailSendResult
{
    /// <summary>Id da mensagem no provedor (<c>x-message-id</c> na MailerSend); nulo no provedor <c>log</c>.</summary>
    public string? ProviderMessageId { get; set; }
}

using Pontua.DTO.Email;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Renderiza um template de <c>Pontua.Infra/EmailTemplates/</c> dentro do layout (007, R-04; regras em
/// <c>docs/design/emails/README.md</c>): <c>{{chave}}</c> com HTML-encode no HTML e texto puro no <c>.txt</c>, seções
/// <c>{{#chave}}…{{/chave}}</c>/<c>{{^chave}}…{{/chave}}</c>, assunto e pré-cabeçalho nas duas primeiras linhas do HTML.
/// As chaves globais <c>appUrl</c> (<c>App:FrontendBaseUrl</c>) e <c>recipientEmail</c> são preenchidas pelo
/// renderizador. Chave obrigatória sem valor ou template inexistente → <see cref="InvalidOperationException"/> (a
/// mensagem cita só o template e o nome da chave, nunca valores).
/// </summary>
public interface IEmailTemplateRenderer
{
    /// <param name="template">Nome do template (ex.: <c>email-verification-code</c>).</param>
    /// <param name="recipientEmail">Destinatário (chave global <c>recipientEmail</c>).</param>
    /// <param name="values">Valores dos placeholders (texto puro; o renderizador codifica).</param>
    EmailContentInfo Render(string template, string recipientEmail, IReadOnlyDictionary<string, string> values);
}

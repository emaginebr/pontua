using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Pontua.DTO.Email;
using Pontua.DTO.Settings;
using Pontua.Infra.Interfaces.AppServices;

namespace Pontua.Infra.AppServices;

/// <summary>
/// Renderizador dos templates embutidos em <c>Pontua.Infra/EmailTemplates/</c> (007, R-04; contrato em
/// <c>docs/design/emails/README.md</c>). Subconjunto mínimo do Mustache, sem dependência nova:
/// <list type="number">
/// <item>Assunto e pré-cabeçalho: duas primeiras linhas do <c>&lt;tipo&gt;.html</c> (<c>&lt;!-- subject: … --&gt;</c> e
/// <c>&lt;!-- preheader: … --&gt;</c>), resolvidos como texto puro e removidos do corpo.</item>
/// <item>Seções <c>{{#chave}}…{{/chave}}</c> (só com valor) e <c>{{^chave}}…{{/chave}}</c> (só sem valor) são resolvidas
/// antes das chaves simples. Toda chave usada como seção é opcional; as demais são obrigatórias.</item>
/// <item><c>{{chave}}</c>: HTML-encode (<c>&amp; &lt; &gt; " '</c>) sempre no HTML, inclusive em <c>href</c>; nunca no texto.</item>
/// <item><c>{{@content}}</c> só no layout: recebe o corpo já renderizado, sem novo encode.</item>
/// </list>
/// Cada passo é uma única passada de regex sobre o template: valores inseridos nunca são reprocessados (um valor com
/// <c>{{…}}</c> não vira placeholder). Singleton: os templates são lidos uma vez e ficam em memória.
/// </summary>
public class EmailTemplateRenderer : IEmailTemplateRenderer
{
    public const string RESOURCE_PREFIX = "Pontua.Infra.EmailTemplates.";
    public const string LAYOUT = "_layout";
    public const string KEY_APP_URL = "appUrl";
    public const string KEY_RECIPIENT_EMAIL = "recipientEmail";
    public const string KEY_SUBJECT = "subject";
    public const string KEY_PREHEADER = "preheader";
    public const string KEY_CONTENT = "@content";

    private static readonly Regex SECTION = new(@"\{\{([#^])([A-Za-z][A-Za-z0-9_]*)\}\}(.*?)\{\{/\2\}\}",
        RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex KEY = new(@"\{\{(@?[A-Za-z][A-Za-z0-9_]*)\}\}",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex SUBJECT_LINE = new(@"^<!--\s*subject:\s*(.*?)\s*-->$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex PREHEADER_LINE = new(@"^<!--\s*preheader:\s*(.*?)\s*-->$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly string _appUrl;
    private readonly ConcurrentDictionary<string, ParsedTemplate> _cache = new(StringComparer.Ordinal);
    private readonly Lazy<(string Html, string Text)> _layout;

    public EmailTemplateRenderer(IOptions<AppSettings> appSettings)
    {
        _appUrl = (appSettings.Value.FrontendBaseUrl ?? string.Empty).Trim().TrimEnd('/');
        _layout = new Lazy<(string, string)>(() => (ReadResource(LAYOUT + ".html"), ReadResource(LAYOUT + ".txt")));
    }

    public EmailContentInfo Render(string template, string recipientEmail, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (string.IsNullOrWhiteSpace(template) || template.StartsWith('_'))
            throw new InvalidOperationException("Template de email inválido.");

        var parsed = _cache.GetOrAdd(template, Parse);
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
            all[key] = value;
        // Globais: preenchidas aqui, sempre (prevalecem sobre o que o chamador mandar).
        all[KEY_APP_URL] = _appUrl;
        all[KEY_RECIPIENT_EMAIL] = (recipientEmail ?? string.Empty).Trim();

        foreach (var key in parsed.RequiredKeys)
            if (!HasValue(all, key))
                throw new InvalidOperationException($"Template de email '{template}': chave obrigatória '{key}' sem valor.");

        var subject = Resolve(parsed.Subject, all, parsed, encode: false);
        var preheader = Resolve(parsed.Preheader, all, parsed, encode: false);
        var htmlBody = Resolve(parsed.Html, all, parsed, encode: true);
        var textBody = Resolve(parsed.Text, all, parsed, encode: false);

        var layoutValues = new Dictionary<string, string>(all, StringComparer.Ordinal)
        {
            [KEY_SUBJECT] = subject,
            [KEY_PREHEADER] = preheader
        };
        var (layoutHtml, layoutText) = _layout.Value;

        return new EmailContentInfo
        {
            Subject = subject,
            Html = ApplyLayout(layoutHtml, htmlBody, layoutValues, template, encode: true),
            Text = ApplyLayout(layoutText, textBody, layoutValues, template, encode: false)
        };
    }

    /// <summary>Codifica <c>&amp; &lt; &gt; " '</c> (README › regra 2); demais caracteres (acentos) ficam como estão.</summary>
    public static string HtmlEncode(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        var builder = new StringBuilder(value.Length + 16);
        foreach (var c in value)
        {
            builder.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&#39;",
                _ => c.ToString()
            });
        }

        return builder.ToString();
    }

    /// <summary>Lê um recurso embutido (<c>_layout.html</c>, <c>invitation.txt</c>…); quebras de linha normalizadas em <c>\n</c>.</summary>
    public static string ReadResource(string fileName)
    {
        var assembly = typeof(EmailTemplateRenderer).Assembly;
        using var stream = assembly.GetManifestResourceStream(RESOURCE_PREFIX + fileName)
            ?? throw new InvalidOperationException($"Template de email '{fileName}' não encontrado.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    /// <summary>Existe o recurso embutido <c>&lt;template&gt;.html</c>/<c>.txt</c>.</summary>
    public static bool ResourceExists(string fileName) =>
        typeof(EmailTemplateRenderer).Assembly.GetManifestResourceNames().Contains(RESOURCE_PREFIX + fileName, StringComparer.Ordinal);

    private static ParsedTemplate Parse(string template)
    {
        var html = ReadResource(template + ".html");
        var text = ReadResource(template + ".txt");

        var lines = html.Split('\n');
        var subjectMatch = lines.Length > 0 ? SUBJECT_LINE.Match(lines[0].Trim()) : Match.Empty;
        var preheaderMatch = lines.Length > 1 ? PREHEADER_LINE.Match(lines[1].Trim()) : Match.Empty;
        if (!subjectMatch.Success || !preheaderMatch.Success)
            throw new InvalidOperationException(
                $"Template de email '{template}': as duas primeiras linhas devem ser <!-- subject: … --> e <!-- preheader: … -->.");
        var subject = subjectMatch.Groups[1].Value;
        var preheader = preheaderMatch.Groups[1].Value;
        var body = string.Join('\n', lines.Skip(2));

        var sources = new[] { subject, preheader, body, text };
        var optional = sources
            .SelectMany(s => SECTION.Matches(s).Select(m => m.Groups[2].Value))
            .ToHashSet(StringComparer.Ordinal);
        // Seções podem conter seções de outra chave: coleta as chaves também dentro delas.
        var required = sources
            .SelectMany(AllKeys)
            .Where(k => k != KEY_CONTENT && k != KEY_SUBJECT && k != KEY_PREHEADER && !optional.Contains(k))
            .ToHashSet(StringComparer.Ordinal);
        if (sources.Any(s => s.Contains("{{@", StringComparison.Ordinal)))
            throw new InvalidOperationException($"Template de email '{template}': {{{{@content}}}} é reservado ao layout.");

        return new ParsedTemplate(template, subject, preheader, body, text, optional, required);
    }

    private static IEnumerable<string> AllKeys(string source)
    {
        foreach (Match match in KEY.Matches(source))
            yield return match.Groups[1].Value;
        foreach (Match match in SECTION.Matches(source))
            yield return match.Groups[2].Value;
    }

    private static bool HasValue(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value);

    /// <summary>Seções (repetidas até não sobrar nenhuma, para seções de chaves diferentes aninhadas) e depois chaves.</summary>
    private static string Resolve(string source, IReadOnlyDictionary<string, string> values, ParsedTemplate parsed, bool encode)
    {
        var current = source;
        for (var depth = 0; depth < 8 && SECTION.IsMatch(current); depth++)
        {
            current = SECTION.Replace(current, match =>
            {
                var has = HasValue(values, match.Groups[2].Value);
                var show = match.Groups[1].Value == "#" ? has : !has;
                return show ? match.Groups[3].Value : string.Empty;
            });
        }

        return KEY.Replace(current, match =>
        {
            var key = match.Groups[1].Value;
            if (HasValue(values, key))
                return encode ? HtmlEncode(values[key]) : values[key];
            if (parsed.OptionalKeys.Contains(key))
                return string.Empty;
            throw new InvalidOperationException($"Template de email '{parsed.Name}': chave '{key}' sem valor.");
        });
    }

    private static string ApplyLayout(string layout, string content, IReadOnlyDictionary<string, string> values,
        string template, bool encode) =>
        // Uma passada só: o conteúdo inserido em {{@content}} não é relido (nem codificado de novo).
        KEY.Replace(layout, match =>
        {
            var key = match.Groups[1].Value;
            if (key == KEY_CONTENT)
                return content;
            if (!HasValue(values, key))
                throw new InvalidOperationException($"Layout do email '{template}': chave obrigatória '{key}' sem valor.");
            return encode ? HtmlEncode(values[key]) : values[key];
        });

    private sealed record ParsedTemplate(
        string Name,
        string Subject,
        string Preheader,
        string Html,
        string Text,
        IReadOnlySet<string> OptionalKeys,
        IReadOnlySet<string> RequiredKeys);
}

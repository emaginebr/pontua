using Pontua.Domain.Enums;
using Pontua.Domain.Exceptions;

namespace Pontua.Domain.Models;

/// <summary>
/// Feriado da empresa (014, data-model.md › holidays) num dia local da empresa. A abrangência define quem folga:
/// <see cref="HolidayScope.Company"/> (todos, sem região nem equipe), <see cref="HolidayScope.Region"/> (só
/// <see cref="RegionId"/>) ou <see cref="HolidayScope.Team"/> (só <see cref="TeamId"/>). Criado por <see cref="Create"/>;
/// depois só o nome muda (<see cref="Rename"/>). Remoção física.
/// </summary>
public class Holiday
{
    public const int NAME_MAX_LENGTH = 80;
    public const int NATIONAL_KEY_MAX_LENGTH = 40;
    public const string NAME_REQUIRED_MESSAGE = "O nome do feriado é obrigatório.";
    public static readonly string NAME_TOO_LONG_MESSAGE = $"O nome do feriado pode ter no máximo {NAME_MAX_LENGTH} caracteres.";
    public const string SCOPE_INVALID_MESSAGE = "Abrangência inválida. Use company, region ou team.";
    public const string REGION_REQUIRED_MESSAGE = "Informe a região do feriado.";
    public const string TEAM_REQUIRED_MESSAGE = "Informe a equipe do feriado.";
    public const string REGION_NOT_ALLOWED_MESSAGE = "A região só é informada em feriados regionais.";
    public const string TEAM_NOT_ALLOWED_MESSAGE = "A equipe só é informada em feriados de equipe.";

    public long HolidayId { get; set; }
    public long CompanyId { get; private set; }

    /// <summary>Dia local da empresa.</summary>
    public DateOnly Date { get; private set; }

    public string Name { get; private set; } = string.Empty;
    public HolidayScope Scope { get; private set; }
    public long? RegionId { get; private set; }
    public long? TeamId { get; private set; }

    /// <summary>Chave do feriado nacional importado (ex.: <c>christmas</c>); nula nos cadastrados à mão.</summary>
    public string? NationalKey { get; private set; }

    public long CreatedByMemberId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public Region? Region { get; set; }
    public Team? Team { get; set; }

    public bool IsNational => NationalKey != null;

    /// <summary>Cria um feriado validando o nome e a coerência entre abrangência, região e equipe (check do banco).</summary>
    public static Holiday Create(
        long companyId,
        DateOnly date,
        string? name,
        HolidayScope scope,
        long? regionId,
        long? teamId,
        long createdByMemberId,
        DateTime utcNow,
        string? nationalKey = null)
    {
        var errors = new List<FieldError>();
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
            errors.Add(new FieldError("name", NAME_REQUIRED_MESSAGE));
        else if (normalized.Length > NAME_MAX_LENGTH)
            errors.Add(new FieldError("name", NAME_TOO_LONG_MESSAGE));

        if (!Enum.IsDefined(scope))
            errors.Add(new FieldError("scope", SCOPE_INVALID_MESSAGE));
        else
        {
            if (scope == HolidayScope.Region && regionId == null)
                errors.Add(new FieldError("regionId", REGION_REQUIRED_MESSAGE));
            if (scope != HolidayScope.Region && regionId != null)
                errors.Add(new FieldError("regionId", REGION_NOT_ALLOWED_MESSAGE));
            if (scope == HolidayScope.Team && teamId == null)
                errors.Add(new FieldError("teamId", TEAM_REQUIRED_MESSAGE));
            if (scope != HolidayScope.Team && teamId != null)
                errors.Add(new FieldError("teamId", TEAM_NOT_ALLOWED_MESSAGE));
        }

        if (errors.Count > 0)
            throw new ValidationException(errors[0].Message, errors);

        return new Holiday
        {
            CompanyId = companyId,
            Date = date,
            Name = normalized,
            Scope = scope,
            RegionId = regionId,
            TeamId = teamId,
            NationalKey = nationalKey,
            CreatedByMemberId = createdByMemberId,
            CreatedAt = utcNow
        };
    }

    /// <summary>Troca o nome (data e abrangência não mudam: remover e cadastrar de novo).</summary>
    public void Rename(string? name)
    {
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
            throw new ValidationException("name", NAME_REQUIRED_MESSAGE);
        if (normalized.Length > NAME_MAX_LENGTH)
            throw new ValidationException("name", NAME_TOO_LONG_MESSAGE);
        Name = normalized;
    }
}

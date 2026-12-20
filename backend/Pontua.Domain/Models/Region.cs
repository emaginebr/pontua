namespace Pontua.Domain.Models;

/// <summary>Região da empresa (014, data-model.md › regions), usada pelos feriados regionais. Remoção física, só se não usada.</summary>
public class Region
{
    public const int NAME_MAX_LENGTH = 80;

    public long RegionId { get; set; }
    public long CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

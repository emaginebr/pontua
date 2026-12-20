using Pontua.Domain.Models;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Carrega em lote o <see cref="HolidayCalendar"/> de membros num intervalo (014, R-01/R-03): uma consulta aos feriados
/// da empresa e, só se houver feriado de região ou equipe, uma aos vínculos de colaborador dos membros.
/// </summary>
public interface IHolidayCalendarLoader
{
    Task<HolidayCalendar> LoadAsync(long companyId, string timeZoneId, IReadOnlyCollection<long> memberIds, DateOnly start, DateOnly end);
}

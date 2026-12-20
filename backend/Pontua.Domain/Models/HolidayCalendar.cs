using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>
/// Calendário de feriados de um lote de membros num intervalo (014, R-01/R-03) — objeto calculado, montado em lote
/// pelo <see cref="Interfaces.IHolidayCalendarLoader"/> e aplicado pelo <see cref="Interfaces.IScheduleResolver"/>.
/// <list type="bullet">
/// <item>Empresa: vale para todos.</item>
/// <item>Região: vale para quem, no dia, tem vínculo ativo de colaborador numa equipe não excluída cuja região
/// <b>atual</b> é a do feriado.</item>
/// <item>Equipe: vale para quem, no dia, tem vínculo ativo de colaborador naquela equipe (não excluída).</item>
/// </list>
/// Vínculo ativo no dia D: data local de <c>added_at</c> ≤ D e (<c>removed_at</c> nulo ou data local de
/// <c>removed_at</c> &gt; D) — mesma convenção da atividade do membro.
/// </summary>
public sealed class HolidayCalendar
{
    public static readonly HolidayCalendar Empty = new(
        Array.Empty<Holiday>(), Array.Empty<TeamLinkPeriod>());

    private readonly Dictionary<DateOnly, List<Holiday>> _byDate;
    private readonly Dictionary<long, List<TeamLinkPeriod>> _linksByMember;

    /// <param name="holidays">Feriados da empresa no intervalo.</param>
    /// <param name="links">
    /// Vínculos de colaborador dos membros (ativos e encerrados), já em datas locais, com a região atual da equipe.
    /// Vínculos de equipes excluídas não entram.
    /// </param>
    public HolidayCalendar(IEnumerable<Holiday> holidays, IEnumerable<TeamLinkPeriod> links)
    {
        _byDate = holidays
            .GroupBy(h => h.Date)
            .ToDictionary(g => g.Key, g => g.OrderBy(h => h.Scope).ThenBy(h => h.HolidayId).ToList());
        _linksByMember = links
            .GroupBy(l => l.MemberId)
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    public bool IsEmpty => _byDate.Count == 0;

    /// <summary>
    /// Feriado que vale para o membro no dia, ou <c>null</c>. Havendo mais de um, prevalece o de maior abrangência
    /// (empresa &gt; região &gt; equipe).
    /// </summary>
    public HolidayRef? For(long memberId, DateOnly date)
    {
        if (!_byDate.TryGetValue(date, out var holidays))
            return null;

        List<TeamLinkPeriod>? active = null;
        foreach (var holiday in holidays)
        {
            if (holiday.Scope == HolidayScope.Company)
                return ToRef(holiday);

            active ??= _linksByMember.TryGetValue(memberId, out var links)
                ? links.Where(l => l.IsActiveOn(date)).ToList()
                : new List<TeamLinkPeriod>();
            if (active.Count == 0)
                return null;

            var applies = holiday.Scope switch
            {
                HolidayScope.Region => active.Any(l => l.RegionId != null && l.RegionId == holiday.RegionId),
                HolidayScope.Team => active.Any(l => l.TeamId == holiday.TeamId),
                _ => false
            };
            if (applies)
                return ToRef(holiday);
        }
        return null;
    }

    private static HolidayRef ToRef(Holiday holiday) => new(holiday.HolidayId, holiday.Name, holiday.Scope);
}

/// <summary>
/// Vínculo de colaborador com uma equipe em datas locais da empresa: ativo de <see cref="From"/> (inclusive) até
/// <see cref="Until"/> (exclusive; nulo = ainda ativo). <see cref="RegionId"/> é a região atual da equipe.
/// </summary>
public sealed record TeamLinkPeriod(long MemberId, long TeamId, long? RegionId, DateOnly From, DateOnly? Until)
{
    public bool IsActiveOn(DateOnly date) => From <= date && (Until == null || Until.Value > date);
}

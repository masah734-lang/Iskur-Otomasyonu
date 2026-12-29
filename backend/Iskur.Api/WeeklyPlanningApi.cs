using static Iskur.Api.PlanningRules;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Iskur.Api;

public record WeekVersionDto(Dictionary<string, string?> Versions);
public record WeekPlanDto(Dictionary<string, string?> Versions, List<DayDto> Days, List<DateOnly>? ExamDates, bool Submit);

public partial class ApiController
{
    const string WeekPlanRoute = "students/{id:int}/plan-weeks/{weekStart}";

    static bool ValidWeek(DateOnly start) => start >= new DateOnly(2019, 12, 30) &&
        start <= new DateOnly(2100, 12, 31) && start.DayOfWeek == DayOfWeek.Monday;

    static string MonthKey(DateOnly date) => date.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    static DateOnly[] WeekDates(DateOnly start) => Enumerable.Range(0, 7).Select(start.AddDays).ToArray();

    // Aylık kayıt birden fazla haftanın taslak ve gönderilmiş günlerini bir arada tutabilir.
    static bool IsSubmitted(PlanDay day) => day.MonthlyPlan.Status == "Submitted" && day.Decision != "Draft";

    async Task<Dictionary<string, MonthlyPlan?>> WeekPlans(int id, DateOnly[] dates)
    {
        var months = dates.Where(d => d.Year is >= 2020 and <= 2100).Select(MonthKey).Distinct().ToArray();
        var first = dates[0];
        var last = dates[6];
        var plans = await db.Plans.Include(p => p.Days).Where(p => p.ParticipationId == id &&
            ((p.Year == first.Year && p.Month == first.Month) || (p.Year == last.Year && p.Month == last.Month)))
            .ToDictionaryAsync(p => MonthKey(new DateOnly(p.Year, p.Month, 1)));
        return months.ToDictionary(month => month, month => plans.GetValueOrDefault(month));
    }

    static bool WeekVersionMatches(Dictionary<string, MonthlyPlan?> plans, Dictionary<string, string?> versions) =>
        plans.All(entry => versions.TryGetValue(entry.Key, out var version) &&
            version == (entry.Value is null ? null : Convert.ToBase64String(entry.Value.Version)));

    static IEnumerable<PlanDay> DaysInWeek(MonthlyPlan? plan, DateOnly[] dates) =>
        plan?.Days.Where(day => day.Date >= dates[0] && day.Date <= dates[6]) ?? [];

    async Task<HashSet<string>> EditableMonths(int id, DateOnly[] dates, Dictionary<string, MonthlyPlan?> plans, DateOnly today)
    {
        var editable = new HashSet<string>();
        foreach (var date in dates.DistinctBy(MonthKey).Where(d => d.Year is >= 2020 and <= 2100))
        {
            var month = MonthKey(date);
            if (!DaysInWeek(plans[month], dates).Any(IsSubmitted) &&
                await EditingAllowed(id, date.Year, date.Month, today))
                editable.Add(month);
        }
        return editable;
    }

    static bool ProgramWeekday(DateOnly date, Participation participation) =>
        date.Year is >= 2020 and <= 2100 && date >= participation.Start && date <= participation.End &&
        date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    Task<Dictionary<DateOnly, Holiday>> WeekHolidays(DateOnly[] dates) =>
        db.Holidays.Where(h => h.Date >= dates[0] && h.Date <= dates[6]).ToDictionaryAsync(h => h.Date);

    static bool WorkAllowed(Holiday? holiday, string kind) => holiday is null || (holiday.AfternoonOnly && kind == "Morning");

    void TouchPlan(MonthlyPlan plan)
    {
        plan.UpdatedAt = Now;
        var entry = db.Entry(plan);
        if (entry.State != EntityState.Added)
            entry.Property(p => p.UpdatedAt).IsModified = true;
    }

    [HttpGet("students/{id:int}/plan-months/{year:int}/{month:int}")]
    public async Task<IActionResult> GetPlanMonth(int id, int year, int month)
    {
        if (year is < 2020 or > 2100 || month is < 1 or > 12) return Invalid("Geçersiz ay.");
        if (!await Can(id)) return Forbid();

        var first = new DateOnly(year, month, 1);
        var next = first.AddMonths(1);
        var plan = await db.Plans.Include(p => p.Days).AsNoTracking()
            .SingleOrDefaultAsync(p => p.ParticipationId == id && p.Year == year && p.Month == month);
        var holidays = await db.Holidays.AsNoTracking().Where(h => h.Date >= first && h.Date < next)
            .Select(h => new { h.Date, h.Name, h.AfternoonOnly }).ToListAsync();
        var studentsOwnPlan = StudentRole;
        var planningNote = await db.Assignments.AsNoTracking()
            .Where(a => a.ParticipationId == id && a.End == null && a.AdvisorId != null)
            .Select(a => new { text = a.Advisor!.PlanningNote, updatedAt = a.Advisor.PlanningNoteUpdatedAt })
            .SingleOrDefaultAsync();

        return Ok(new
        {
            holidays, planningNote,
            examDates = studentsOwnPlan ? await Exams(plan?.Id) : [],
            days = (plan?.Days ?? [])
                .Where(d => d.Date >= first && d.Date < next && (studentsOwnPlan || IsSubmitted(d)))
                .Select(d => new
                {
                    d.Date, d.Kind, d.Conflict, d.Note, d.Reason,
                    decision = IsSubmitted(d) ? d.Decision : "Draft"
                })
        });
    }

    [HttpGet(WeekPlanRoute)]
    public async Task<IActionResult> GetPlanWeek(int id, DateOnly weekStart)
    {
        if (!ValidWeek(weekStart)) return Invalid("Haftanın pazartesi tarihini girin.");
        if (!await Can(id)) return Forbid();
        var participation = await db.Participations.FindAsync(id);
        if (participation is null) return NotFound();
        var dates = WeekDates(weekStart);
        var plans = await WeekPlans(id, dates);
        var holidays = await WeekHolidays(dates);
        HashSet<string> editable = StudentRole && participation.Active ? await EditableMonths(id, dates, plans, FinalRules.LocalDate(Now)) : [];
        var planIds = plans.Values.OfType<MonthlyPlan>().Select(p => p.Id).ToArray();
        List<DateOnly> examDates = StudentRole ? await db.Set<PlanExamDate>().Where(e => planIds.Contains(e.MonthlyPlanId) &&
            e.Date >= weekStart && e.Date <= dates[6]).Select(e => e.Date).ToListAsync() : [];
        var days = plans.Values.SelectMany(p => DaysInWeek(p, dates)).Where(day => StudentRole || IsSubmitted(day));
        var today = FinalRules.LocalDate(Now);
        var withdrawable = new List<string>();
        if (StudentRole && participation.Active)
        {
            foreach (var date in dates.DistinctBy(MonthKey).Where(d => plans.ContainsKey(MonthKey(d))))
            {
                var submitted = DaysInWeek(plans[MonthKey(date)], dates).Where(IsSubmitted).ToArray();
                if (submitted.Length > 0 && submitted.All(day => day.Decision != "Accepted" || day.Date > today) &&
                    await EditingAllowed(id, date.Year, date.Month, today) &&
                    !await HasRecordedActivity(submitted.Select(day => day.Id)))
                    withdrawable.Add(MonthKey(date));
            }
        }

        return Ok(new
        {
            versions = plans.ToDictionary(p => p.Key, p => p.Value is null ? null : Convert.ToBase64String(p.Value.Version)),
            editableDates = dates.Where(date => ProgramWeekday(date, participation) && editable.Contains(MonthKey(date)) &&
                WorkAllowed(holidays.GetValueOrDefault(date), "Morning")),
            holidays = holidays.Values,
            examDates,
            withdrawable,
            days = days.OrderBy(d => d.Date).Select(d => new
            {
                d.Id, d.Date, d.Kind, d.Minutes, d.Note, d.Conflict, d.Reason,
                decision = IsSubmitted(d) ? d.Decision : "Draft"
            })
        });
    }

    [HttpPut(WeekPlanRoute), Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> SavePlanWeek(int id, DateOnly weekStart, WeekPlanDto input)
    {
        if (!ValidWeek(weekStart)) return Invalid("Haftanın pazartesi tarihini girin.");
        var dates = WeekDates(weekStart);
        var selected = input.Days.Select(d => d.Date).ToHashSet();
        var exams = (input.ExamDates ?? []).ToHashSet();
        if (selected.Count != input.Days.Count || selected.Overlaps(exams) ||
            selected.Concat(exams).Any(date => date < weekStart || date > dates[6]))
            return Invalid("Çalışma ve sınav günleri farklı ve seçili haftaya ait olmalıdır.");
        if (input.Days.Any(d => d.Kind is not ("Full" or "Morning" or "Afternoon") || d.Note?.Length > 500))
            return Invalid("Çalışma türünü ve en fazla 500 karakterlik açıklamayı kontrol edin.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockParticipation(id);
        if (!await Can(id)) return Forbid();
        var participation = await db.Participations.SingleAsync(p => p.Id == id);
        if (!participation.Active) return Invalid("Program katılımınız pasif.");

        var plans = await WeekPlans(id, dates);
        if (!WeekVersionMatches(plans, input.Versions)) return Changed("Plan değişti. Haftayı yeniden açın.");
        var editable = await EditableMonths(id, dates, plans, FinalRules.LocalDate(Now));
        if (editable.Count == 0 || selected.Concat(exams).Any(date =>
            !ProgramWeekday(date, participation) || !editable.Contains(MonthKey(date))))
            return Invalid("Yalnızca düzenlemeye açık hafta içi günlerini değiştirebilirsiniz.");

        var holidays = await WeekHolidays(dates);
        if (input.Days.Any(d => !WorkAllowed(holidays.GetValueOrDefault(d.Date), d.Kind)))
            return Invalid("Resmî tatilde yalnızca çalışma saatine izin verilen oturum seçilebilir.");

        var locked = plans.Where(p => !editable.Contains(p.Key)).SelectMany(p => DaysInWeek(p.Value, dates)).ToArray();
        if (ExceedsWeeklyLimit(selected.Concat(locked.Where(d => d.Decision != "Rejected").Select(d => d.Date))))
            return Invalid("Bir haftada en fazla 3 çalışma günü seçilebilir.");
        if (input.Submit && selected.Count == 0 &&
            dates.Any(date => ProgramWeekday(date, participation) && editable.Contains(MonthKey(date)) &&
                !exams.Contains(date) && WorkAllowed(holidays.GetValueOrDefault(date), "Morning")) &&
            !locked.Any(day => IsSubmitted(day) && day.Decision != "Rejected"))
            return Invalid("Çalışmaya uygun bir hafta için en az bir gün seçin.");

        var courses = await db.Courses.Where(c => c.ParticipationId == id).ToListAsync();
        var conflicts = input.Days.ToDictionary(d => d.Date, d => courses.Any(c =>
            c.DayOfWeek == (int)d.Date.DayOfWeek && Conflicts(c.StartMinute, c.EndMinute, d.Kind)));
        if (input.Submit && input.Days.Any(d => conflicts[d.Date] && string.IsNullOrWhiteSpace(d.Note)))
            return Invalid("Dersle çakışan çalışma günleri için açıklama girin.");

        foreach (var date in dates.DistinctBy(MonthKey).Where(d => editable.Contains(MonthKey(d))))
        {
            var month = MonthKey(date);
            var updates = input.Days.Where(d => MonthKey(d.Date) == month).ToArray();
            var newExams = exams.Where(d => MonthKey(d) == month).ToHashSet();
            var plan = plans[month];
            if (plan is null)
            {
                if (updates.Length == 0 && newExams.Count == 0) continue;
                plan = new MonthlyPlan { ParticipationId = id, Year = date.Year, Month = date.Month };
                db.Plans.Add(plan);
            }
            else
            {
                await Snapshot(plan, input.Submit ? "BeforeWeekSubmit" : "BeforeWeekSave");
                var previousExams = await db.Set<PlanExamDate>().Where(e => e.MonthlyPlanId == plan.Id &&
                    e.Date >= weekStart && e.Date <= dates[6]).ToListAsync();
                db.RemoveRange(previousExams.Where(e => !newExams.Contains(e.Date)));
                newExams.ExceptWith(previousExams.Select(e => e.Date));
            }

            if (plan.Status == "Draft")
                foreach (var day in plan.Days) day.Decision = "Draft";

            var previous = DaysInWeek(plan, dates).ToDictionary(d => d.Date);
            foreach (var removal in previous.Values.Where(d => !selected.Contains(d.Date)))
            {
                plan.Days.Remove(removal);
                db.PlanDays.Remove(removal);
            }
            foreach (var update in updates)
            {
                if (!previous.TryGetValue(update.Date, out var day))
                {
                    day = new PlanDay { Date = update.Date };
                    plan.Days.Add(day);
                }
                day.Kind = update.Kind;
                day.Minutes = FinalRules.Slots(update.Kind).Sum(FinalRules.Minutes);
                day.Note = update.Note?.Trim() ?? "";
                day.Conflict = conflicts[update.Date];
                day.Decision = input.Submit ? "Pending" : "Draft";
            }
            foreach (var exam in newExams)
                db.Add(new PlanExamDate { MonthlyPlan = plan, Date = exam });

            plan.Status = plan.Days.Any(d => d.Decision != "Draft") ? "Submitted" : "Draft";
            TouchPlan(plan);
        }

        Log(input.Submit ? "PlanWeekSubmit" : "PlanWeekSave", id);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok();
    }

    [HttpPost(WeekPlanRoute + "/withdraw"), Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> WithdrawWeek(int id, DateOnly weekStart, WeekVersionDto input)
    {
        if (!ValidWeek(weekStart)) return Invalid("Haftanın pazartesi tarihini girin.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockParticipation(id);
        if (!await Can(id)) return Forbid();
        if (!await db.Participations.AnyAsync(p => p.Id == id && p.Active)) return Invalid("Program katılımınız pasif.");

        var dates = WeekDates(weekStart);
        var plans = await WeekPlans(id, dates);
        if (!WeekVersionMatches(plans, input.Versions)) return Changed("Plan değişti. Haftayı yeniden açın.");
        var today = FinalRules.LocalDate(Now);
        var rows = plans.Values.SelectMany(p => DaysInWeek(p, dates)).Where(IsSubmitted).ToArray();
        if (rows.Length == 0) return Changed("Bu hafta incelemeye gönderilmiş gün bulunamadı.");

        var withdrawn = 0;
        foreach (var group in rows.GroupBy(day => day.MonthlyPlan))
        {
            var plan = group.Key;
            if (!await EditingAllowed(id, plan.Year, plan.Month, today) ||
                group.Any(day => day.Decision == "Accepted" && day.Date <= today) ||
                await HasRecordedActivity(group.Select(day => day.Id)))
                continue;

            await Snapshot(plan, "BeforeWeekWithdraw");
            foreach (var day in group)
            {
                day.Decision = "Draft";
                day.Reason = null;
                day.DecidedAt = null;
                day.DecidedById = null;
                withdrawn++;
            }
            if (plan.Days.All(day => day.Decision == "Draft")) plan.Status = "Draft";
            TouchPlan(plan);
        }
        if (withdrawn == 0) return Changed("Düzenleme süresi kapalı veya günlere bağlı kayıt var.");

        Log("PlanWeekWithdraw", id);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(new { withdrawn });
    }

    [HttpPut(WeekPlanRoute + "/approve"), Authorize(Roles = Roles.Advisor + "," + Roles.Management)]
    public async Task<IActionResult> ApproveWeek(int id, DateOnly weekStart, WeekVersionDto input)
    {
        if (!ValidWeek(weekStart)) return Invalid("Haftanın pazartesi tarihini girin.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockParticipation(id);
        if (!await Can(id)) return Forbid();

        var dates = WeekDates(weekStart);
        var plans = await WeekPlans(id, dates);
        if (!WeekVersionMatches(plans, input.Versions)) return Changed("Plan değişti. Haftayı yeniden açın.");
        var pending = plans.Values.SelectMany(p => DaysInWeek(p, dates))
            .Where(d => IsSubmitted(d) && d.Decision == "Pending").ToArray();
        if (pending.Length == 0) return Ok(new { approved = 0 });

        var participation = await db.Participations.SingleAsync(x => x.Id == id);
        if (!participation.Active || pending.Any(d => !ProgramWeekday(d.Date, participation)))
            return Invalid("Çalışma tarihleri aktif katılım aralığında olmalıdır.");
        var holidays = await WeekHolidays(dates);
        if (pending.Any(d => !WorkAllowed(holidays.GetValueOrDefault(d.Date), d.Kind)))
            return Invalid("Resmî tatile denk gelen günleri kontrol edin.");
        if (await HasRecordedActivity(pending.Select(d => d.Id)))
            return Changed("Yoklama veya izin kaydı bulunan çalışma günü değiştirilemez.");

        foreach (var group in pending.GroupBy(d => d.MonthlyPlan))
        {
            await Snapshot(group.Key, "BeforeWeekApprove");
            foreach (var day in group)
                SetDayDecision(day, "Accepted", null);
            TouchPlan(group.Key);
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(new { approved = pending.Length });
    }
}

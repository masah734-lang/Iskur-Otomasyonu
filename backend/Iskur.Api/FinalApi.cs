using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Iskur.Api;

public partial class ApiController
{
    DateTimeOffset Now => HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
    bool StudentRole => User.IsInRole(Roles.Student);
    bool AdvisorRole => User.IsInRole(Roles.Advisor);
    bool HeadRole => User.IsInRole(Roles.Head) || User.IsInRole(Roles.Deputy);

    Task<int?> MyFaculty() => db.Users.Where(x => x.Id == Uid).Select(x => x.FacultyId).SingleAsync();

    Task<int> ParticipationFaculty(int id) => db.Assignments.Where(x => x.ParticipationId == id && x.End == null)
        .Select(x => x.WorkUnit.FacultyId).SingleAsync();

    Task<Assignment?> CurrentAssignment(int id) =>
        db.Assignments.Include(x => x.WorkUnit).SingleOrDefaultAsync(x => x.ParticipationId == id && x.End == null);

    async Task<FacultyPolicy> Policy(int faculty) =>
        await db.Set<FacultyPolicy>().AsNoTracking().SingleOrDefaultAsync(x => x.FacultyId == faculty)
        ?? FinalRules.DefaultPolicy(faculty);

    IQueryable<PlanDay> AcceptedDays(int id) => db.PlanDays.Where(x =>
        x.MonthlyPlan.ParticipationId == id && x.Date <= x.MonthlyPlan.Participation.End && x.MonthlyPlan.Status == "Submitted" && x.Decision == "Accepted");

    IActionResult Invalid(string message) => BadRequest(new { message });
    IActionResult Changed(string message) => Conflict(new { message });
}

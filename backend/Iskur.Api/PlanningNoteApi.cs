using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Iskur.Api;

public sealed record PlanningNoteInput([StringLength(1000)] string? Text);

public partial class ApiController
{
    [HttpGet("advisor/planning-note"), Authorize(Roles = Roles.Advisor)]
    public async Task<IActionResult> GetPlanningNote()
    {
        var user = await users.FindByIdAsync(Uid);
        return Ok(new { text = user!.PlanningNote, updatedAt = user.PlanningNoteUpdatedAt });
    }

    [HttpPut("advisor/planning-note"), Authorize(Roles = Roles.Advisor)]
    public async Task<IActionResult> SetPlanningNote(PlanningNoteInput input)
    {
        var user = await users.FindByIdAsync(Uid);
        var text = input.Text?.Trim();
        user!.PlanningNote = string.IsNullOrWhiteSpace(text) ? null : text;
        user.PlanningNoteUpdatedAt = Now;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) return Changed("Not güncellenemedi. Sayfayı yenileyin.");
        Log("PlanningNoteChanged", Uid);
        await db.SaveChangesAsync();
        return Ok(new { text = user.PlanningNote, updatedAt = user.PlanningNoteUpdatedAt });
    }
}

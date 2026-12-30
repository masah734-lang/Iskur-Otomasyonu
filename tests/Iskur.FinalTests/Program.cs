using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Iskur.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

var password = Environment.GetEnvironmentVariable("ISKUR_DEMO_PASSWORD")
    ?? throw new InvalidOperationException("Demo parolasını ortam değişkeninde belirtin.");
var time = new TestTime { Current = new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.FromHours(3)) };
// WebApplicationFactory's solution-relative default assumes Iskur.Api is at the
// repository root. Locate the actual backend project independently of the launch directory.
DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
while (root is not null && !File.Exists(Path.Combine(root.FullName, "backend", "Iskur.Api", "Iskur.Api.csproj")))
    root = root.Parent;
if (root is null)
    throw new DirectoryNotFoundException("backend/Iskur.Api proje klasörü bulunamadı.");
var apiRoot = Path.Combine(root.FullName, "backend", "Iskur.Api");
using var app = new WebApplicationFactory<AppDb>().WithWebHostBuilder(builder =>
{
    builder.UseContentRoot(apiRoot);
    builder.UseEnvironment("Development");
    builder.ConfigureServices(services =>
    {
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(time);
        services.PostConfigure<BearerTokenOptions>(IdentityConstants.BearerScheme, o => o.TimeProvider = TimeProvider.System);
    });
});
using var anonymous = app.CreateClient();
await Status(anonymous.GetAsync("/api/students"), HttpStatusCode.Unauthorized);
using var management = await Login("yonetim");
using var advisor = await Login("danisman");
using var head = await Login("baskan");
using var student = await Login("ogrenci1");
var students = await Read(management, "/api/students");
var first = FindStudent("202600001");
var second = FindStudent("202600002");
var third = FindStudent("202600003");
var advisorLookups = await Read(advisor, "/api/lookups");
var unit = advisorLookups.GetProperty("workUnits").EnumerateArray()
    .Single(row => row.GetProperty("name").GetString() == "Bilgisayar Laboratuvarı").GetProperty("id").GetInt32();
var otherUnit = advisorLookups.GetProperty("workUnits").EnumerateArray()
    .Single(row => row.GetProperty("name").GetString() == "Fakülte Kütüphanesi").GetProperty("id").GetInt32();
Assert(advisorLookups.GetProperty("qrUnits").GetArrayLength() == 1 &&
    advisorLookups.GetProperty("qrUnits")[0].GetProperty("id").GetInt32() == unit, "Danışmanın QR birimleri");
Assert((await Read(student, "/api/lookups")).GetProperty("qrUnits").GetArrayLength() == 0, "Öğrenci QR dağıtamaz");
await Status(student.GetAsync($"/api/attendance/qr?unitId={unit}"), HttpStatusCode.Forbidden);
await Status(advisor.GetAsync($"/api/attendance/qr?unitId={otherUnit}"), HttpStatusCode.Forbidden);
await Status(student.GetAsync($"/api/students/{second}/leaves"), HttpStatusCode.Forbidden);
await Status(advisor.GetAsync($"/api/students/{third}/tasks"), HttpStatusCode.Forbidden);
Assert((await Read(advisor, $"/api/students/{first}")).GetProperty("iban").ValueKind == JsonValueKind.Null, "IBAN erişimi");
await Status(student.GetAsync("/api/reports/work?year=2026&csv=true"), HttpStatusCode.Forbidden);
Console.WriteLine("PASS: Roller, kayıt kapsamı ve hassas alanlar");

var profilePath = $"/api/students/{first}";
var profile = await Read(student, profilePath);
var updated = new ProfileDto(profile.GetProperty("fullName").GetString()!, profile.GetProperty("email").GetString()!,
    "05000000001", profile.GetProperty("nationalId").GetString()!, profile.GetProperty("iban").GetString()!);
await Status(student.PutAsJsonAsync(profilePath, updated), HttpStatusCode.OK);
Assert((await Read(student, profilePath)).GetProperty("phone").GetString() == updated.Phone, "Profil değişikliği kaydedildi");
await Status(student.PutAsJsonAsync(profilePath, updated with { Phone = profile.GetProperty("phone").GetString()! }), HttpStatusCode.OK);

var departmentId = profile.GetProperty("departmentId").GetInt32();
var filtered = await Read(management, $"/api/students?year=2026&month=11&departmentId={departmentId}");
Assert(filtered.GetArrayLength() == 2 && filtered.EnumerateArray().All(x => x.GetProperty("id").GetInt32() != third),
    "Ay/yıl ve bölüm filtresi doğru kayıtları döndürür");
Assert((await Read(management, "/api/students?year=2025&month=11")).GetArrayLength() == 0, "Başka yıl verisi görünmez");
Console.WriteLine("PASS: Öğrenci profili kaydı ve ay/yıl ile bölüm filtreleri");


// İŞKUR kuralları uygulama içinden değiştirilemez. Test için kurum verisini doğrudan hazırlıyoruz.
await Status(management.PutAsJsonAsync("/api/settings/policy", new
    { leaveDays = 10, leaveWarningDays = 2, absenceWarningDays = 1, medicalLeaveExempt = false }), HttpStatusCode.NotFound);
await Status(management.GetAsync("/api/settings/policy"), HttpStatusCode.NotFound);
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    var faculty = await db.Assignments.Where(x => x.ParticipationId == first && x.End == null)
        .Select(x => x.WorkUnit.FacultyId).SingleAsync();
    var policy = await db.Set<FacultyPolicy>().FindAsync(faculty);
    if (policy is null)
    {
        policy = FinalRules.DefaultPolicy(faculty);
        db.Add(policy);
    }
    policy.LeaveDays = 10;
    policy.LeaveWarningDays = 2;
    policy.AbsenceWarningDays = 1;
    policy.MedicalLeaveExempt = false;
    await db.SaveChangesAsync();
}
foreach (var id in new[] { first, second })
    foreach (var date in new[] { "2026-11-02", "2026-11-04" })
        await ApproveDay(id, date);

var leavePath = $"/api/students/{first}/leaves";
using var form = new MultipartFormDataContent();
form.Add(new StringContent("2026-11-02"), "start");
form.Add(new StringContent("2026-11-02"), "end");
form.Add(new StringContent("Personal"), "type");
form.Add(new StringContent("Örnek izin testi"), "reason");
form.Add(new ByteArrayContent("%PDF-1.7\n%%EOF\n"u8.ToArray()), "file", "ornek.pdf");
var leave = await Json(await Status(student.PostAsync(leavePath, form), HttpStatusCode.OK));
var leaveId = leave.GetProperty("id").GetInt32();
var balance = await Read(student, leavePath);
Assert(balance.GetProperty("pending").GetDecimal() == 0.5m, "Bekleyen yarım gün");
await Status(advisor.GetAsync($"{leavePath}/{leaveId}/attachment"), HttpStatusCode.Forbidden);
var attachment = await Status(student.GetAsync($"{leavePath}/{leaveId}/attachment"), HttpStatusCode.OK);
Assert(attachment.Content.Headers.ContentType?.MediaType == "application/pdf", "İzin belgesi");
await Status(management.PostAsJsonAsync($"{leavePath}/{leaveId}/decision", new { status = "Approved" }), HttpStatusCode.OK);
balance = await Read(student, leavePath);
Assert(balance.GetProperty("remaining").GetDecimal() == 9.5m &&
    balance.GetProperty("pending").GetDecimal() == 0m, "İzin onayı ve bakiye");
await Status(management.PostAsJsonAsync($"{leavePath}/{leaveId}/decision", new { status = "Approved" }), HttpStatusCode.Conflict);
Console.WriteLine("PASS: İzin belgesi, onay, bakiye ve tekrar karar kontrolü");

var taskPath = $"/api/students/{first}/tasks";
var task = await Json(await Status(advisor.PostAsJsonAsync(taskPath,
    new { description = "Test raporunu hazırla", dueDate = "2026-11-17" }), HttpStatusCode.OK));
var taskId = task.GetProperty("id").GetInt32();
await Status(advisor.PostAsJsonAsync($"{taskPath}/{taskId}/evaluation",
    new { completed = true, note = "Teslim alındı." }), HttpStatusCode.OK);
var tasks = await Read(student, taskPath + "?completed=true");
Assert(tasks.GetArrayLength() == 1 && tasks[0].GetProperty("notes").GetArrayLength() == 1 &&
    tasks[0].GetProperty("history").GetArrayLength() == 2, "Görev ve değerlendirme geçmişi");
var taskReport = await Read(advisor, "/api/reports/tasks?year=2026&month=11&completed=true");
Assert(taskReport.GetArrayLength() == 1 && taskReport[0].GetProperty("assessmentCount").GetInt32() == 1,
    "Danışman görev raporu");
Console.WriteLine("PASS: Görev ataması, değerlendirme, öğrenci görünümü ve danışman raporu");

var qrPath = $"/api/attendance/qr?unitId={unit}";
var punchPath = $"/api/students/{first}/attendance/scan";
using var secondStudent = await Login("ogrenci2");
var secondPunchPath = $"/api/students/{second}/attendance/scan";
time.Current = Istanbul(2026, 11, 2, 13, 30, 5);
var leaveToken = (await Read(advisor, qrPath)).GetProperty("token").GetString();
await Status(student.PostAsJsonAsync(punchPath, new { token = leaveToken }), HttpStatusCode.Conflict);
await Status(secondStudent.PostAsJsonAsync(secondPunchPath, new { token = leaveToken }), HttpStatusCode.OK);
var halfEntry = await Read(secondStudent, $"/api/students/{second}/attendance?year=2026&month=11");
Assert(halfEntry.GetProperty("actualMinutes").GetInt32() == 0, "Yarım gün yalnız giriş süre kazandırmaz");
time.Current = Istanbul(2026, 11, 2, 17, 0, 5);
var halfExit = (await Read(advisor, qrPath)).GetProperty("token").GetString();
await Status(secondStudent.PostAsJsonAsync(secondPunchPath, new { token = halfExit }), HttpStatusCode.OK);
var halfComplete = await Read(secondStudent, $"/api/students/{second}/attendance?year=2026&month=11");
Assert(halfComplete.GetProperty("actualMinutes").GetInt32() == 210, "Öğleden sonra giriş ve çıkış birlikte tamamlanır");
time.Current = Istanbul(2026, 11, 4, 8, 0, 5);
var firstToken = (await Read(advisor, qrPath)).GetProperty("token").GetString();
time.Current = Istanbul(2026, 11, 4, 8, 0, 30);
await Status(student.PostAsJsonAsync(punchPath, new { token = firstToken }), HttpStatusCode.BadRequest);
await Status(student.PostAsJsonAsync(punchPath, new { token = "bozuk-token" }), HttpStatusCode.BadRequest);
var newToken = (await Read(advisor, qrPath)).GetProperty("token").GetString();
await Status(student.PostAsJsonAsync(punchPath, new { token = newToken }), HttpStatusCode.OK);
await Status(student.PostAsJsonAsync(punchPath, new { token = newToken }), HttpStatusCode.Conflict);
var attendance = await Read(student, $"/api/students/{first}/attendance?year=2026&month=11");
Assert(attendance.GetProperty("actualMinutes").GetInt32() == 0, "Tam gün girişte süre tamamlanmaz");
Assert(attendance.GetProperty("rows").EnumerateArray().Where(row => row.GetProperty("date").GetString() == "2026-11-04")
    .All(row => row.GetProperty("status").GetString() == "CheckedIn" &&
        row.GetProperty("checkInAt").ValueKind == JsonValueKind.String && row.GetProperty("checkOutAt").ValueKind == JsonValueKind.Null),
    "İki oturum aynı günlük girişi gösterir, çıkış beklenir");
time.Current = Istanbul(2026, 11, 4, 8, 20, 0);
await Status(advisor.GetAsync(qrPath), HttpStatusCode.Conflict);
time.Current = Istanbul(2026, 11, 4, 12, 0, 5);
var lunchExit = (await Read(advisor, qrPath)).GetProperty("token").GetString();
await Status(student.PostAsJsonAsync(punchPath, new { token = lunchExit }), HttpStatusCode.BadRequest);
time.Current = Istanbul(2026, 11, 4, 13, 30, 5);
var lunchEntry = (await Read(advisor, qrPath)).GetProperty("token").GetString();
await Status(student.PostAsJsonAsync(punchPath, new { token = lunchEntry }), HttpStatusCode.BadRequest);
time.Current = Istanbul(2026, 11, 4, 17, 0, 5);
var exitReply = await Read(advisor, qrPath);
Assert(exitReply.GetProperty("phase").GetString() == "Exit", "Çıkış QR ayrı faz");
var exitToken = exitReply.GetProperty("token").GetString();
await Status(student.PostAsJsonAsync(punchPath, new { token = exitToken }), HttpStatusCode.OK);
await Status(student.PostAsJsonAsync(punchPath, new { token = exitToken }), HttpStatusCode.Conflict);
attendance = await Read(student, $"/api/students/{first}/attendance?year=2026&month=11");
Assert(attendance.GetProperty("actualMinutes").GetInt32() == 450, "Tam gün iki okutmayla tamamlanır");
Assert(attendance.GetProperty("rows").EnumerateArray().Where(row => row.GetProperty("date").GetString() == "2026-11-04")
    .All(row => row.GetProperty("status").GetString() == "Present" &&
        row.GetProperty("checkInAt").ValueKind == JsonValueKind.String && row.GetProperty("checkOutAt").ValueKind == JsonValueKind.String),
    "Her iki zaman kalıcıdır");
await Status(secondStudent.PostAsJsonAsync(secondPunchPath, new { token = exitToken }), HttpStatusCode.OK);
var exitOnly = await Read(secondStudent, $"/api/students/{second}/attendance?year=2026&month=11");
Assert(exitOnly.GetProperty("actualMinutes").GetInt32() == 210 &&
    exitOnly.GetProperty("rows").EnumerateArray().Where(row => row.GetProperty("date").GetString() == "2026-11-04")
        .All(row => row.GetProperty("status").GetString() == "Incomplete" &&
            row.GetProperty("checkInAt").ValueKind == JsonValueKind.Null &&
            row.GetProperty("checkOutAt").ValueKind == JsonValueKind.String), "Yalnız çıkış eksik yoklamadır");
time.Current = Istanbul(2026, 11, 4, 17, 20, 0);
await Status(advisor.GetAsync(qrPath), HttpStatusCode.Conflict);
Console.WriteLine("PASS: Giriş/çıkış, tam gün iki okutma, yarım gün, süre, izin, mükerrer ve eksik yoklama");

var secondAttendance = await Read(advisor, $"/api/students/{second}/attendance?year=2026&month=11");
var absent = secondAttendance.GetProperty("rows").EnumerateArray().First(row => row.GetProperty("status").GetString() == "Incomplete");
var absencesPath = $"/api/students/{second}/absence-reports";
var absence = await Json(await Status(advisor.PostAsJsonAsync(absencesPath, new
    { planDayId = absent.GetProperty("planDayId").GetInt32(), reason = "Test devamsızlığı" }), HttpStatusCode.OK));
var absenceId = absence.GetProperty("id").GetInt32();
Assert((await Read(management, absencesPath)).GetArrayLength() == 0, "Bildirim bölüm incelemesinde");
await Status(head.PostAsJsonAsync($"{absencesPath}/{absenceId}/decision", new { status = "Forwarded", reason = "İletildi" }), HttpStatusCode.OK);
await Status(management.PostAsJsonAsync($"{absencesPath}/{absenceId}/decision", new { status = "Closed", reason = "İncelendi" }), HttpStatusCode.OK);
Assert((await Read(management, absencesPath))[0].GetProperty("history").GetArrayLength() == 3, "Devamsızlık geçmişi");
Console.WriteLine("PASS: Danışman → bölüm başkanı → fakülte yönetimi devamsızlık akışı");

var reports = $"/api/reports/work?year=2026&month=11&participationId={first}";
var monthly = (await Read(management, reports))[0];
Assert(monthly.GetProperty("actualMinutes").GetInt32() == 450 && monthly.GetProperty("leaveDays").GetInt32() == 1,
    "Yoklama ve izin rapor toplamı");
var secondMonthly = (await Read(management, $"/api/reports/work?year=2026&month=11&participationId={second}"))[0];
Assert(secondMonthly.GetProperty("actualMinutes").GetInt32() == 210 && secondMonthly.GetProperty("incompleteDays").GetInt32() == 1,
    "Eksik yoklama raporda ayrı gösterilir");
Assert(monthly.GetProperty("nationalId").GetString() == "00000000001", "Yetkili rapor kimlik alanı");
var csv = await Status(management.GetAsync(reports + "&csv=true"), HttpStatusCode.OK);
Assert((await csv.Content.ReadAsStringAsync()).Contains("Gerçekleşen dakika"), "CSV");
var headCsv = await Status(head.GetAsync(reports + "&csv=true"), HttpStatusCode.OK);
Assert(!(await headCsv.Content.ReadAsStringAsync()).Contains("IBAN"), "Bölüm başkanı CSV alan sınırı");
var advisorCsv = await Status(advisor.GetAsync(reports + "&csv=true"), HttpStatusCode.OK);
Assert(advisorCsv.Content.Headers.ContentType?.MediaType == "text/csv", "Danışman CSV indirebiliyor");
var advisorCsvText = await advisorCsv.Content.ReadAsStringAsync();
Assert(advisorCsvText.Contains("Ece Kaya") && !advisorCsvText.Contains("IBAN") &&
    !advisorCsvText.Contains("T.C. kimlik numarası"), "Danışman CSV'inde hassas alanlar yok");
var deniedData = await Status(advisor.GetAsync($"/api/reports/work?year=2026&participationId={third}&csv=true"), HttpStatusCode.OK);
Assert((await deniedData.Content.ReadAsStringAsync()).Trim().Split('\n').Length == 1,
    "Danışman başka danışmanın öğrencisini CSV ile dışarı aktaramıyor");
var facultyWork = await Read(management, "/api/reports/work?year=2026&month=11");
Assert(facultyWork.GetArrayLength() == 2, "Fakülte filtresiz çalışma raporu iki öğrenciyi içeriyor");
var facultyTasks = await Read(management, "/api/reports/tasks?year=2026&month=11");
Assert(facultyTasks.GetArrayLength() == 1, "Fakülte görev bölümü yükleniyor");
var facultyWarnings = await Read(management, "/api/reports/warnings");
Assert(facultyWarnings.EnumerateArray().Any(row => row.GetProperty("id").GetInt32() == second && row.GetProperty("incomplete").GetInt32() == 1),
    "Fakülte devamsızlık uyarıları yükleniyor");
var emptyMonth = await Read(management, "/api/reports/work?year=2025&month=11");
Assert(emptyMonth.GetArrayLength() == 0, "Onaylı gün bulunmayan ay boş sonuç veriyor");
Console.WriteLine("PASS: Aylık rapor, CSV, görevler, uyarılar ve boş ay");

var weekPath = $"/api/students/{second}/plan-weeks/2026-11-30";
var week = await Read(secondStudent, weekPath);
var initialVersions = week.GetProperty("versions");
Assert(initialVersions.EnumerateObject().Count() == 2, "Ortak haftanın iki ayı yükleniyor");
Assert(week.GetProperty("editableDates").GetArrayLength() == 5, "İki aya yayılan haftanın beş çalışma günü");
await Status(secondStudent.PutAsJsonAsync(weekPath, new
{
    versions = initialVersions, days = Array.Empty<object>(), submit = true
}), HttpStatusCode.BadRequest);
var fourDays = new[] { "2026-11-30", "2026-12-01", "2026-12-02", "2026-12-03" }
    .Select(date => new { date, kind = "Afternoon" }).ToArray();
await Status(secondStudent.PutAsJsonAsync(weekPath, new
{
    versions = initialVersions, days = fourDays, submit = false
}), HttpStatusCode.BadRequest);
var weekDays = fourDays.Take(3).ToArray();
await Status(secondStudent.PutAsJsonAsync(weekPath, new
{
    versions = initialVersions, days = weekDays, submit = false
}), HttpStatusCode.OK);
var weeklyDraft = await Read(secondStudent, weekPath);
Assert(weeklyDraft.GetProperty("days").EnumerateArray().All(d => d.GetProperty("decision").GetString() == "Draft"),
    "Taslak günler ayda önceki onaylar olsa da taslak kalır");
Assert((await Read(advisor, weekPath)).GetProperty("days").GetArrayLength() == 0,
    "Danışmanın ekranına gönderilmemiş taslak gelmiyor");
await Status(secondStudent.PutAsJsonAsync(weekPath, new
{
    versions = weeklyDraft.GetProperty("versions"), days = weekDays, submit = true
}), HttpStatusCode.OK);
var reviewWeek = await Read(advisor, weekPath);
var firstWeeklyDay = reviewWeek.GetProperty("days")[0].GetProperty("id").GetInt32();
await Status(advisor.PutAsJsonAsync($"/api/plan-days/{firstWeeklyDay}/decision", new
{
    decision = "Rejected", reason = "Örnek ret", version = reviewWeek.GetProperty("versions").GetProperty("2026-11").GetString()
}), HttpStatusCode.OK);
await Status(advisor.PutAsJsonAsync(weekPath + "/approve", new { versions = reviewWeek.GetProperty("versions") }),
    HttpStatusCode.Conflict);
var afterRejection = await Read(advisor, weekPath);
await Status(secondStudent.PutAsJsonAsync(weekPath + "/approve", new { versions = afterRejection.GetProperty("versions") }),
    HttpStatusCode.Forbidden);
var bulk = await Json(await Status(advisor.PutAsJsonAsync(weekPath + "/approve",
    new { versions = afterRejection.GetProperty("versions") }), HttpStatusCode.OK));
Assert(bulk.GetProperty("approved").GetInt32() == 2, "Haftanın bekleyen iki günü tek işlemle onaylandı");
var approvedWeek = await Read(advisor, weekPath);
Assert(approvedWeek.GetProperty("days")[0].GetProperty("decision").GetString() == "Rejected",
    "Toplu onay ret kararını değiştirmiyor");
var unaffectedWeek = await Read(advisor, $"/api/students/{second}/plan-weeks/2026-11-02");
Assert(unaffectedWeek.GetProperty("days").GetArrayLength() == 2 &&
    unaffectedWeek.GetProperty("days").EnumerateArray().All(d => d.GetProperty("decision").GetString() == "Accepted"),
    "Haftalık işlemler önceki haftanın onaylarına dokunmuyor");
Console.WriteLine("PASS: Ortak hafta, haftalık taslak ve gönderim, toplu onay ve danışman CSV");

using var thirdStudent = await Login("ogrenci3");
var novemberPath = $"/api/students/{third}/plans/2026/11";
var november = await Read(thirdStudent, novemberPath);
var draftNovember = await Json(await Status(
    thirdStudent.PostAsJsonAsync(novemberPath + "/withdraw", november.GetProperty("version").GetString()), HttpStatusCode.OK));
var novemberDays = new[] { "2026-11-03", "2026-11-10", "2026-11-17", "2026-11-24" }
    .Select(date => new { date, kind = "Morning", note = (string?)null }).ToArray();
var submittedNovember = await Json(await Status(thirdStudent.PutAsJsonAsync(novemberPath, new
{
    submit = true,
    version = draftNovember.GetProperty("version").GetString(),
    days = novemberDays
}), HttpStatusCode.OK));

var decemberPath = $"/api/students/{third}/plans/2026/12";
var remainingWeeks = new[] { "2026-12-08", "2026-12-15", "2026-12-22", "2026-12-29" };
var missingWeek = await Json(await Status(thirdStudent.PutAsJsonAsync(decemberPath, new
{
    submit = true,
    days = remainingWeeks.Select(date => new { date, kind = "Morning" }).ToArray()
}), HttpStatusCode.BadRequest));
Assert(missingWeek.GetProperty("message").GetString()!.Contains("30.11.2026–06.12.2026"), "Eksik haftanın tarih aralığı");
var submittedDecember = await Json(await Status(thirdStudent.PutAsJsonAsync(decemberPath, new
{
    submit = true,
    days = remainingWeeks.Prepend("2026-12-02").Select(date => new { date, kind = "Morning" }).ToArray()
}), HttpStatusCode.OK));
var reopenedDecember = await Json(await Status(thirdStudent.PostAsJsonAsync(decemberPath + "/withdraw",
    submittedDecember.GetProperty("version").GetString()), HttpStatusCode.OK));
var reopenedNovember = await Json(await Status(thirdStudent.PostAsJsonAsync(novemberPath + "/withdraw",
    submittedNovember.GetProperty("version").GetString()), HttpStatusCode.OK));
await Status(thirdStudent.PutAsJsonAsync(novemberPath, new
{
    submit = true,
    version = reopenedNovember.GetProperty("version").GetString(),
    days = novemberDays.Append(new { date = "2026-11-30", kind = "Morning", note = (string?)"Öğrencinin ders çakışması açıklaması." }).ToArray()
}), HttpStatusCode.OK);
var decemberVersion = reopenedDecember.GetProperty("version").GetString();
var overLimit = await Json(await Status(thirdStudent.PutAsJsonAsync(decemberPath, new
{
    submit = true,
    version = decemberVersion,
    days = remainingWeeks.Concat(new[] { "2026-12-01", "2026-12-02", "2026-12-03" })
        .Select(date => new { date, kind = "Morning" }).ToArray()
}), HttpStatusCode.BadRequest));
Assert(overLimit.GetProperty("message").GetString()!.Contains("en fazla 3"), "Aya yayılan haftanın üst sınırı");
await Status(thirdStudent.PutAsJsonAsync(decemberPath, new
{
    submit = true,
    version = decemberVersion,
    days = remainingWeeks.Select(date => new { date, kind = "Morning" }).ToArray()
}), HttpStatusCode.OK);
Console.WriteLine("PASS: Ortak haftada Kasım veya Aralık seçilebiliyor, eksik hafta ve üç gün sınırı doğrulandı");

using var thirdAdvisor = await Login("diger.danisman");
var reviewPlan = await Read(thirdAdvisor, novemberPath);
var overlapping = reviewPlan.GetProperty("days").EnumerateArray()
    .Single(row => row.GetProperty("date").GetString() == "2026-11-30");
Assert(overlapping.GetProperty("conflict").GetBoolean(), "Danışman ders çakışmasını görüyor");
var decisionPath = $"/api/plan-days/{overlapping.GetProperty("id").GetInt32()}/decision";
await Status(thirdAdvisor.PutAsJsonAsync(decisionPath,
    new { decision = "Rejected", reason = " ", version = reviewPlan.GetProperty("version").GetString() }),
    HttpStatusCode.BadRequest);
await Status(thirdAdvisor.PutAsJsonAsync(decisionPath,
    new { decision = "Rejected", reason = "Ders saatinde görev planlanmış.", version = reviewPlan.GetProperty("version").GetString() }),
    HttpStatusCode.OK);
var rejected = await Read(thirdAdvisor, novemberPath);
var rejectedDay = rejected.GetProperty("days").EnumerateArray()
    .Single(row => row.GetProperty("date").GetString() == "2026-11-30");
Assert(rejectedDay.GetProperty("reason").GetString() == "Ders saatinde görev planlanmış.", "Ret gerekçesi saklanıyor");
await Status(thirdAdvisor.PutAsJsonAsync(decisionPath,
    new { decision = "Accepted", version = rejected.GetProperty("version").GetString() }), HttpStatusCode.OK);
var accepted = await Read(thirdAdvisor, novemberPath);
Assert(accepted.GetProperty("days").EnumerateArray()
    .Single(row => row.GetProperty("date").GetString() == "2026-11-30").GetProperty("decision").GetString() == "Accepted",
    "Ders çakışması görünen gün gerekçesiz kabul edilebiliyor");
Console.WriteLine("PASS: Gerekçe yalnız ret için gerekiyor ve kabul tek istekle kaydediliyor");


var december = $"/api/students/{first}/plans/2026/12";
await Status(student.PutAsJsonAsync(december, new { submit = true,
    days = new[] { new { date = "2026-12-01", kind = "Morning" } } }), HttpStatusCode.BadRequest);
var plan = await Json(await Status(student.PutAsJsonAsync(december, new { submit = true,
    days = new[] { "2026-12-01", "2026-12-08", "2026-12-15", "2026-12-22", "2026-12-29" }
        .Select(date => new { date, kind = "Morning" }).ToArray(), examDates = new[] { "2026-12-02" } }), HttpStatusCode.OK));
Assert(plan.GetProperty("examDates").GetArrayLength() == 1, "Sınav istisnasının kayıt edilmesi");
await Status(student.PostAsJsonAsync(december + "/withdraw", plan.GetProperty("version").GetString()), HttpStatusCode.OK);
Assert((await Read(student, december + "/history")).GetArrayLength() == 1, "Plan geçmişinin korunması");
await Status(management.PutAsJsonAsync("/api/settings/plan-windows", new
    { year = 2026, month = 12, opens = "2026-12-01", closes = "2026-12-20" }), HttpStatusCode.NotFound);
await Status(management.GetAsync("/api/settings/plan-windows"), HttpStatusCode.NotFound);
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    var faculty = await db.Assignments.Where(x => x.ParticipationId == first && x.End == null)
        .Select(x => x.WorkUnit.FacultyId).SingleAsync();
    var window = await db.Set<PlanWindow>().FindAsync(faculty, 2026, 12);
    if (window is null)
    {
        window = new PlanWindow { FacultyId = faculty, Year = 2026, Month = 12 };
        db.Add(window);
    }
    window.Opens = new DateOnly(2026, 12, 1);
    window.Closes = new DateOnly(2026, 12, 20);
    await db.SaveChangesAsync();
}
await Status(student.PutAsJsonAsync(december, new { submit = false,
    days = new[] { new { date = "2026-12-01", kind = "Morning" } } }), HttpStatusCode.BadRequest);
Console.WriteLine("PASS: Haftalık alt sınır, sınav günü, plan geçmişi ve düzenleme aralığı");

await Status(management.PostAsJsonAsync("/api/administration/departments",
    new { name = "Test Bölümü" }), HttpStatusCode.OK);
var organization = await Read(management, "/api/administration");
var extraDepartment = organization.GetProperty("departments").EnumerateArray()
    .Single(x => x.GetProperty("name").GetString() == "Test Bölümü").GetProperty("id").GetInt32();
await Status(management.PostAsJsonAsync("/api/administration/units",
    new { name = "Test Birimi", departmentId = extraDepartment }), HttpStatusCode.OK);
await Status(management.PostAsJsonAsync("/api/administration/periods",
    new { name = "Yeni test dönemi", start = "2027-10-01", end = "2028-06-30" }), HttpStatusCode.OK);
organization = await Read(management, "/api/administration");
var period = organization.GetProperty("periods").EnumerateArray()
    .Single(x => x.GetProperty("name").GetString() == "Yeni test dönemi").GetProperty("id").GetInt32();
var participation = await Json(await Status(management.PostAsJsonAsync($"/api/students/{first}/participations",
    new { programPeriodId = period, workUnitId = unit }), HttpStatusCode.OK));
Assert((await Read(student, "/api/students")).GetArrayLength() == 2 &&
    participation.GetProperty("id").GetInt32() != first, "Yeni katılım geçmişi korur");
Console.WriteLine("PASS: Kurum kayıtları ve geçmişi koruyan dönem katılımı");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    var actions = new[] { "ProfileUpdate", "LeaveApproved", "AttendanceCheckIn", "AttendanceCheckOut", "TaskEvaluated", "WorkReportExport" };
    var logged = await db.Logs.Where(x => actions.Contains(x.Action) && x.ActorId != "")
        .Select(x => x.Action).Distinct().ToListAsync();
    Assert(actions.All(logged.Contains), "Temel işlemlerin denetim kayıtları");
}
Console.WriteLine("PASS: Denetim kayıtları işlem yapan kullanıcıyla SQL Server'da saklanıyor");

// New feature acceptance tests (run against a disposable test database).
var directory = await Read(management, "/api/administration");
var personnel = directory.GetProperty("staff").EnumerateArray().ToArray();
string StaffId(string email) => personnel.Single(x => x.GetProperty("email").GetString() == email).GetProperty("id").GetString()!;
var originalHead = StaffId("baskan@demo.local");
var teaching = StaffId("danisman@demo.local");
await Status(advisor.PutAsJsonAsync($"/api/administration/departments/{departmentId}/leadership",
    new { headId = originalHead, deputyIds = new[] { teaching } }), HttpStatusCode.Forbidden);
await Status(management.PutAsJsonAsync($"/api/administration/departments/{departmentId}/leadership",
    new { headId = originalHead, deputyIds = new[] { teaching } }), HttpStatusCode.OK);
using var dual = await Login("danisman");
var dualMe = await Read(dual, "/api/me");
Assert(dualMe.GetProperty("roles").EnumerateArray().Any(x => x.GetString() == Roles.Deputy), "Başkan yardımcısı rolü atanır");
await SwitchRole(dual, Roles.Advisor);
await Status(dual.PostAsJsonAsync("/api/auth/switch-role", new { role = Roles.Management }), HttpStatusCode.Forbidden);
await Status(dual.PutAsJsonAsync("/api/advisor/planning-note", new { text = "Planları aylık hazırlayın." }), HttpStatusCode.OK);
var monthView = await Read(student, $"/api/students/{first}/plan-months/2026/11");
Assert(monthView.GetProperty("planningNote").GetProperty("text").GetString() == "Planları aylık hazırlayın.", "Danışmanın notu öğrenciye gösterilir");
await Status(dual.PutAsJsonAsync("/api/advisor/planning-note", new { text = "Haftalık hazırlayabilirsiniz." }), HttpStatusCode.OK);
Assert((await Read(student, $"/api/students/{first}/plan-months/2026/11")).GetProperty("planningNote").GetProperty("text").GetString() == "Haftalık hazırlayabilirsiniz.", "Not güncellenir");
await Status(dual.PutAsJsonAsync("/api/advisor/planning-note", new { text = "" }), HttpStatusCode.OK);
Assert((await Read(student, $"/api/students/{first}/plan-months/2026/11")).GetProperty("planningNote").GetProperty("text").ValueKind == JsonValueKind.Null, "Not kaldırılır");
await SwitchRole(dual, Roles.Deputy);
Assert((await Read(dual, "/api/me")).GetProperty("activeRole").GetString() == Roles.Deputy, "Aktif rol değişir");
await Status(dual.GetAsync("/api/advisor/planning-note"), HttpStatusCode.Forbidden);
await Status(dual.GetAsync("/api/administration"), HttpStatusCode.Forbidden);
await Status(dual.GetAsync($"/api/students/{third}"), HttpStatusCode.Forbidden);
await SwitchRole(dual, Roles.Advisor);
await Status(dual.GetAsync("/api/advisor/planning-note"), HttpStatusCode.OK);
await Status(management.PutAsJsonAsync($"/api/administration/departments/{departmentId}/leadership",
    new { headId = originalHead, deputyIds = Array.Empty<string>() }), HttpStatusCode.OK);
await Status(dual.PostAsJsonAsync("/api/auth/switch-role", new { role = Roles.Deputy }), HttpStatusCode.Forbidden);
Console.WriteLine("PASS: Çoklu rol, aktif rol, bölüm kapsamı, rol iptali ve danışman notu");

var createdStudent = await Json(await Status(management.PostAsJsonAsync("/api/students", new {
    profile = new { fullName = "Geçici Parola Testi", email = "temporary.test@demo.local", phone = "05000000000",
        nationalId = "00000000999", iban = "TR000000000000000000000000" },
    studentNumber = "202699999", departmentId, registrationYear = 2026, programPeriodId = period
}), HttpStatusCode.OK));
var newId = createdStudent.GetProperty("id").GetInt32();
var temporary = createdStudent.GetProperty("temporaryPassword").GetString()!;
using var firstLogin = app.CreateClient();
async Task Authenticate(HttpClient client, string pwd)
{
    var response = await Json(await Status(client.PostAsJsonAsync("/api/auth/login", new { email = "temporary.test@demo.local", password = pwd }), HttpStatusCode.OK));
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", response.GetProperty("accessToken").GetString());
}
await Authenticate(firstLogin, temporary);
Assert((await Read(firstLogin, "/api/me")).GetProperty("mustChangePassword").GetBoolean(), "İlk girişte parola değişikliği zorunlu");
await Status(firstLogin.GetAsync("/api/students"), HttpStatusCode.Forbidden);
using var secondLogin = app.CreateClient();
await Status(secondLogin.PostAsJsonAsync("/api/auth/login", new { email = "temporary.test@demo.local", password = temporary }), HttpStatusCode.Unauthorized);
var newPassword = AccountSecurity.NewTemporaryPassword();
var changed = await Json(await Status(firstLogin.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = temporary, newPassword }), HttpStatusCode.OK));
await Status(firstLogin.GetAsync("/api/me"), HttpStatusCode.Unauthorized);
firstLogin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", changed.GetProperty("accessToken").GetString());
Assert(!(await Read(firstLogin, "/api/me")).GetProperty("mustChangePassword").GetBoolean(), "Parola değişince normal erişim");
await Authenticate(secondLogin, newPassword);
await Status(advisor.PostAsync($"/api/students/{newId}/reset-password", null), HttpStatusCode.Forbidden);
var reset = await Json(await Status(management.PostAsync($"/api/students/{newId}/reset-password", null), HttpStatusCode.OK));
await Status(firstLogin.GetAsync("/api/me"), HttpStatusCode.Unauthorized);
await Authenticate(secondLogin, reset.GetProperty("temporaryPassword").GetString()!);
Assert((await Read(secondLogin, "/api/me")).GetProperty("mustChangePassword").GetBoolean(), "Sıfırlamada zorunlu değişim yeniden başlar");
Console.WriteLine("PASS: Geçici parola, tek kullanım, erişim engeli, şifre değiştirme ve yetkili sıfırlama");

async Task SwitchRole(HttpClient client, string role)
{
    var response = await Json(await Status(client.PostAsJsonAsync("/api/auth/switch-role", new { role }), HttpStatusCode.OK));
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", response.GetProperty("accessToken").GetString());
}


int FindStudent(string number) => students.EnumerateArray()
    .Single(row => row.GetProperty("studentNumber").GetString() == number).GetProperty("id").GetInt32();

async Task<HttpClient> Login(string name)
{
    var client = app.CreateClient();
    var response = await Status(client.PostAsJsonAsync("/api/auth/login", new { email = name + "@demo.local", password }), HttpStatusCode.OK);
    var auth = await Json(response);
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.GetProperty("accessToken").GetString());
    return client;
}

async Task ApproveDay(int id, string date)
{
    var plan = await Read(advisor, $"/api/students/{id}/plans/2026/11");
    var day = plan.GetProperty("days").EnumerateArray().Single(row => row.GetProperty("date").GetString() == date);
    await Status(advisor.PutAsJsonAsync($"/api/plan-days/{day.GetProperty("id").GetInt32()}/decision",
        new { decision = "Accepted", version = plan.GetProperty("version").GetString() }), HttpStatusCode.OK);
}

static async Task<JsonElement> Read(HttpClient client, string path) =>
    await Json(await Status(client.GetAsync(path), HttpStatusCode.OK));

static async Task<JsonElement> Json(HttpResponseMessage response) =>
    await response.Content.ReadFromJsonAsync<JsonElement>();

static async Task<HttpResponseMessage> Status(Task<HttpResponseMessage> request, HttpStatusCode expected)
{
    var response = await request;
    if (response.StatusCode != expected)
        throw new InvalidOperationException($"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}: " +
            $"beklenen {(int)expected}, alınan {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    return response;
}

static void Assert(bool ok, string step)
{
    if (!ok) throw new InvalidOperationException(step);
}

static DateTimeOffset Istanbul(int year, int month, int day, int hour, int minute, int second) =>
    new(year, month, day, hour, minute, second, TimeSpan.FromHours(3));

sealed class TestTime : TimeProvider
{
    public DateTimeOffset Current { get; set; }
    public override DateTimeOffset GetUtcNow() => Current.ToUniversalTime();
}

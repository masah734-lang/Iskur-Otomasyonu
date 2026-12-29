using Microsoft.EntityFrameworkCore;
using Iskur.Api;
using static Iskur.Api.PlanningRules;
var passed=0;
void Check(string name,bool value){if(!value)throw new Exception("FAIL: "+name);passed++;Console.WriteLine("PASS: "+name);}
Check("Tam gün molayı dışarıda tutar",PlanningRules.Windows("Full").Sum(w=>w.end-w.start)==450);
Check("Sabah dört saat",PlanningRules.Windows("Morning").Sum(w=>w.end-w.start)==240);
Check("Öğleden sonra üç buçuk saat",PlanningRules.Windows("Afternoon").Sum(w=>w.end-w.start)==210);
Check("Mola içindeki ders çakışmaz",!Conflicts(720,810,"Full"));
Check("Bitişik ders çakışmaz",!Conflicts(660,720,"Afternoon"));
Check("Öğleden sonra ders çakışır",Conflicts(840,960,"Afternoon"));
Check("Tam gün sabah dersi çakışır",Conflicts(540,600,"Full"));
Check("Pazar önceki pazartesiye aittir",WeekStart(new(2026,11,1))==new DateOnly(2026,10,26));
Check("Yeni haftanın pazartesisi",WeekStart(new(2026,11,2))==new DateOnly(2026,11,2));
Check("Aylar arasında dördüncü gün engellenir",ExceedsWeeklyLimit([new(2026,4,27),new(2026,4,28),new(2026,4,29),new(2026,5,1)]));
Check("Farklı haftalarda üçer gün serbest",!ExceedsWeeklyLimit([new(2026,11,2),new(2026,11,3),new(2026,11,4),new(2026,11,9),new(2026,11,10),new(2026,11,11)]));
Check("Aynı tarih üst sınırda iki kere sayılmaz",!ExceedsWeeklyLimit([new(2026,11,2),new(2026,11,2),new(2026,11,3),new(2026,11,4)]));
try{PlanningRules.Windows("Invalid");throw new Exception("Geçersiz tür kabul edildi");}catch(ArgumentException){passed++;Console.WriteLine("PASS: Geçersiz çalışma türü reddedilir");}
Check("Çoklu rol varsayılanı tek bölüm başkanıdır",AccountSecurity.DefaultRole([Roles.Advisor,Roles.Head])==Roles.Head);
Check("Başkan yardımcısı ayrı rol olarak tanınır",AccountSecurity.DefaultRole([Roles.Advisor,Roles.Deputy])==Roles.Deputy);
Check("Atanmayan rol seçilmez",AccountSecurity.DefaultRole(["Unknown"])==null);
var temporaryPasswords=Enumerable.Range(0,100).Select(_=>AccountSecurity.NewTemporaryPassword()).ToArray();
Check("Geçici parolalar benzersiz ve güçlü",temporaryPasswords.Distinct().Count()==100&&temporaryPasswords.All(p=>p.Length>=10&&p.Any(char.IsUpper)&&p.Any(char.IsLower)&&p.Any(char.IsDigit)&&p.Any(c=>!char.IsLetterOrDigit(c))));
var date = new DateOnly(2026, 11, 4);
DateTimeOffset At(int h, int m, int sec = 0) => new(2026, 11, 4, h, m, sec, TimeSpan.FromHours(3));
Check("Sabah giriş penceresi", FinalRules.ActiveQrWindow(At(8, 0), date) == new QrWindow(WorkSlot.Morning, PunchPhase.Entry));
Check("Sabah çıkış penceresi", FinalRules.ActiveQrWindow(At(12, 0), date) == new QrWindow(WorkSlot.Morning, PunchPhase.Exit));
Check("Öğleden sonra giriş penceresi", FinalRules.ActiveQrWindow(At(13, 30), date) == new QrWindow(WorkSlot.Afternoon, PunchPhase.Entry));
Check("Akşam çıkış penceresi", FinalRules.ActiveQrWindow(At(17, 0), date) == new QrWindow(WorkSlot.Afternoon, PunchPhase.Exit));
Check("Pencere sonu dahil değildir", new[] { At(8, 20), At(12, 20), At(13, 50), At(17, 20) }.All(value => FinalRules.ActiveQrWindow(value, date) is null));
Check("Tam gün öğle arası okutma kabul edilmez",
    !FinalRules.MatchesPlan("Full", new QrWindow(WorkSlot.Morning, PunchPhase.Exit)) &&
    !FinalRules.MatchesPlan("Full", new QrWindow(WorkSlot.Afternoon, PunchPhase.Entry)));
Check("Tam gün sabah giriş ve akşam çıkışı kullanır",
    FinalRules.MatchesPlan("Full", new QrWindow(WorkSlot.Morning, PunchPhase.Entry)) &&
    FinalRules.MatchesPlan("Full", new QrWindow(WorkSlot.Afternoon, PunchPhase.Exit)));
Check("Yarım gün doğru iki pencereyi kullanır", new[] { WorkSlot.Morning, WorkSlot.Afternoon }.All(slot =>
    Enum.GetValues<PunchPhase>().All(phase => FinalRules.MatchesPlan(slot.ToString(), new QrWindow(slot, phase)) &&
        !FinalRules.MatchesPlan(slot == WorkSlot.Morning ? "Afternoon" : "Morning", new QrWindow(slot, phase)))));
var entryOnly = new DailyAttendance { CheckInAt = At(8, 1) };
var exitOnly = new DailyAttendance { CheckOutAt = At(17, 1) };
Check("Yalnız giriş çıkışa kadar bekler", FinalRules.StatusAt(null, entryOnly, At(16, 0), date, "Full") == CheckInStatus.CheckedIn);
Check("Çıkış yapılmazsa eksik", FinalRules.StatusAt(null, entryOnly, At(17, 20), date, "Full") == CheckInStatus.Incomplete);
Check("Yalnız çıkış eksik", FinalRules.StatusAt(null, exitOnly, At(17, 3), date, "Full") == CheckInStatus.Incomplete);
Check("İki okutma tamamlanmış", FinalRules.StatusAt(null, new DailyAttendance { CheckInAt = At(8, 1), CheckOutAt = At(17, 1) }, At(17, 3), date, "Full") == CheckInStatus.Present);
Check("Hiç okutma yok ve çıkış penceresi kapalı", FinalRules.StatusAt(null, null, At(17, 20), date, "Full") == CheckInStatus.Absent);
Check("İzinli kayıt korunur", FinalRules.StatusAt(new SlotAttendance { Status = CheckInStatus.OnLeave }, null, At(17, 20), date, "Full") == CheckInStatus.OnLeave);
Check("Eski yoklama kaydı korunur", FinalRules.StatusAt(new SlotAttendance { Status = CheckInStatus.Present }, null, At(17, 20), date, "Full") == CheckInStatus.Present);
using(var db=new AppDb(new DbContextOptionsBuilder<AppDb>().UseSqlServer("Server=localhost;Database=IskurModelValidation;Integrated Security=True;TrustServerCertificate=True").Options))
{
 Check("Migration modelle uyumlu",!db.Database.HasPendingModelChanges());
 Check("Final migration kayıtlı",db.Database.GetMigrations().Any(m=>m.EndsWith("_AccountAndLeadership")));
 Check("Giriş çıkış migration kayıtlı",db.Database.GetMigrations().Any(m=>m.EndsWith("_DailyEntryExit")));
}
Console.WriteLine($"{passed} test başarılı.");

# Final geliştirmeleri

## Çoklu rol ve bölüm yönetimi
Mevcut ASP.NET Core Identity kullanıcı ve rol tabloları (AspNetUsers, AspNetRoles, AspNetUserRoles) korunur. Yeni DepartmentDeputyHead rolü migration ile eklenir. Bölüm başkanı ve yardımcısı kendi çalışma bölümlerini yönetir; danışman kendi atandığı öğrencileri görür. Fakülte yönetimi Kurum Yönetimi ekranında tek başkan ve birden çok yardımcı seçebilir. Yönetim görevinden ayrılan akademik personelin Advisor rolü korunur. Bir hesabın bölümü mevcut DepartmentId alanıyla sınırlıdır.
Her girişte tek aktif rol içeren bearer token düzenlenir. Kullanıcı yalnız atanmış roller arasında geçiş yapabilir. API ayrıca her istekte rol üyeliğini ve güvenlik damgasını denetler; kaldırılan rol eski token ile kullanılamaz. Aktif rol oturuma özgüdür, roller birleştirilmez.

## Öğrenci kaydı, ilk giriş ve parola
Fakülte yönetimi mevcut Öğrenci Ekle formundan hesap, profil ve program katılımı oluşturur. Sistem kriptografik rastgele geçici parola üretir; parola sadece işlem yanıtında gösterilir ve hash olarak saklanır. Geçici parola 24 saat geçerlidir, ilk başarılı girişte tüketilir. Kullanıcı parola değiştirmeden diğer API işlemlerini yapamaz. Oturum kapanırsa fakülte yönetimi yeni geçici parola oluşturabilir. Profilim üzerinden normal parola değişimi de öğrencilerin kullanımına açıktır. Kurum e-posta/SMS altyapısı olmadığı için geçici parola yetkili tarafından güvenli biçimde iletilir; e-posta otomatik gönderilmez.

## Danışman planlama notu
Danışman çalışma planı ekranından 1000 karaktere kadar genel planlama talimatı kaydeder. Not, güncel danışman atamasına göre tüm kendi öğrencilerinin aylık takviminin üstünde görünür. Boş kaydetmek notu kaldırır ve varsayılan bilgi mesajı gösterilir. Haftalık planlama ve mevcut onay mekanizması değiştirilmez. Kullanıcı başına tek güncel not saklanır.

## Veritabanı
AccountAndLeadership migration:
- AspNetRoles: DepartmentDeputyHead rolü.
- AspNetUsers: MustChangePassword (bit, mevcut hesaplar için false), TemporaryPasswordConsumed (bit), TemporaryPasswordExpiresAt (datetimeoffset, nullable), PlanningNote (nvarchar(1000), nullable), PlanningNoteUpdatedAt (datetimeoffset, nullable).
- Yeni tablo gerekmez. Var olan hesaplar, planlar ve diğer kayıtlar silinmez.

## Yeni API uçları
| Yöntem | Yol | Yetki |
|---|---|---|
| POST | /api/auth/switch-role | Atanmış rol |
| POST | /api/auth/change-password | Oturum sahibi |
| PUT | /api/administration/departments/{id}/leadership | Fakülte yönetimi |
| POST | /api/students/{id}/reset-password | Fakülte yönetimi, kendi fakültesi |
| GET, PUT | /api/advisor/planning-note | Aktif danışman rolü |
| GET | /api/students/{id}/plan-months/{year}/{month} | Mevcut kapsam, planningNote alanı |
| POST | /api/students | Fakülte yönetimi, otomatik geçici parola yanıtı |
| GET | /api/me | Roller, aktif rol, zorunlu parola değiştirme bilgisi |

## Doğrulama
Backend ve frontend derleme, 19 backend kural/model testi ve 16 frontend takvim/gezinme testi geliştirme ortamında çalıştırıldı. SQL Server entegrasyon senaryoları için ayrı test veritabanı gerekir.
Önce gerçek veritabanının yedeğini alın. Backend-Baslat.bat mevcut altyapıdaki migration yükseltmesini çalıştırır. Testleri ayrı ve taze SQL Server veritabanında çalıştırın:
- node --test tests/*.test.mjs
- npm --prefix frontend ci
- npm --prefix frontend run build
- dotnet build IskurOtomasyonu.sln
- dotnet run --project tests/Iskur.FinalTests

Entegrasyon testi rol atama/geçiş, rol iptali, fakülte/bölüm kapsamı, not ekleme/değiştirme/silme, tek kullanımlık parola, parola değiştirme öncesi erişim engeli ve sıfırlama senaryolarını içerir. Bu testler çalıştırılmadan SQL Server doğrulamasının tamamlandığı kabul edilmemelidir.

Bağımlılık güvenlik denetiminde Identity 10.0.14 için uyarılar görüldüğünden ASP.NET Core/EF Core 10.0.x paketleri aynı ana sürümdeki 10.0.16 yama sürümüne güncellendi.


## Günlük giriş ve çıkış (son güncelleme)

Her plan günü için en fazla bir giriş ve bir çıkış kaydedilir. Tam gün 08.00–08.20 ve 17.00–17.20; sabah yarım gün 08.00–08.20 ve 12.00–12.20; öğleden sonra yarım gün 13.30–13.50 ve 17.00–17.20. QR v2 fazı belirler; süre bitimi, mükerrer kayıt, çalışma planı, rol, birim, atama ve izin sunucuda doğrulanır. İki kayıt doğrulandığında planlı süre gerçekleşen süreye eklenir. Giriş tek başına çıkışı bekler, çıkış süresi dolduğunda tek okutma eksik; hiç okutma yoksa devamsızdır. Eksik yoklama rapor ve uyarılarda ayrı gösterilir. Kurum kararı yokken otomatik kesin devamsızlık sayısına eklenmez.

`DailyEntryExit` migration, `DailyAttendance` tablosuna PlanDayId (PK/FK), AssignmentId (FK), CheckInAt, CheckOutAt alanlarını ekler. Eski SlotAttendance kayıtları (önceki tek okutma, izin, manuel düzeltme) korunur ve yapay çıkış saati üretilmez. Düzeltme tamamlanmış süre penceresinden sonra gerekçeyle yapılabilir. Canlı gösterim ve SQL Server entegrasyon testi hedef ortamda yapılmalıdır.

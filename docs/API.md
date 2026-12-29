# API

Temel URL `http://127.0.0.1:5225/api`. `POST /auth/login` isteği e-posta ve parola alır. Dönen `accessToken` değeri `Authorization: Bearer <token>` üstbilgisi ile gönderilir.

| İşlem | Yöntem ve yol |
|---|---|
| Oturum ve seçim verileri | `GET /me`, `GET /lookups` |
| Öğrenci listesi ve kaydı | `GET /students`, `POST /students` |
| Profil ve birim ataması | `GET/PUT /students/{id}`, `PUT /students/{id}/assignment` |
| Yeni dönem katılımı | `POST /students/{id}/participations` |
| Ders programı ve tatil | `GET/PUT /students/{id}/courses`, `GET/PUT /holidays` |
| Aylık plan | `GET/PUT /students/{id}/plans/{year}/{month}` |
| Haftalık plan, taslak ve gönderim | `GET/PUT /students/{id}/plan-weeks/{weekStart}`. `weekStart` pazartesi tarihi (YYYY-AA-GG). |
| Haftayı geri çekme | `POST /students/{id}/plan-weeks/{weekStart}/withdraw` |
| Bekleyen günleri toplu onay | `PUT /students/{id}/plan-weeks/{weekStart}/approve`. Danışman ve fakülte yönetimi. |
| Plan geri çekme ve geçmiş | `POST .../withdraw`, `GET .../history` |
| Gün kararı | `PUT /plan-days/{dayId}/decision`. Ret kararında gerekçe zorunludur. |
| İzin talebi ve bakiye | `GET/POST /students/{id}/leaves` |
| İzin kararı ve belge | `POST /students/{id}/leaves/{requestId}/decision`, `GET .../attachment` |
| QR üretimi | `GET /attendance/qr?unitId={id}` (yanıtta Entry/Exit fazı) |
| Yoklama | `GET /students/{id}/attendance?year={y}&month={m}`, `POST .../scan` (giriş/çıkış), `PUT .../{dayId}` (gerekçeli düzeltme) |
| Görev ve not | `GET/POST /students/{id}/tasks`, `POST .../{taskId}/evaluation` |
| Devamsızlık bildirimi | `GET/POST /students/{id}/absence-reports`, `POST .../{reportId}/decision` |
| Döküm ve CSV | `GET /reports/work?year={y}&month={m}&csv={bool}`. CSV, danışman erişim kapsamını ve diğer mevcut rol kapsamlarını uygular. |
| Görev dökümü | `GET /reports/tasks?year={y}&month={m}&completed={bool}` |
| Eşik uyarısı | `GET /reports/warnings` |
| Kurum kayıtları | `GET /administration`, `POST /administration/{staff/departments/units/periods}` |

Plan günleri `Full`, `Morning`, `Afternoon` değerlerini kullanır. Plan güncellemesinde son okunan `version` gönderilir. `examDates` isteğe bağlı tarih dizisidir. İzin başvurusu alanları `start`, `end`, `type`, `reason` ve isteğe bağlı `file` olan multipart formu kullanır. Tarihler ISO `yyyy-MM-dd` biçimindedir.


### Günlük QR giriş / çıkış

- Türkiye saati: sabah planı 08.00–08.20 giriş, 12.00–12.20 çıkış; öğleden sonra planı 13.30–13.50 giriş, 17.00–17.20 çıkış; tam gün 08.00–08.20 giriş, 17.00–17.20 çıkış. Bitiş saati dahil değildir. 30 saniyelik QR v2 belirteci faz, tarih, birim, oturum ve süre içerir.
- `POST /students/{id}/attendance/scan` JSON olarak `{ "token": "..." }` kabul eder; dönen `phase`, `status`, `checkInAt`, `checkOutAt` alanları kaydın sonucunu verir. Eski `/check-in` yolu da aynı yeni işlemi çağırır.
- GET yoklama yanıtında her oturum için günlük iki zaman ve durum gösterilir. `CheckedIn` çıkışı bekleyen kayıt, `Incomplete` yalnız çıkış veya süresi geçen yalnız giriş, `Present` iki okutma ile tamamlanan kayıt, `Absent` çıkış penceresi kapandıktan sonra hiçbir okutma yok, `Pending` henüz bekleyen ve `OnLeave` onaylı izin anlamındadır. Yetkili gerekçeli düzeltmeler ve eski tek okutmalı kayıtlar ayrı kaynak bilgisi taşır.
- `reports/work` filtreleri `CheckedIn`, `Incomplete` değerlerini de kabul eder; `incompleteDays` CSV ve JSON dökümünde ayrı gösterilir. `reports/warnings` eksik yoklaması olan öğrencileri ayrıca gösterir; bunlar kendiliğinden kesin devamsızlığa dönüştürülmez.

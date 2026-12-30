# QR arayüz testi (yalnız test dalı)

Bu dal üretime alınmaz. Sistem saatine dokunmadan yerel bir metin dosyası üzerinden
simüle edilmiş Türkiye saatiyle aynı QR kurallarını uygular. Saat iki değişiklik
arasında normal ilerler, QR süresi 30 saniye olarak korunur.

## Windows CMD / test kurulumu

Backend'i durdurun. Depo kökünde yeni bir CMD açın.

```cmd
set "ASPNETCORE_ENVIRONMENT=Development"
set "TEST_DB=IskurQrUi_%RANDOM%%RANDOM%"
set "ConnectionStrings__Default=Server=.\SQLEXPRESS;Database=%TEST_DB%;Trusted_Connection=True;TrustServerCertificate=True;"
set "ISKUR_DEMO_PASSWORD=IskurTest2026#"
set "ISKUR_QR_TEST_CLOCK=%TEMP%\IskurQrClock.txt"
> "%ISKUR_QR_TEST_CLOCK%" echo 2026-11-04 08:05
dotnet run --project backend/Iskur.Api -- --init-db
dotnet run --project backend/Iskur.Api --urls http://127.0.0.1:5225
```

Yeni test veritabanında 4 Kasım 2026 için üç onaylı çalışma planı ve ortak
Bilgisayar Laboratuvarı ataması bulunur:
- `ogrenci1@demo.local`: sabah, 240 dakika.
- `ogrenci2@demo.local`: öğleden sonra, 210 dakika.
- `ogrenci3@demo.local`: tam gün, 450 dakika.

Danışman: `danisman@demo.local`. Tüm hesaplar yukarıdaki demo parolasını kullanır.
Frontend'i ayrı CMD'de `npm --prefix frontend run dev` ile çalıştırın.
Danışmanı normal tarayıcı penceresinde, öğrenciyi gizli veya ayrı tarayıcı
penceresinde açın. Önce danışmanın **Yoklama karekodu** sayfasında QR'ı gösterin;
QR görselini sağ tıklayıp kaydedin veya cihaz kamerasıyla okutun. Öğrencide
**Yoklamam → Karekod görseli → Yoklama ver**. Görseli geçerlilik süresi içinde
kullanın; süresi dolarsa yeni kod alın. Alternatif olarak yalnız test modunda
danışmanın **Test QR içeriğini kopyala** düğmesine basıp öğrenci ekranındaki
**Karekod içeriği** alanına yapıştırın ve hemen **Yoklama ver** düğmesine basın.
Bu yöntem QR süresini değiştirmez. Kasım 2026 kayıtlarını inceleyin.

## Saati değiştir

Ayrı CMD'de **backend'i durdurmadan**:
```cmd
> "%TEMP%\IskurQrClock.txt" echo 2026-11-04 12:05
> "%TEMP%\IskurQrClock.txt" echo 2026-11-04 13:35
> "%TEMP%\IskurQrClock.txt" echo 2026-11-04 17:05
```

Her satırı yalnız ilgili testten önce çalıştırın; danışmanda QR'ı kapatıp tekrar gösterin.

| Saat | Öğrenci 1 | Öğrenci 2 | Öğrenci 3 |
|---|---|---|---|
| 08:05 | Giriş | Reddedilir | Giriş |
| 12:05 | Çıkış / 240 dk | Reddedilir | Reddedilir |
| 13:35 | Reddedilir | Giriş | Reddedilir |
| 17:05 | Reddedilir | Çıkış / 210 dk | Çıkış / 450 dk |

Mükerrer okutmayı aynı fazda, süresi dolmamış QR ile deneyin. Eksik yoklamayı
test etmek için ayrı, yeni bir test veritabanında yalnız giriş okutun ya da yalnız
çıkış okutun; çıkış penceresi sona erdikten sonra 17:25 olarak saat değiştirin.

Bitince backend ve frontend'i durdurun, normal dalınıza dönün ve yeni CMD açın
(normal veritabanı bağlantısıyla çalıştırın). Bu test dalındaki saat mekanizmasını
ana dala birleştirmeyin.

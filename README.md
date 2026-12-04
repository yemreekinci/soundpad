<p align="center">
  <img src="Assets/logo.png" alt="Soundpad Logo" width="110" />
</p>

<h1 align="center">Soundpad</h1>

Discord'da arkadaşlarına ses efekti veya replik göndermek için tasarlanmış, düşük RAM tüketimli (~30–45 MB), native Windows (.NET 10 WPF + NAudio) soundpad uygulaması.

## Özellikler
- **Çift Ses Çıkışı (WASAPI):** Ses efektlerini aynı anda hem Discord / sanal ses çıkışına hem kendi kulaklığına (Monitor) gönderir.
- **Dahili Mikrofon Mikseri:** Gerçek mikrofonunu + ses efektlerini birleştirip sanal ses kablosuna aktarır (kendi kulaklığına mikrofon yankısı vermez).
- **Oyun İçi Global Kısayollar:** Pencere arka planda veya sistem tepsisinde olsa bile Numpad / klavye kombinasyonlarıyla anında ses çalar ve durdurur.
- **Sürükle & Bırak + Klasör İçe Aktarma:** `.mp3`, `.wav`, `.ogg`, `.flac`, `.m4a`, `.aac`, `.wma`, `.aiff` dosyalarını veya klasörlerini doğrudan pencereye bırakabilirsin.
- **Düşük RAM:** Ses dosyaları RAM'de tutulmaz; çalındığı anda diskten okunup bitince bellekten temizlenir.
- **Sistem Tepsisi (System Tray):** Pencereyi kapattığında arka planda sessizce çalışmaya devam eder.

## Çalıştırma & Derleme
```powershell
cd C:\Emre\soundpad
dotnet run -c Release
```

Tek `.exe` olarak yayınlamak için:
```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\publish
```

## Discord Kurulumu (VB-Cable)
1. Ücretsiz [VB-Audio Virtual Cable](https://vb-audio.com/Cable/) sürücüsünü kur.
2. Soundpad içinde:
   - **Discord / Sanal Çıkış:** `CABLE Input (VB-Audio Virtual Cable)` seç.
   - **Kulaklık (Kendin Duy):** Kendi kulaklığını seç.
   - **Mikrofonu Discord'a Karıştır:** İşaretle ve gerçek mikrofonunu seç.
3. Discord → **Ayarlar → Ses ve Görüntü → Giriş Cihazı** olarak `CABLE Output (VB-Audio Virtual Cable)` seç.
4. Ses efektlerinin kesilmemesi için Discord'da **Gürültü Azaltma (Krisp)** ayarını kapatman veya "Standart" yapman önerilir.

using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace Soundpad.Services;

/// <summary>
/// Zero-dependency live localization manager (English default + Turkish).
/// Bind in XAML with: {Binding [Key], Source={x:Static services:Loc.Instance}}
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    private string _language = "en";

    public string Language
    {
        get => _language;
        set
        {
            var normalized = string.Equals(value, "tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";
            if (_language != normalized)
            {
                _language = normalized;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
                LanguageChanged?.Invoke();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? LanguageChanged;

    public string this[string key] => Get(key);

    public string Get(string key)
    {
        var table = _language == "tr" ? Tr : En;
        if (table.TryGetValue(key, out var val)) return val;
        if (En.TryGetValue(key, out var fallback)) return fallback;
        return key;
    }

    public string Format(string key, params object[] args)
        => string.Format(Get(key), args);

    private static readonly Dictionary<string, string> En = new()
    {
        ["AppSubtitle"] = "Lightweight Discord Soundboard & Clip Player",
        ["AddSounds"] = "+ Add Sounds",
        ["StopAll"] = "■ Stop All",
        ["SetupGuide"] = "? Discord Setup",

        ["DiscordOutputLabel"] = "Discord / Virtual Output:",
        ["MonitorOutputLabel"] = "Headphones (Monitor):",
        ["MicPassthroughLabel"] = "Mix Mic to Discord:",
        ["MicPassthroughTooltip"] = "Mixes your real microphone with sound effects and sends both to the virtual cable (recommended for VB-Cable)",
        ["MicLevelLabel"] = "Mic Level:",
        ["OverlapLabel"] = "Overlap sounds",
        ["MinimizeToTrayLabel"] = "Minimize to tray",
        ["RefreshDevices"] = "↻ Refresh Devices",

        ["SearchPlaceholder"] = "Search sounds or hotkeys...",
        ["AllCategories"] = "All",
        ["DefaultCategory"] = "General",
        ["CountSingle"] = "{0} sounds",
        ["CountFiltered"] = "{0} / {1} sounds",

        ["EmptyTitle"] = "Drag & drop audio files or folders here",
        ["EmptySubtitle"] = "Supports MP3, WAV, OGG, FLAC, M4A — or click '+ Add Sounds' above",

        ["HotkeyNone"] = "No Hotkey",
        ["HotkeyTooltip"] = "Click to assign or change a global hotkey",
        ["ItemVolumeTooltip"] = "Per-sound volume (0% – 200%)",
        ["EditTooltip"] = "Edit name and category",
        ["DeleteTooltip"] = "Remove from list",

        ["StopHotkeyFormat"] = "Stop Hotkey: {0}",
        ["StopHotkeyTooltip"] = "Change the global Stop All hotkey",
        ["Ready"] = "Ready",
        ["ReadyCount"] = "Ready — {0} sounds loaded.",
        ["ReadyNoOutput"] = "Ready — Select a 'Discord / Virtual Output' to send audio to Discord (? Discord Setup).",
        ["DeviceNone"] = "— Off / None —",
        ["DeviceDefaultSuffix"] = "(Default)",

        ["TrayShow"] = "Show",
        ["TrayStopAll"] = "Stop All Sounds",
        ["TrayExit"] = "Exit",
        ["TrayBalloonTitle"] = "Soundpad is running in the background",
        ["TrayBalloonText"] = "Global hotkeys stay active. Right-click the tray icon to exit.",

        ["FileDialogTitle"] = "Select Audio Clips",
        ["FileDialogFilter"] = "Audio Files|*.mp3;*.wav;*.ogg;*.flac;*.m4a;*.aac;*.wma;*.aiff|All Files|*.*",
        ["AddedSounds"] = "Added {0} new sound(s).",
        ["HotkeyUpdated"] = "Updated hotkey for {0}: {1}",
        ["HotkeyConflictWarning"] = "Warning: {0} hotkey(s) could not be registered (already used by another app).",
        ["DeletedSound"] = "Removed: {0}",
        ["DevicesRefreshed"] = "Audio devices refreshed.",

        ["StatusFileNotFound"] = "File not found: {0}",
        ["StatusNoOutputDevice"] = "Select at least one output device to play audio.",
        ["StatusPlaying"] = "Playing: {0}",
        ["StatusPlayError"] = "Could not play ({0}): {1}",
        ["StatusStoppedAll"] = "All sounds stopped.",
        ["StatusDeviceInactive"] = "{0} is not active.",
        ["StatusDeviceStartFailed"] = "Failed to start {0}: {1}",
        ["StatusMicInactive"] = "Selected microphone is not active.",
        ["StatusMicActive"] = "Mic mixer active ({0} → Discord).",
        ["StatusMicStopped"] = "Microphone stream stopped: {0}",
        ["StatusMicFailed"] = "Failed to start microphone: {0}",
        ["LabelVirtualOut"] = "Discord / Virtual Output",
        ["LabelMonitorOut"] = "Headphones (Monitor)",

        // Dialogs
        ["HotkeyDialogTitle"] = "Assign Hotkey — {0}",
        ["StopHotkeyDialogTitle"] = "Stop All Hotkey",
        ["HotkeyPrompt"] = "Press any key combination (e.g. Num1, F8, Ctrl+Alt+1):",
        ["HotkeyWait"] = "Unassigned (Press a key...)",
        ["Clear"] = "Clear",
        ["Cancel"] = "Cancel",
        ["Save"] = "Save",

        ["RenameDialogTitle"] = "Edit Sound",
        ["SoundNameLabel"] = "Sound Name",
        ["CategoryLabel"] = "Category (e.g. Quotes, Memes, SFX)",

        ["GuideWindowTitle"] = "Discord Audio Setup Guide",
        ["GuideHeading"] = "Sending Sound Effects to Friends on Discord",
        ["GuideStep1Title"] = "1. Virtual Audio Cable (Cleanest Method: VB-Cable)",
        ["GuideStep1Body"] = "• Install the free VB-Audio Virtual Cable driver (vb-audio.com/Cable).\n• In Soundpad, set Discord / Virtual Output to CABLE Input (VB-Audio Virtual Cable).\n• Check Mix Mic to Discord and select your real microphone so both your voice and sound clips merge cleanly.\n• Enable Headphones (Monitor) and choose your headset so you hear your clips without mic echo.",
        ["GuideStep2Title"] = "2. Discord Settings",
        ["GuideStep2Body"] = "• Open Discord → Settings → Voice & Video → Input Device and select CABLE Output (VB-Audio Virtual Cable).\n• Turn off Noise Suppression (Krisp) or set it to Standard so Discord does not cut off music or sound clips.",
        ["GuideStep3Title"] = "Tip: In-Game Global Hotkeys",
        ["GuideStep3Body"] = "• You can bind Numpad keys (Num0–Num9), F-keys, or combos like Ctrl+Alt+1.\n• If a game runs as Administrator, run Soundpad as Administrator too so Windows delivers hotkeys while in-game.",
        ["GotIt"] = "Got it"
    };

    private static readonly Dictionary<string, string> Tr = new()
    {
        ["AppSubtitle"] = "Hafif Discord Ses Efekti & Replik Paneli",
        ["AddSounds"] = "+ Ses Ekle",
        ["StopAll"] = "■ Tümünü Durdur",
        ["SetupGuide"] = "? Discord Kurulumu",

        ["DiscordOutputLabel"] = "Discord / Sanal Çıkış:",
        ["MonitorOutputLabel"] = "Kulaklık (Kendin Duy):",
        ["MicPassthroughLabel"] = "Mikrofonu Discord'a Karıştır:",
        ["MicPassthroughTooltip"] = "Gerçek mikrofonunuzu ve ses efektlerini birleştirip Discord çıkışına gönderir (VB-Cable için önerilir)",
        ["MicLevelLabel"] = "Mikrofon Seviyesi:",
        ["OverlapLabel"] = "Üst üste çal",
        ["MinimizeToTrayLabel"] = "Tepsiye küçült",
        ["RefreshDevices"] = "↻ Cihazları Yenile",

        ["SearchPlaceholder"] = "Ses veya kısayol ara...",
        ["AllCategories"] = "Tümü",
        ["DefaultCategory"] = "Genel",
        ["CountSingle"] = "{0} ses",
        ["CountFiltered"] = "{0} / {1} ses",

        ["EmptyTitle"] = "Ses efektlerini veya klasörünü buraya sürükleyip bırak",
        ["EmptySubtitle"] = "MP3, WAV, OGG, FLAC, M4A desteklenir — ya da yukarıdan '+ Ses Ekle' butonuna tıkla",

        ["HotkeyNone"] = "Atanmadı",
        ["HotkeyTooltip"] = "Kısayol tuşu atamak veya değiştirmek için tıklayın",
        ["ItemVolumeTooltip"] = "Bu sesin ses seviyesi (%0 – %200)",
        ["EditTooltip"] = "Adı ve kategoriyi düzenle",
        ["DeleteTooltip"] = "Listeden kaldır",

        ["StopHotkeyFormat"] = "Durdurma Tuşu: {0}",
        ["StopHotkeyTooltip"] = "Tüm sesleri durduran global kısayolu değiştir",
        ["Ready"] = "Hazır",
        ["ReadyCount"] = "Hazır — {0} ses yüklü.",
        ["ReadyNoOutput"] = "Hazır — Discord'a ses göndermek için 'Discord / Sanal Çıkış' seçin (? Discord Kurulumu).",
        ["DeviceNone"] = "— Kapalı / Seçilmedi —",
        ["DeviceDefaultSuffix"] = "(Varsayılan)",

        ["TrayShow"] = "Göster",
        ["TrayStopAll"] = "Tüm Sesleri Durdur",
        ["TrayExit"] = "Çıkış",
        ["TrayBalloonTitle"] = "Soundpad arka planda çalışıyor",
        ["TrayBalloonText"] = "Kısayollar aktif. Çıkmak için sistem tepsisinden sağ tıklayın.",

        ["FileDialogTitle"] = "Ses Efektleri Seç",
        ["FileDialogFilter"] = "Ses Dosyaları|*.mp3;*.wav;*.ogg;*.flac;*.m4a;*.aac;*.wma;*.aiff|Tüm Dosyalar|*.*",
        ["AddedSounds"] = "{0} yeni ses eklendi.",
        ["HotkeyUpdated"] = "{0} kısayolu güncellendi: {1}",
        ["HotkeyConflictWarning"] = "Uyarı: {0} kısayol başka bir uygulama tarafından kullanıldığı için kaydedilemedi.",
        ["DeletedSound"] = "Silindi: {0}",
        ["DevicesRefreshed"] = "Ses cihazları yenilendi.",

        ["StatusFileNotFound"] = "Dosya bulunamadı: {0}",
        ["StatusNoOutputDevice"] = "Ses çalmak için en az bir çıkış cihazı seçin.",
        ["StatusPlaying"] = "Çalıyor: {0}",
        ["StatusPlayError"] = "Ses çalınamadı ({0}): {1}",
        ["StatusStoppedAll"] = "Tüm sesler durduruldu.",
        ["StatusDeviceInactive"] = "{0} aktif değil.",
        ["StatusDeviceStartFailed"] = "{0} başlatılamadı: {1}",
        ["StatusMicInactive"] = "Seçili mikrofon aktif değil.",
        ["StatusMicActive"] = "Mikrofon mikseri aktif ({0} → Discord).",
        ["StatusMicStopped"] = "Mikrofon akışı durdu: {0}",
        ["StatusMicFailed"] = "Mikrofon başlatılamadı: {0}",
        ["LabelVirtualOut"] = "Discord / Sanal Çıkış",
        ["LabelMonitorOut"] = "Kulaklık (Monitor)",

        // Dialogs
        ["HotkeyDialogTitle"] = "Kısayol Ata — {0}",
        ["StopHotkeyDialogTitle"] = "Tümünü Durdur Kısayolu",
        ["HotkeyPrompt"] = "İstediğiniz tuş kombinasyonuna basın (örn. Num1, F8, Ctrl+Alt+1):",
        ["HotkeyWait"] = "Atanmadı (Bir tuşa basın...)",
        ["Clear"] = "Temizle",
        ["Cancel"] = "İptal",
        ["Save"] = "Kaydet",

        ["RenameDialogTitle"] = "Sesi Düzenle",
        ["SoundNameLabel"] = "Ses Adı",
        ["CategoryLabel"] = "Kategori (örn. Replik, Meme, Efekt)",

        ["GuideWindowTitle"] = "Discord Ses Kurulum Rehberi",
        ["GuideHeading"] = "Discord'da Arkadaşlarına Ses Efekti Gönderme",
        ["GuideStep1Title"] = "1. Sanal Ses Kablosu (En Temiz Yöntem: VB-Cable)",
        ["GuideStep1Body"] = "• Ücretsiz VB-Audio Virtual Cable (vb-audio.com/Cable) sürücüsünü kurun.\n• Bu uygulamada Discord / Sanal Çıkış olarak CABLE Input / Hoparlör (VB-Audio Virtual Cable) seçin.\n• Mikrofonu Discord'a Karıştır kutucuğunu işaretleyip gerçek mikrofonunuzu seçin (hem sizin sesiniz hem ses efektleri tek kanalda birleşir).\n• Kulaklık (Kendin Duy) seçeneğini açıp kendi kulaklığınızı seçin (sadece efektleri duyarsınız, kendi sesiniz yankı yapmaz).",
        ["GuideStep2Title"] = "2. Discord Ayarları",
        ["GuideStep2Body"] = "• Discord → Ayarlar → Ses ve Görüntü → Giriş Cihazı kısmından CABLE Output (VB-Audio Virtual Cable) seçin.\n• Müzik/repliklerin kesilmemesi için Discord'da Gürültü Azaltma (Krisp) ayarını kapatmanız veya 'Standart' yapmanız önerilir.",
        ["GuideStep3Title"] = "İpucu: Oyun İçi Kısayollar",
        ["GuideStep3Body"] = "• Numpad tuşlarını (Num0–Num9) veya Ctrl+Alt+1 gibi kombinasyonları atayabilirsiniz.\n• Eğer bir oyun 'Yönetici' olarak çalışıyorsa, kısayolların oyunda da algılanması için Soundpad'i de Yönetici olarak başlatın.",
        ["GotIt"] = "Anladım"
    };
}

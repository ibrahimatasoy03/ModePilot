# MonitorAutoChanger — Proje Özeti ve Devir Belgesi

## 1. Proje Amacı
Windows'ta kullanıcının o anki kullanım senaryosunu (genel kullanım vs. oyun; ileride uygulama veya oyun türü bazlı kurallar) otomatik olarak algılayıp, **Lenovo Legion 27U-10** başta olmak üzere DDC/CI destekli monitörlerin uygun donanımsal kullanım senaryosunu (Scenario/Game Mode, renk preset'i, parlaklık, overdrive, opsiyonel HDR / Dual-Mode) otomatik seçen hafif ve marka bağımsız bir arka plan uygulaması geliştirmek.

## 2. Referans Donanım ve Teknik Bulgular (Lenovo Legion 27U-10)
- **Panel & Modlar:** 27" IPS, Dual-Mode (**4K 3840×2160 @ 160Hz** / **FHD 1920×1080 @ 320Hz**), HDR10, G-SYNC Compatible / FreeSync Premium, 2× HDMI 2.1, 1× DisplayPort 1.4.
- **DDC/CI Desteği:** Monitör VESA DDC/CI protokolünü doğal olarak destekliyor (Lenovo Artery / LADM de monitörle bu kanal üzerinden haberleşiyor).
- **VCP Kodları:**
  - Standart MCCS kodları: `0xDC` (Display/Scenario Mode), `0x14` (Color Preset), `0x10` (Parlaklık), `0x12` (Kontrast).
  - Üreticiye özel kodlar: Bazı oyun modları, Overdrive veya özel senaryolar `0xE0–0xFF` aralığında yer alabilir; canlı monitörde VCP taraması (probe) ile doğrulanmalıdır.
- **Bilinen Kısıtlar:**
  - HDR, MPRT veya Düşük Mavi Işık aktifken monitör firmware'i bazı VCP yazma komutlarını kilitleyebilir/reddedebilir.
  - Dual-Mode (4K 160Hz ↔ 1080p 320Hz) geçişi monitör EDID'ini yenileyebildiği için DDC/CI veya Windows Display API ile nasıl tetiklendiği gerçek cihazda test edilmelidir.

## 3. Mevcut Ekosistem ve Boşluk Analizi
- **Üretici Yazılımları:** Dell Display Manager, LG OnScreen Control ve ASUS DisplayWidget Center kısmi uygulama bazlı mod sunuyor ancak marka bağımlı ve ağır. **Lenovo Artery** ise uygulama/oyun bazlı otomatik senaryo değiştirme özelliğine sahip değil.
- **Açık Kaynak DDC/CI Araçları (*Twinkle Tray*, *Monitorian*):** Parlaklık/kontrast/ses için güçlüler, ancak aktif uygulama/oyun algılayıp monitör senaryo modu değiştirme motorları yok.
- **Otomasyon Araçları (*AutoActions*, *DisplayMagician*):** Windows HDR, çözünürlük, Hz ve ses geçişinde iyiler; fakat monitörün donanımsal DDC/CI VCP senaryo modlarını doğrudan yönetmiyorlar.
- **Ticari/Niş Araçlar (*MoniTweak*, *DisplayBuddy*):** Uygulama bazlı temel DDC/CI ayarları sunsa da marka-özel oyun modu VCP haritaları, akıllı oyun algılama ve topluluk tabanlı EDID profil mimarisini birleştiren açık kaynak bir standart eksik.

## 4. Önerilen Mimari Taslak
- **Teknoloji Adayı:** C# / .NET (WPF veya WinUI 3) System Tray uygulaması (alternatif: Rust + Tauri).
- **Senaryo Algılama Katmanı:**
  - `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND`) ile sıfır-polling ön plan pencere takibi.
  - `.exe` / klasör bazlı özel kurallar + tam ekran DirectX/Vulkan/GPU tabanlı otomatik oyun algılama (`SHQueryUserNotificationState`).
  - Alt-Tab geçişlerinde ekranın gereksiz mod değiştirmemesi için debounce ve arka plan oyun koruma mantığı.
- **Monitör Kontrol Katmanı:**
  - Win32 `Dxva2.dll` (`GetPhysicalMonitorsFromHMONITOR`, `CapabilitiesRequestAndCapabilitiesReply`, `GetVCPFeatureAndVCPFeatureReply`, `SetVCPFeature`).
  - EDID model kimliğine göre yüklenen genişletilebilir JSON monitör profilleri.
  - Opsiyonel Windows ekran/HDR kontrolü (`ChangeDisplaySettingsEx`, `DisplayConfig`).

## 5. Sonraki Adımlar (Devam Noktası)
1. **Kapsamı netleştir:** Sadece görüntü/senaryo preset'leri + parlaklık/HDR mı, yoksa Dual-Mode (4K 160Hz ↔ 1080p 320Hz) geçişi de MVP'ye dahil mi?
2. **Donanım doğrulaması (VCP Probe):** Test edilecek monitör bağlıysa ufak bir CLI tarayıcı ile capabilities string ve OSD mod değişimlerindeki VCP hex değerlerini kaydet.
3. **Tech stack ve MVP planı:** Klasör yapısı ve ilk çalışan prototipin (`MonitorAutoChanger` tray uygulaması + tek kural + VCP geçişi) geliştirilmesi.

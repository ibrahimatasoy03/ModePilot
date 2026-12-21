# ModePilot — Detaylı Kullanım Kılavuzu (Türkçe)

**ModePilot**, Windows'ta hangi uygulama veya oyunu açtığını otomatik algılayıp monitörünün kendi donanımsal ayarlarını (**Oyun/Senaryo Modu, Yanıt Süresi / Overdrive, Parlaklık, Kontrast, Renk Sıcaklığı, Windows HDR ve Çözünürlük / Hz**) değiştiren hafif bir sistem tepsisi (System Tray) uygulamasıdır.

---

## 1. İlk Kurulum ve Çalıştırma

1. Monitörünün kendi menüsünde (OSD) **DDC/CI** ayarının **Açık (On)** olduğundan emin ol *(çoğu monitörde varsayılan olarak açıktır)*.
2. Uygulamayı başlat:
   - `src\MonitorAutoChanger.App\bin\Release\net10.0-windows\ModePilot.exe`
3. Üst çubukta monitörün otomatik tanınır:
   - Örneğin **Lenovo Legion 27U-10** bağlıysa **`Profil: Lenovo Legion 27U-10 (LEN-67D1) ✓ Doğrulanmış`** rozetini görürsün.
   - Başka bir marka/model monitör bağlıysa otomatik olarak standart **`Genel MCCS`** profili yüklenir (dilersen 4. bölümdeki **Monitör Tara** özelliğiyle kendi profilini 10 saniyede oluşturabilirsin).

> **Sistem Tepsisi Davranışı:** Pencerenin sağ üstündeki **`X`** tuşuna bastığında uygulama kapanmaz, sağ alttaki **saat yanındaki sistem tepsisine** küçülüp arka planda sessizce çalışmaya devam eder. Tamamen kapatmak için tepsi simgesine **sağ tıklayıp `Çıkış`** seçebilirsin. Tepsi simgesine sağ tıklayarak pencereyi açmadan da tek tıkla mod değiştirebilir veya duraklatabilirsin.

---

## 2. Üst Çubuk (Her Sekmeden Erişim)

- **Profil Rozeti:** Monitörün için yüklenen JSON profilini ve donanımda doğrulanıp doğrulanmadığını gösterir.
- **HDR Rozeti:** Windows HDR durumunu (`HDR: AÇIK` / `HDR: KAPALI (SDR)`) anlık gösterir.
- **Dil Seçici (`TR / EN / DE / FR / ES / IT / PT`):** Yeniden başlatmaya gerek kalmadan tüm arayüzü ve sistem tepsisi menüsünü 7 dil arasında anında değiştirir.
- **Tema Seçici:** 5 hazır tema arasında anında geçiş yapar (*Gece Mavisi, Legion Kırmızısı, Zümrüt Yeşili, Gece Moru, Aydınlık*).
- **`⏸ Duraklat / ▶ Sürdür`:** Otomatik kural motorunu geçici olarak duraklatır (manuel geçişler yine çalışır).
- **Monitör Seçici & `↻ Yenile`:** Birden fazla monitörün varsa kontrol edilecek monitörü seçmeni ve canlı durumu yenilemeni sağlar.
- **Aktif Kural:** O an monitörde hangi kuralın veya manuel modun geçerli olduğunu gösterir.

---

## 3. Sekmeler ve Özellikler

### ⚡ 1. Sekme: Hızlı Kontrol
Monitörün kendi tuşlarına veya üretici yazılımına girmeden tek tıkla anlık kontrol sağlar:
- **Canlı Durum Kartı:** Monitörden o an okunan **Aktif Oyun Modu**, **Overdrive**, **Parlaklık/Kontrast** ve Windows'ta en öndeki **Ön Plan Uygulaması**nı gösterir.
- **Oyun / Senaryo Modu Kutucukları:** Monitör profilindeki tüm modları listeler (Legion 27U-10 için: `Standart, FPS1, FPS2, RCG, RTS, Oyun 1, Oyun 2`). **O an aktif olan mod renkli çerçeve ve dolguyla vurgulanır.**
- **Yanıt Süresi (Overdrive):** Desteklenen overdrive kademeleri arasında tek tıkla geçiş yapar *(Not: Bazı monitörlerde Overdrive yalnızca özel oyun modlarında değiştirilebilir)*.
- **Windows HDR (`HDR Aç / Kapat`):** Windows HDR'yi doğrudan açıp kapatır.
- **Çözünürlük & Hz (Dual-Mode / Yenileme Hızı):** Monitörün o an Windows'a bildirdiği tüm `Çözünürlük @ Hz` modlarını listeler. **`⚡ Maksimum Hz`** butonu mevcut çözünürlükte desteklenen en yüksek yenileme hızına (ör. 4K'da `160Hz`, Dual-Mode FHD'de `320Hz`) tek tıkla geçer.
- **Parlaklık & Kontrast Kaydırıcıları:** İstediğin değeri ayarlayıp **`Uygula`**ya basarak monitöre yazabilirsin.

---

### 🎯 2. Sekme: Otomatik Kurallar
Hangi uygulama veya oyun öne geldiğinde monitörün hangi ayarlara geçeceğini buradan belirlersin. Kurallar **Öncelik (`Priority`)** değerine göre küçükten büyüğe değerlendirilir (örn. `10` öncelikli CS2 kuralı, `900` öncelikli Genel Otomatik Oyun kuralından önce gelir).

#### Kural Eşleşme Türleri (`MatchType`)
1. **`ExeName` (Uygulama Adına Göre):**
   - Belirli `.exe` dosyaları öne geldiğinde tetiklenir. Virgülle birden fazla uygulama yazabilirsin.
   - Örnek: `cs2.exe, VALORANT-Win64-Shipping.exe, r5apex.exe`
   - **`Gözat...`** ile diskten `.exe` seçebilir veya **`Açık Uygulamalar ↻`** listesinden o an açık olan bir programı tek tıkla ekleyebilirsin.
2. **`FolderContains` (Klasör Yoluna Göre):**
   - Çalışan programın kurulu olduğu klasör yolunda belirttiğin ifade geçiyorsa tetiklenir.
   - Örnek: `Steam\steamapps\common` (tüm Steam oyunları tek kuralda!) veya `Epic Games`.
3. **`AutoGame` (Otomatik Tam Ekran Oyun Algılama):**
   - Herhangi bir oyun `.exe`'si tanımlamasan bile Windows tam ekran DirectX oyunlarını veya bilinen oyun kütüphanesi klasörlerindeki kenarlıksız tam ekran oyunları otomatik yakalar.
   - Tarayıcılar (`chrome.exe`, `msedge.exe`, `firefox.exe`), medya oynatıcılar (`vlc.exe`, `mpv.exe`), Discord, VS Code ve Windows kabuğu otomatik olarak hariç tutulur.

#### Diğer Kural Alanları
- **Kural Aktif:** Kuralı silmeden geçici olarak kapatıp açabilirsin.
- **Oyun Kuralı (Alt-Tab koruması uygula):** İşaretliyse oyundan Alt-Tab ile tarayıcıya/Discord'a geçtiğinde monitör anında masaüstü moduna dönmez; Ayarlar'daki Alt-Tab koruma süresi boyunca oyun modunda kalır.
- **Uygulanacak Monitör Ayarları:** Yalnızca değiştirmek istediğin alanları seç; `(Değiştirme)` bıraktığın ayarlara dokunulmaz.
  - *İpucu:* Monitörde Oyun Modu (`0xF9`) değiştiğinde monitör yazılımı kendi parlaklığını yükler; kuralda hem **Oyun Modu** hem **Özel Parlaklık** seçersen uygulama önce Oyun Modunu uygular, kısa bir bekleme sonrası senin özel parlaklığını üzerine yazar.
- **`▶ Şimdi Test Et`:** Kuralı kaydetmeden veya oyunu açmadan o ayarların monitörde nasıl göründüğünü anında test eder.
- **`🗑 Sil`:** Yanlışlıkla silmeyi önlemek için onay sorar.

---

### ⚙ 3. Sekme: Ayarlar & VCP Test

#### 1. Varsayılan Masaüstü Profili
Hiçbir kural eşleşmediğinde (ör. oyundan çıkıp masaüstüne veya tarayıcıya döndüğünde) monitörün otomatik geri döneceği moddur (varsayılan: `Standart`).

#### 2. Zamanlama, Alt-Tab Koruması ve Başlangıç
- **Geçiş Gecikmesi / Debounce (`ms`, varsayılan `600`):** Hızlı pencere değiştirmelerinde monitörün gereksiz yere yanıp sönmesini önler.
- **Alt-Tab Oyun Koruma Süresi (`saniye`, varsayılan `12`):** Bir oyun kuralı aktifken Alt-Tab ile başka bir uygulamaya geçtiğinde bu süre boyunca masaüstüne dönmez; süre bitmeden oyuna dönersen hiç geçiş yapılmaz.
- **Oyun arka planda açık olduğu sürece oyun modunu koru:** İşaretlenirse, oyun işlemi tamamen kapanana kadar Alt-Tab yapsan bile oyun modunda kalır; oyun kapanınca otomatik masaüstüne döner.
- **Ekran / Dual-Mode değişince otomatik Maksimum Hz'e geç:** İşaretlenirse, monitörün fiziksel Dual-Mode tuşuna bastığında (veya çözünürlük değiştiğinde) Windows `144Hz`'te takılı kalmadan otomatik maksimum Hz'e (**4K → `160Hz`**, **Dual-Mode FHD → `320Hz`**) çıkar.
- **Çözünürlük / Dual-Mode değişince Windows ölçeğini (DPI) otomatik ayarla *(opsiyonel)*:** 4K'da `%150`, FHD'de `%100` gibi farklı ölçekleri otomatik uygulamak istersen açabilirsin *(Not: Açık duran bazı Electron/Chrome pencereleri canlı DPI değişiminde kapatılıp açılana kadar hafif bulanık görünebilir; istemezsen kapalı bırakabilirsin)*.
- **Windows açıldığında otomatik başlat / Sistem tepsisine küçült:** Bilgisayar açılışında arka planda sessizce başlamasını sağlar.

#### 3. Monitör Tara & Profil Oluştur (Tüm Markalar)
Başka marka/model bir monitör bağladığında:
1. **`🔍 Monitörü Tara (DDC/CI)`** butonuna bas — monitörün EDID, MCCS sürümü ve desteklediği tüm standart + üretici VCP kodları listelenir.
2. **`💾 JSON Profili Oluştur`** butonuna bas — `profiles/<EDID>.json` dosyası otomatik oluşturulup hemen yüklenir. *(Doğrulanmış bir profilin varsa üzerine yazmadan önce onay sorar.)*

#### 4. Canlı VCP Oku / Yaz (Donanım Test Paneli)
Gelişmiş kullanıcıların tekil VCP hex kodlarını (`0xF9`, `0xE0`, `0x10` vb.) doğrudan okuyup test etmesi içindir. Fabrika sıfırlama (`0x04–0x0A`), güç kapatma (`0xD6`) veya giriş kaynağı değiştirme (`0x60`) gibi kritik kodlarda ekstra onay penceresi çıkar.

---

### 📜 4. Sekme: Etkinlik Günlüğü
Uygulamanın algıladığı pencere değişikliklerini, eşleşen kuralları, monitöre gönderilen DDC/CI komutlarını ve olası uyarıları saat/dakika/saniye bazında canlı gösterir. Bir kuralın neden tetiklenmediğini veya monitörün bir komutu (ör. HDR açıkken) neden reddettiğini buradan kolayca görebilirsin.

---

## 4. Hızlı Test Senaryosu (1 Dakikada Deneme)

1. **`🎯 Otomatik Kurallar`** → **`+ Yeni Kural`**.
2. **Kural Adı:** `Not Defteri Test`, **Eşleşme Türü:** `ExeName`, **Hedef Desen:** `notepad.exe`.
3. **Oyun Kuralı** tikini **kaldır**, **Oyun / Senaryo Modu:** `FPS1` seç, **`💾 Kaydet`**'e bas.
4. Windows'ta **Not Defteri**'ni açıp öne getir → ~0.6 saniye içinde monitör **`FPS1`** moduna geçer.
5. Başka bir pencereye geç → ~0.6 saniye içinde **`Standart`** moduna geri döner.

---

## 5. Sık Sorulan Sorular & Sorun Giderme

- **HDR açıkken Oyun Modu / Parlaklık değişmiyor:**  
  Birçok monitör (Legion 27U-10 dahil) HDR aktifken OSD ve DDC/CI renk/senaryo yazmalarını kilitler. Kuralda **Windows HDR: `Disable`** seçebilir veya `Win + Alt + B` ile HDR'yi kapatabilirsin.
- **Lenovo Legion 27U-10'da Dual-Mode (`4K 160Hz ↔ FHD 320Hz`) neden fiziksel tuş istiyor?**  
  Donanımsal EDID Dual-Mode geçişi monitör firmware'i tarafından fiziksel tuşa kilitlidir (Lenovo'nun kendi LADM uygulamasında da yoktur). Ancak fiziksel tuşa bastığında `ModePilot`'taki **Otomatik Maksimum Hz** seçeneği açıksa Windows'u otomatik `320Hz` / `160Hz`'e yükseltir.
- **Ayarlarım nerede saklanıyor?**  
  Tüm kuralların, dil, tema ve zamanlama ayarların yalnızca kendi bilgisayarında `%LocalAppData%\ModePilot\config.json` dosyasında tutulur.
- **Oyunlarda Anti-Cheat (Vanguard, EAC, VAC, BattlEye) sorunu çıkarır mı?**  
  Hayır. Uygulama oyun süreçlerine DLL enjekte etmez ve bellek okumaz; yalnızca Windows'un standart `SetWinEventHook` (`WINEVENT_OUTOFCONTEXT`) pencere odak olayını dinler.

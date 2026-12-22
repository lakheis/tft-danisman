# TFT Danışman

Teamfight Tactics için komp önerisi veren, ekranı okuyan yardımcı.

- **tft-danisman.html** — danışman sayfası. Set verisi, meta komplar, seviye zamanlamaları ve erken boardlar MetaTFT'nin gerçek maç verisinden gelir. Komp sıralaması elindeki şampiyonlara, item parçalarına ve lobide görülen rakiplere göre kişiselleştirilir.
- **yardimci/** — Windows yardımcısı (C#). TFT penceresini Windows OCR ile okur (dükkan, tur, seviye, altın, trait paneli), sayfayı `http://127.0.0.1:8777/` adresinden sunar ve kararları oyunun üstüne çizer: dükkanda AL / ★2 / GEÇİŞ işaretleri, sağ üstte hedef komp, sol altta oyun planı.

## Kurulum

Gereken: Windows 10/11 ve [.NET SDK](https://dotnet.microsoft.com/download) (proje `net11.0-windows` hedefliyor).

```powershell
cd yardimci
dotnet build -c Release -o ..\TFT-Yardimci
..\TFT-Yardimci\TFT-Yardimci.exe
```

Yardımcı açılınca danışman sayfasını tarayıcıda açar. Sayfa açık kalmalı; öneriler orada hesaplanır.

## Kullanım

- TFT'yi pencereli ya da çerçevesiz modda aç (tam ekranda oyun üstü işaretler görünmez).
- Maç başlayınca (tur 1-1) okuma kendiliğinden başlar ve önceki maçın bilgileri sıfırlanır.
- Sağ üstteki panel tıklanabilir: önerilen komp ve alternatifleri listeler, bir kompa tıklayınca ayrıntısını ve seviye seviye boardunu gösterir, "Bu kompu kullan" ile kilitlenip küçülür. Panele yapılan tıklamalar oyuna geçmez.
- Eklenti seçim ekranında her eklentinin altına MetaTFT'nin eklenti tier listesindeki harfi (S/A/B/C/D) çizer; hedef komp için önerilen eklentiye ayrıca "KOMPUNA UYGUN" yazar.
- Sol trait paneli satır satır okunur (aktif traitler simgenin renginden anlaşılır); öneri mevcut boarda en yakın kompa göre yapılır, program maç ortasında açılsa da çalışır.
- Seviye satırlarındaki ▼ düğmesi, o seviyede gerçek maçlarda oynanan diğer dizilimleri (en fazla 5, sende olanları en çok içerenler üstte) açar; birine tıklayınca o seviyenin boardu o olur ve dükkandaki AL işaretleri ona göre değişir.
- Paneller boş yerlerinden tutulup sürüklenebilir; yerleri exe'nin yanındaki panel-yerleri.json'a kaydedilir (tepsi menüsünden sıfırlanır).
- Danışman sayfası, tft-danisman.html güncellenince kendini yeniler.
- Maçta açılması gereken şampiyonların simgesinde kilit çıkar; dükkanda görününce ya da alınınca kalkar. Simgenin üzerine gelince açılma koşulu (MetaTFT verisinden, Türkçe) yazar.
- "Hata bildir" düğmesi (oyundaki panel, pencere, tepsi menüsü): o anki oyun görüntüsünü, okunanları ve hangi şampiyonun neden "sende" sayıldığını masaüstüne tek bir zip olarak kaydeder. Hiçbir yere gönderilmez; görüntüde oyuncu adları görünür.
- Eşya simgesinin üzerine gelince adı ve hangi iki parçadan yapıldığı çıkar (hem oyundaki panelde hem pencerede).
- "Sende" listesi ekrandaki birimlerden kurulur: her birimin resim adayları, trait panelindeki sayılar ve alım geçmişi birlikte çözülür. Emin olunamayan birim için "yok" denmez, "emin değilim" yazar; oyunda üstüne sağ tıklanınca bilgi kutusundaki adı okunur ve resmi öğrenilir.
- Satın almalar dükkandaki kartın boşalmasından, satışlar birimi dükkana sürükleyip bıraktıktan sonraki altın artışından anlaşılır.
- Rakiplerin boardlarına baktıkça (portreye tıklayarak ya da kısayolla) kimin boardı olduğu sağdaki listedeki oktan ve adından okunur, oynadığı komp adıyla hatırlanır. Öneri gezerken değişmez; kendi boarduna dönünce hepsi birden hesaba katılır.
- Uygulama kendi içinden güncellenir: açılışta ve 3 saatte bir bu deponun son sürümüne bakar, düğmeye basılınca indirir, SHA-256 özetini doğrular ve (maç bitince) yeniden açılır. Yeni sürüm yayımlarken `TFT-Danisman.zip` eklenmesi şart.
- **Ctrl+Shift+O**: oyun üstü işaretleri gizle / göster. Kapatmak için tepsi simgesine sağ tık → Çıkış.
- Ekran ölçüleri 1920×1080 için ayarlı; başka çözünürlüklerde oranla ölçeklenir ama denenmedi.

## Uyarılar

- Maç sırasında ekranı okuyup öneri veren araçlar Riot'un üçüncü parti kurallarına takılabilir; hesap kapatma riski vardır.
- MetaTFT'nin kullanılan veri adresleri resmi bir API değildir; değişirse sayfa veri yükleyemez.

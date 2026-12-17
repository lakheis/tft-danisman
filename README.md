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
- Sağdaki rakip portresine tıklayınca o rakibin trait paneli okunur ve hangi kompu oynadığı tahmin edilir (deneysel).
- **Ctrl+Shift+O**: oyun üstü işaretleri gizle / göster. Kapatmak için tepsi simgesine sağ tık → Çıkış.
- Ekran ölçüleri 1920×1080 için ayarlı; başka çözünürlüklerde oranla ölçeklenir ama denenmedi.

## Uyarılar

- Maç sırasında ekranı okuyup öneri veren araçlar Riot'un üçüncü parti kurallarına takılabilir; hesap kapatma riski vardır.
- MetaTFT'nin kullanılan veri adresleri resmi bir API değildir; değişirse sayfa veri yükleyemez.

# Mach3 Uzaktan

Mach3'ü telefondan kontrol eden **tek dosyalık Mach3 eklentisi**. Mach3'ü her
zamanki gibi açarsınız; eklenti onunla birlikte açılır. Telefona uygulama
kurulmaz, tarayıcı yeter.

> Bu program **acil stop düğmesinin yerine geçmez.** Telefon, Wi-Fi ya da
> Windows takılabilir. Jog yaparken eliniz tezgâhtaki acil stopa yakın olsun.

## Kurulum

1. Mach3'ü kapatın, **`KUR.bat`**'a çift tıklayın.
2. Mach3'ü açın, **Config › Config Plugins** listesinde `Mach3Uzaktan`
   satırındaki kırmızı X'e tıklayıp yeşil yapın.
3. Aynı satırdaki **CONFIG**'e basın: telefona yazılacak adres, **port** ve **PIN** oradadır.
4. Mach3'ü kapatıp açın. Windows güvenlik duvarı sorarsa izin verin.
5. Telefon aynı Wi-Fi'deyken adresi tarayıcıya yazın, PIN'i girin.
   Tarayıcı menüsünden *Ana ekrana ekle* derseniz uygulama gibi açılır.

Kaldırmak için: `KUR.bat -Kaldir`. Python ya da başka bir program gerekmez;
derleme Windows'la gelen .NET 4 ile yapılır.

## Kullanım

| | |
|---|---|
| **Sürekli** | Düğmeyi basılı tuttukça gider, bırakınca Mach3'ün kendi ivmesiyle durur. İki eksene birden basılabilir. |
| **0,01 / 0,1 / 1 / 10** | Her dokunuşta o kadar mm gider. |
| **Hız** | Mach3'ün *Slow Jog Rate* yüzdesidir; ikisi birlikte değişir. |
| **Sıfırla** | O eksenin iş sıfırını bulunduğu yere alır. |
| **Başlat** | Yanlış dokunuşa karşı 0,8 saniye basılı tutulur. |
| **ACİL DURDUR** | Mach3'ü Reset'e alır. İkinci basış Reset'i kaldırmaz. |

**Ayarlar**: adım boyları, hazır hızlar, ok düğmelerinin yeri, telefondan
program başlatma izni. Port ve PIN yalnızca Mach3'teki CONFIG penceresinden
değişir. Hepsi `~/.mach3_uzaktan/ayarlar.json` dosyasında durur; aynı klasördeki
`olaylar.log` sorun ararken işe yarar.

## Bilinmesi gerekenler

* **Tezgâh sınırı denetimi yoktur.** Jog, Mach3 klavyesiyle yapılanın aynısıdır;
  yalnızca Mach3'ün kendi *Soft Limits*'i ve limit switch'leri korur.
* Şu durumlarda eksen kendiliğinden durur: bağlantı koparsa ya da 0,5 sn ses
  gelmezse, telefon ekranı kapanırsa, başka uygulamaya geçilirse.
* Durdurma komutu, eksen gerçekten durana kadar yinelenir; 2 saniyede
  durmazsa Mach3 Reset'e alınır.
* Wi-Fi takılıp açılırsa bekleyen komutlar tezgâhı oynatmaz: hareket, sıfırlama,
  başlatma ve Reset'ten çıkma komutu 1,5 saniyeden eskiyse uygulanmaz.
  Durdurma komutları her zaman uygulanır.
* Program çalışırken jog ve sıfırlama kapalıdır.
* Yalnızca yerel ağdan bağlanılır. **Portu modemden internete açmayın.**

## Geliştirme

```
eklenti/giris.il         Mach3'ün aradığı C işlevleri (ince katman)
eklenti/Giris.cs         Mach3 bağlantısı, ana iş parçacığı köprüsü, komutlar
eklenti/Jog.cs           jog, adım ve güvenlik mantığı + Mach3 kodları
eklenti/Sunucu.cs        HTTP + WebSocket
eklenti/web/index.html   telefon ekranı (DLL'e gömülür)
araclar/test.ps1         mantık testleri + yerel süreçte yükleme testi
araclar/test.ps1 -Ekran  sahte Mach3: http://127.0.0.1:8031, PIN 1234
testler/uctan_uca.py     sahte Mach3'e ağdan testler (Python ister)
testler/dolu_port.py     port doluyken açılış ve temiz kapanış (Python ister)
```

Mach3 kodları **R2.63**'ün `Mach3.exe` dosyasından okunarak doğrulandı. Şaşırtıcı olanlar:

* Düğme `276` = Sürekli, `275` = Adım kipi.
* LED `803`'ün adı *Idle* ama makine **meşgulken** yanar.
* Kip Adım'dayken ya da Ctrl basılıyken "jog kapat" hareket kartına iletilmez.
* `InitControl` **1** dönmelidir. 0 dönen eklentiyi Mach3 hareket kartı sayar
  ve `UsbMove`'un yerine koymaya kalkar.

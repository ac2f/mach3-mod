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
| **Hızlı** | Okların ortasında. Basılı tutarken jog %100 hızla gider, bırakınca ayarlı hıza döner. Bilgisayarda Shift tuşu aynı işi yapar. |
| **Hız** | Jog sürerken de etki eder. Mach3'ün *Slow Jog Rate* yüzdesidir; ikisi birlikte değişir. |
| **İş / makine** | Eksenin sağındaki küçük sayıya dokununca büyük ve küçük yazan koordinatlar yer değiştirir; büyük yazan mavi ise makine koordinatıdır. Seçim telefonda saklanır. |
| **İş koordinatı** | Değere dokunup elle yazın. Eksen oynamaz; bulunduğu yerin iş koordinatı değişir. Yanındaki **Makine** koordinatı aynı kalır. |
| **Merkeze git** | İş sıfırına gider; X Y, Z ya da ikisi birden seçilir. X Y hızlı gider, iş Z'si 0 ya da altındaysa başlamaz. Z seçilirse en son, X0 Y0'a varılınca F600 ile iner. Bağlantı koparsa ya da ekran kapanırsa durur. |
| **Konuma git** | X, Y, Z'den istediklerinizi iş ya da makine koordinatıyla veya **± Mesafe** ile (ör. X +5) gönderir. X Y ile Z birlikte oynamaz: Z yükselecekse önce, alçalacaksa en son ve F600 ile gider. Uç Z0'ın altındayken X Y de F600 ile gider. Program çalışırken ve duraklatılmışken kapalıdır. |
| **Buraya git** | Program ekranında çizime dokunun (3B kapalıyken): o noktanın X Y'si dolu gelir. Yolun köşesine yakın dokunuş köşeye yapışır. |
| **Program** | Mach3'te yüklü dosyanın takım yolu, takımın canlı yeri ve biten kısım (yeşil). Parmakla kaydırılır, büyütülür. |
| **Kesim hızı** | Programdaki F'nin yüzdesi (Feed Rate Override, %1-250). Kesim sürerken de değişir. |
| **Sıfırla** | O eksenin iş sıfırını bulunduğu yere alır. |
| **Başlat** | Yanlış dokunuşa karşı 0,8 saniye basılı tutulur. |
| **Duraklat / Devam et** | Telefondan duraklatılınca durulan yer saklanır. Bu arada eksen oynatıldıysa **Devam et** önce onay ister, takımı adım adım oraya döndürür (Z en son iner), sonra programı sürdürür. Spindle kapatıldıysa önce açılması istenir. Dönüşte **Duraklat** vazgeçirir. PC'den duraklatılırsa bu yapılmaz: Mach3 PC ekranında onay penceresi açar. |
| **Program > Satırlar** | Dosyadaki yorumları, takım değişimlerini (M6) ve duraklamaları (M0/M1) satır numarasıyla listeler; **Tüm kod** bütün satırları gösterir. Yürütülen satır işaretlidir. Uzun yoruma dokununca tamamı okunur. Çizimde de son geçilen yorum üstte yazar. |
| **Ana ekrana ekle** | iPhone: Safari'de Paylaş > Ana Ekrana Ekle. Android: ⋮ > Ana ekrana ekle. Sayfa `http` olduğu için bazı Android sürümleri bunu tarayıcı sekmesinde açar; o zaman Ayarlar > **Tam ekran yap**. Bilgisayarın IP adresi değişirse simge çalışmaz; modemden sabit IP verin. |
| **Başa sar** | Mach3'teki Rewind (Ctrl+W): kaldığı satırı siler, program baştan başlar. Eksen oynamaz. Onay ister, program çalışırken ya da duraklatılmışken kapalıdır. |
| **Spindle aç / kapat** | Açmak için 0,8 saniye basılı tutulur, kapatmak tek dokunuştur. Dönerken düğme yeşildir. Devir Mach3'te ayarlı S değeridir. Program çalışırken kullanılamaz. Telefon koparsa spindle dönmeye **devam eder**. |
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
* Takım yolu çizimi yol gösterir, denetim yapmaz: alt program, değişken ve
  G92/G52/G68/G51 içeren dosyalarda eksik olabilir (ekranda yazar). Dosya adı
  yalnızca Mach3 R2.63'te okunabilir.
* Yalnızca yerel ağdan bağlanılır. **Portu modemden internete açmayın.**

## Geliştirme

```
eklenti/giris.il         Mach3'ün aradığı C işlevleri (ince katman)
eklenti/Giris.cs         Mach3 bağlantısı, ana iş parçacığı köprüsü, komutlar
eklenti/Jog.cs           jog, adım ve güvenlik mantığı + Mach3 kodları
eklenti/Sunucu.cs        HTTP + WebSocket
eklenti/Dosya.cs         Mach3'te yüklü dosyanın yolu
eklenti/web/index.html   telefon ekranı (DLL'e gömülür)
eklenti/web/yol.js       G-kod çözücü ve takım yolu çizimi
araclar/test.ps1         mantık testleri + yerel süreçte yükleme testi
araclar/test.ps1 -Ekran  sahte Mach3: http://127.0.0.1:8031, PIN 1234
testler/uctan_uca.py     sahte Mach3'e ağdan testler (Python ister)
testler/dolu_port.py     port doluyken açılış ve temiz kapanış (Python ister)
```

Mach3 kodları **R2.63**'ün `Mach3.exe` dosyasından okunarak doğrulandı. Şaşırtıcı olanlar:

* Düğme `276` = Sürekli, `275` = Adım kipi.
* İş DRO'suna (`800`-`802`) yazmak `G10 L2` çalıştırır: eksen oynamaz.
* Mach3'ün *Go To Zero*'su X, Y ve Z'yi birlikte sıfıra götürür; kullanılmaz.
* Düğme `110` spindle'ı aç/kapa yapar; LED `11` döndüğünü gösterir.
* Hareket kartı jog hızını yalnızca `JogOn`'da okur; süren jog'da `JogOn` yinelenince eksen durmadan yeni hıza geçer.
* LED `803`'ün adı *Idle* ama makine **meşgulken** yanar.
* Kip Adım'dayken ya da Ctrl basılıyken "jog kapat" hareket kartına iletilmez.
* `InitControl` **1** dönmelidir. 0 dönen eklentiyi Mach3 hareket kartı sayar
  ve `UsbMove`'un yerine koymaya kalkar.

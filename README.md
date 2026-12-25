# MyEngine / Rulet

Yeni sohbette önce bu dosyayı oku.

## Proje
- Kendi oyun motorumuz (C#, GLSL). Oyun: revolverli ya da pompalılı rulet.
- `rulet.bat` derleyip açar, `kur.bat` .NET kurar, `oyna.bat` arkadaş içindir.
- Kullanıcıyla Türkçe, "dayı" diye samimi konuşuyoruz. GitHub'ı yeni öğreniyor, adımlar basit anlatılsın.

## Son durum
- step65: kol titremesi düzeltildi (iki sebep: nişan hesabı namlu ucundan geri besleniyordu, el dönüşü normalize edilmiyordu). Online 2-8 kişi: lobi + START, 3+ kişide yuvarlak masa, son kalan kazanır, geç gelen izler. step65 eski sürümlerle birlikte oynayamaz. Sahte sunucuyla ekransız testte denendi; Windows'ta ve gerçek sunucularda henüz oynanmadı.
- step64: pompalıda karıştırma kalktı, boş tetikte fişek çıkmıyor, elle mermi takma (engine/HandReload.cs), yeni gore. Ekransız testte denendi.
- step63: pompalı eklendi (engine/Shotgun.cs), menüden silah seçimi. Ekransız testte denendi, Windows'ta henüz oynanmadı.
- Önceki teslim: step61 (oda koduyla internetten online, 3D sesli sohbet).
- Depo kontrol edildi: step61. step62'de ilk silah sırası ve rakibin kafa/gövde dönmesi eklendi (engine/RuletNet.cs); oyunda denenmedi.
- step61 iki bilgisayarla ve gerçek sunucularla geliştirici tarafında denenmedi.

## Sıradaki işler
- [x] Online'da ilk silah sırayla değişsin (hep odayı açana gelmesin).
- [x] Oyuncu modeli bakışa göre kafa ve gövdesini çevirsin.
- [x] Pompalı (psx_shotgun): revolver gibi her şeye uysun, iki elle kullanılsın.
- [x] Online'da silah seçilsin, sonradan değiştirilebilsin (değişince el baştan başlar).
- [x] Ayarlardan iki reload türü: masadan mermileri elle takma ve mevcut minigame (ikisi de training range).
- [x] Daha gerçekçi gore.
- [x] 8 kişilik masa.
- [ ] Sonra: free roam ve haritalar, büyük training range, yeni silahlar.

## Dosya düzeni
GitHub'a siteden yüklenirken bazı model dosyaları en dışa düştü. Doğru yerleri:

| Klasör | Dosyalar |
|---|---|
| models/rulet | rigged_arms.glb, revolver.glb, psx_shotgun.glb, bot.bin, CREDIT.txt (küçük olan) |
| models/car | body.mesh, wheel.mesh |
| models/world | village.mesh, land.mesh, bush.mesh, fern.mesh, plants.bin |
| models/palm | palm.mesh, 0.png - 4.png, CREDIT.txt (büyük olan) |

İki CREDIT dosyasından biri diğerinin üstüne yazılmış olabilir, kontrol et.

## Her sürümden sonra
Bu dosyadaki "Son durum" ve "Sıradaki işler" güncellensin.

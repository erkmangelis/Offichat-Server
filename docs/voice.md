# Sesli sohbet

Sesi bu sunucu taşımaz; onu [LiveKit](https://livekit.io) adlı açık kaynaklı bir medya sunucusu taşır. Bu
sunucu yalnızca kimin kimi duyacağına karar verir. Ayarlar boşsa ses kapalıdır ve ofisin geri kalanı aynen
çalışır.

## Nasıl çalışır?

1. İstemci `voice` mesajıyla sesli sohbete katılır; sunucu ona imzalı bir giriş izni (`voicePass`) gönderir.
2. Tarayıcı bu izinle doğrudan LiveKit'e bağlanır. Ses, UDP üzerinden WebRTC ile gider; Cloudflare Tunnel'dan
   geçmez, çünkü tünel UDP taşımaz.
3. Biri yürüdükçe sunucu, etkilenenlere yeni `hearing` listesini gönderir.
4. Konuşanın tarayıcısı LiveKit'e "sesimi yalnızca bu listedekilere ver" der. Listede olmayan birine ses hiç
   gönderilmez; değiştirilmiş bir istemci de onu dinleyemez.

Ekran paylaşımı da aynı bağlantıyı ve aynı listeyi kullanır: ekranını yalnızca seni duyabilenler görebilir.
Görüntü, biri "İzle" deyince indirilmeye başlar; kimse izlemiyorsa paylaşan da göndermez.
Ekranla birlikte sesi de paylaşılabilir (Chrome ve Edge'de; bütün bilgisayarın sesi yalnızca Windows'ta); ses de
yalnızca izleyenlere gider. Aynı yerde en fazla üç kişi ekranını paylaşabilir.
Kamera da böyledir, ama yakındakilerin kameraları kendiliğinden görünür: açık alanda kişinin başının üstünde, özel
odalarda ekranın üst kısmında. Arka plan istenirse kişinin kendi bilgisayarında, görüntü yola çıkmadan
bulanıklaştırılır.

## Uçtan uca şifreleme

Ses, kamera ve ekran, kişinin tarayıcısında şifrelenir ve ancak dinleyenin tarayıcısında açılır. LiveKit (LiveKit Cloud
da) yalnızca şifreli veriyi taşır; içeriği duyamaz ve göremez. Anahtarı bu sunucu üretir ve istemcilere kendi
bağlantısından gönderir, yani bu sunucuyu yöneten kişi teknik olarak anahtara ulaşabilir. Sunucu her açıldığında yeni
bir anahtar üretilir. Şifrelemeyi desteklemeyen çok eski tarayıcılar sesli sohbete katılamaz.

## Aramalar, duyurular ve yöneticiler

- **Arama:** İki ya da daha çok kişi (en fazla 8) nerede olurlarsa olsunlar yalnızca birbirlerini duyar; yanlarındakiler onları duymaz, onlar da
  yanlarındakileri. Cevaplanmayan arama 30 saniye çalar. Durumu *Meşgul* olan aranamaz.
- **Duyuru:** Bir yönetici açtığında sesli sohbetteki herkes onu duyar; özel odadakiler ve aramadakiler de.
- **Susturma ve çıkarma:** Yöneticinin susturduğu kişinin sesi, kamerası ve ekranı kimseye ulaşmaz. Çıkarılan kişi 10
  dakika geri giremez. Sunucu yeniden başlayınca ikisi de unutulur.

Yöneticileri `.env` dosyasında kullanıcı adlarıyla belirle ve sunucuyu yeniden başlat: `ADMINS=ayse,mehmet`

## Denenen konuşma biçimleri

Bunların hepsi denemedir. Yöneticiler her birini ofis açıkken *Seni kim duyar?* panelinden herkes için açıp kapatır; hangilerinin
kapalı başlayacağı `.env` dosyasında yazılabilir: `LAB_OFF=shout,bubbles`. Kod `OfficeWorld.Lab.cs` ve
`OfficeWorld.Hearing.cs` içindedir.

- **Ne kadar uzağa:** fısıltı (hemen yanındakiler), yakın (her zamanki), bağırma (iki buçuk kat uzak), bu alan (bütün
  mutfak, bütün açık ofis…) ve herkes. Sesli sohbetten çıkınca yeniden *yakın* olur.
- **Kanal:** Aynı kanaldakiler nerede olurlarsa olsunlar birbirini, ayrıca yanlarındakileri duyar. İsteyen yalnızca
  kanalına konuşur.
- **Konuşma balonu:** Açık alanda yan yana duranlar yalnızca birbirini duyar. Dışarıdaki katılmak isteyebilir;
  uzaklaşan balondan çıkar.
- **Kilit ve kapı çalma:** Özel odadaki biri kapıyı kilitler; dışarıdaki kapıyı çalar, içeridekilerden biri onu alır.
  İzin tek giriş içindir. Oda boşalınca kilit açılır.
- **Sahne:** Dinlenme alanındaki sahnede duranı o alandaki herkes tam sesle duyar. El kaldıranın adının yanında el görünür.

Seçim ne olursa olsun özel odadan dışarı ses çıkmaz, içeri de girmez; bunun dışında kalanlar yalnızca aynı kanaldakiler,
arama ve duyurudur. Kamera ve ekran da sesle aynı kişilere gider.

## Altyazı ve kayıt

- **Altyazı:** İsteyen, söylediklerini yazıya döktürebilir; onu duyanlar altyazıyı görür. Yazıya dökmeyi konuşanın
  tarayıcısı yapar ve bunun için sesi tarayıcının üreticisine (Chrome'da Google'a, Safari'de Apple'a) gönderebilir. Bu
  yüzden kapalı başlar. Altyazılar saklanmaz.
- **Kayıt:** Ses, kaydedenin tarayıcısında kaydedilir ve onun bilgisayarına iner; sunucuya hiçbir şey yazılmaz. Kayıt
  sürerken herkes bunu görür ve izin vermeyenin sesi kayda girmez. İzin her an geri alınabilir.

## Açmak

**Deneme için LiveKit Cloud:** [cloud.livekit.io](https://cloud.livekit.io) üzerinde ücretsiz bir proje aç ve
*Settings > API keys* bölümünden bir anahtar oluştur. Verilen üç değeri sunucunun `.env` dosyasına ekle:

```bash
VOICE_URL=wss://PROJE.livekit.cloud
VOICE_API_KEY=...
VOICE_API_SECRET=...
```

Sonra `docker compose --profile public up -d` ile sunucuyu yeniden başlat. `VOICE_API_SECRET` parola gibidir;
onu bilen herkes ofise başkasının adıyla ses verebilir.

**Kendi sunucunda:** LiveKit'i UDP portlarını açabildiğin bir sunucuya
[kur](https://docs.livekit.io/transport/self-hosting/deployment/) ve aynı üç değeri ona göre yaz. Başka bir
değişiklik gerekmez.

**Kendi bilgisayarında geliştirirken:** `livekit-server --dev` çalıştır ve Offichat'i şu ayarlarla başlat:

```bash
Voice__Url=ws://localhost:7880 Voice__ApiKey=devkey Voice__ApiSecret=secret dotnet run --project Offichat.Api
```

# Protokol (sürüm 1)

İstemci önce HTTP ile giriş yapıp bir anahtar (token) alır, sonra bu anahtarla tek bir WebSocket açar.
Tipler `Offichat.Application/Protocol` içinde tanımlıdır; bu belge onların özetidir.

## HTTP

| İstek | Gövde | Başarılı yanıt |
| --- | --- | --- |
| `POST /api/auth/register` | `{username, password, displayName?}` | `201 {token, expiresAt, profile}` |
| `POST /api/auth/login` | `{username, password}` | `200 {token, expiresAt, profile}` |
| `POST /api/auth/logout` | `Authorization: Bearer <token>` başlığı | `204` |
| `GET /health` | | `200 Healthy` |

Hatalarda gövdede bir `code` alanı bulunur. Metni istemci kendi dilinde yazar:
`invalid_username`, `invalid_password`, `invalid_display_name`, `username_taken`,
`wrong_credentials`, `rate_limited`.

## WebSocket: `/ws`

Her mesaj bir JSON nesnesidir ve türü `t` alanındadır. Konumlar piksel cinsindendir.

### İstemciden sunucuya

| `t` | Alanlar | Not |
| --- | --- | --- |
| `hello` | `version`, `token` | İlk mesaj olmalı; 10 saniye içinde gelmezse bağlantı kapanır. |
| `move` | `x`, `y`, `facing`, `pose` | Saniyede en fazla 10 kez, yalnızca değişince. |
| `chat` | `scope`, `text`, `to?`, `channel?` | `scope`: `nearby`, `office`, `whisper`. `to` yalnızca fısıltıda, `channel` yalnızca `office` ile: yazı kanalının adı. Yoksa ilk kanala gider. |
| `presence` | `presence` | `available`, `busy`, `away`. |
| `profile` | `displayName`, `jobTitle`, `statusMessage`, `appearance` | Kalıcı olarak saklanır. `appearance`: `skin`, `hairStyle`, `hair`, `shirt`, `pants`, `outfit?`, `accessory?`; her biri istemcideki bir listenin sırasıdır (`model/look.gd`), son ikisi yoksa 0. |
| `emote` | `emote` | `wave`, `heart`, `laugh`, `thumbsUp`, `question`, `coffee`. |
| `voice` | `state` | `off`, `muted`, `live`, `deafened`. `off` durumundan çıkana `voicePass` gönderilir. |
| `call` | `to` | Birini arar; nerede olduğu fark etmez. Aramadayken bir kişiyi daha aramaya katar. |
| `answer` | `accept` | Gelen aramayı açar ya da reddeder. |
| `hangUp` | | Aramayı bitirir; henüz açılmamış olanı da. |
| `announce` | `on` | Yalnızca yöneticiler: açıkken sesli sohbetteki herkes duyar. |
| `reach` | `reach` | Sesin nereye kadar gider: `nearby`, `whisper`, `shout`, `room`, `office`, `channel`. |
| `channel` | `name` | Bu addaki kanala katılır (en fazla 20 karakter); boş ad kanaldan çıkarır. |
| `bubble` | `on` | Hemen yanındakilerle bir konuşma balonu açar ya da balondan çıkar. |
| `lockRoom` | `on` | İçinde bulunduğun özel odayı kilitler ya da açar. |
| `knock` | `room?`, `bubble?` | Kilitli odaya (bölge kimliği) ya da balona girmek ister; ikisinden biri. |
| `letIn` | `id`, `allow` | Kapıyı çalan kişiye cevap. |
| `raiseHand` | `on` | El kaldırır ya da indirir. |
| `lab` | `feature`, `on` | Yalnızca yöneticiler: denenen bir özelliği herkes için açar ya da kapatır. Adları: `whisper`, `shout`, `roomVoice`, `officeVoice`, `channels`, `groupCalls`, `bubbles`, `knocking`, `stage`, `raiseHand`. |
| `moderate` | `id`, `action` | Yalnızca yöneticiler: `mute`, `unmute`, `remove`. |
| `caption` | `text`, `final` | Söylediğinin yazıya dökülmüş hâli. `final` olana kadar her yenisi öncekinin yerine geçer. |
| `record` | `on` | Kayda başladın ya da bitirdin; herkes görür. |
| `shareScreen` | `on` | Ekranını paylaşmaya başladın ya da bitirdin; herkes görür (`sharing`). İzlemek için yine de seni duyabilmek gerekir. |
| `watchScreen` | `id?` | `id` kişisinin ekranını izliyorsun; `id` yoksa artık kimseninkini. Herkes görür (`watching`). |
| `allowRecording` | `id`, `allow` | `id` kaydında sesin olsun mu? İzin verene kadar olmaz. |
| `openTable`, `closeTable` | `table` | Yakındaki oyun masasını izler ya da bırakır. `table`: haritadaki nesnenin sırası. |
| `play` | `action`, `cell?`, `text?`, `points?`, `color?`, `size?`, `position?` | Açık masada: `sit`, `standUp`, `start`, `place` (`cell`), `draw` (`points`, `color`, `size`), `clear`, `guess` (`text`), `bat` (`position`). |
| `hand` | `hand` | Taş kağıt makas: `rock`, `paper`, `scissors`. Yakındaki tura katılır; yoksa etraftakilerle yeni bir tur başlatır. İlk seçim geçerlidir. |
| `ping` | `id` | Bağlantıyı ölçer. Kişiyi etkin saymaz. |

`facing`: `down`, `up`, `left`, `right`. `pose`: `idle`, `walk`, `sit`.

### Sunucudan istemciye

| `t` | Alanlar | Not |
| --- | --- | --- |
| `welcome` | `selfId`, `walkSpeed`, `nearbyRadius`, `map`, `players`, `history`, `voice`, `lab`, `lockedRooms`, `textChannels`, `walkTo?` | `hello` yanıtı. Yeniden bağlanınca her şeyin yerine geçer. `voice`: bu sunucuda ses var mı. `lab` ve `lockedRooms`: aşağıdaki `lab` ve `rooms` gibi. `textChannels`: yazı kanallarının adları. `walkTo: {x, y}`: kapıdan giren kişinin istemcisi onu bu kareye yürütür. |
| `joined` | `player`, `back` | Biri geldi. `back`: az önce bağlantısı kopmuştu, kaldığı yerden devam ediyor. |
| `player` | `player` | Birinin profili ya da durumu değişti. |
| `left` | `id`, `lost` | Biri gitti. `lost`: kendisi çıkmadı, bağlantısı koptu. |
| `moves` | `moves: [{id, x, y, facing, pose}]` | Saniyede en fazla 10 kez, hareket edenlerin hepsi birlikte. |
| `correct` | `x`, `y` | Hareket reddedildi; istemci bu konuma dönmeli. |
| `chat` | `from`, `name`, `scope`, `text`, `at`, `to?`, `channel?` | Gönderen de kendi mesajını buradan alır. `channel` yoksa mesaj ilk kanaldadır. |
| `emote` | `id`, `emote` | |
| `voicePass` | `url`, `token`, `key` | Ses sunucusuna (LiveKit) giriş izni. `key`: istemcilerin sesi ve görüntüyü şifrelediği anahtar. |
| `hearing` | `people: [{id, volume, pan}]`, `heardBy: [id]` | `people`: sesli sohbette duyabildiğin herkes; `heardBy`: seni duyabilenler. İstemci sesini yalnızca onlara verir. `volume` 0 ile 1 arasıdır; `pan` -1 (solunda) ile 1 (sağında) arasıdır. Önceki listelerin yerine geçer. |
| `call` | `state`, `with`, `people?`, `inviting?` | `with` ile aramanın durumu: `calling` (aradın), `ringing` (seni arıyor), `active`, `ended`. `active` iken `people` aramadaki diğer herkes, `inviting` aramaya kattığın ve henüz açmamış kişidir. |
| `lab` | `on` | Açık olan denenen özellikler. Önceki listenin yerine geçer. |
| `rooms` | `locked` | Kilitli odaların bölge kimlikleri. Önceki listenin yerine geçer. |
| `knock` | `id`, `room?`, `bubble?` | Biri bulunduğun odaya ya da balona girmek istiyor. |
| `knockEnded` | `id`, `allowed`, `room?` | Kapıyı çalana ve sorulanlara: cevap verildi, süre doldu ya da kişi gitti. |
| `caption` | `id`, `text`, `final` | Duyduğun birinin söylediği, yazıyla. |
| `recordingAllowed` | `id`, `allow` | Kaydında bu kişinin sesi olabilir mi? |
| `game` | `table`, `game` | Açık masadaki oyunun son hâli. |
| `gameEvent` | `table`, `event` | Oyunda olan ve `game` içinde olmayan şeyler: `line`, `clear`, `guess`, `frame`. |
| `gameClosed` | `table` | Masa artık açık değil (kapattın ya da uzaklaştın). |
| `handRound` | `by`, `chosen: [id]`, `secondsLeft` | `by` kişisinin başlattığı, katılabileceğin taş kağıt makas turu. Biri seçim yaptıkça yeniden gelir; ne seçtiği gizli kalır. |
| `handRoundClosed` | | Turdan uzaklaştın ya da tur sonuçsuz bitti. |
| `handResult` | `by`, `hands: [{id, hand, outcome}]` | Tur bitti. `outcome`: `win`, `lose`, `draw`. Oyuncuların yakınındaki herkese gider. |
| `error` | `code` | `rate_limited`, `invalid_message`, `invalid_profile`, `message_too_long`, `player_offline`, `voice_unavailable`, `person_busy`, `call_declined`, `call_missed`, `nobody_near`, `nobody_played`, `not_allowed`. |
| `pong` | `id`, `queued`, `server: {uptime, messagesIn, messagesOut, bytesIn, bytesOut}` | `ping` yanıtı. `queued`: bu istemciye gönderilmeyi bekleyen mesaj sayısı. `server`: sunucu açıldığından beri bütün istemcilerin toplamı; `uptime` saniyedir. |

### Kapanış kodları

| Kod | Anlamı | İstemci ne yapmalı |
| --- | --- | --- |
| 4001 | Anahtar geçersiz | Giriş ekranına dön |
| 4002 | Protokol sürümü desteklenmiyor | Güncelleme iste |
| 4003 | Hesap başka cihazda açıldı | Giriş ekranına dön, yeniden bağlanma |
| 4004 | İstemci mesajlara yetişemedi | Yeniden bağlan |
| 4005 | Bir yönetici ofisten çıkardı | Giriş ekranına dön, yeniden bağlanma |
| diğer | Ağ sorunu ya da sunucu kapanışı | Artan aralıklarla yeniden bağlan |

## Kim kimi duyar?

- **Özel oda** (`zones[].private`): `nearby` mesajları yalnızca aynı odadakiler duyar.
- **Özel odaların dışı**: `nearbyRadius` içindeki, özel odada olmayan herkes duyar.
- **Ses** aynı kurala uyar ve uzaklaştıkça kısılır. Yalnızca sesli sohbete katılanlar duyar ve duyulur. Ayrıntılar: [voice.md](voice.md).
- **`office`**: çevrimiçi herkes. Yalnızca bu mesajlar veritabanına yazılır.
- **`whisper`**: yalnızca alıcı ve gönderen.

## Kapı

Haritada `arrivals` varsa herkes dışarıda, `spawns` noktalarından birinde belirir. İstemcisi onu `walkTo` karesine
yürütür: en son bulunduğu yere ya da girişe. Bu yürüyüş diğer hareketlerden farksızdır, yani herkes görür.
Bağlantısı kopan kişi bir dakika içinde dönerse kaldığı yerden devam eder (`Office:BackInPlaceWithin`).
Biri gidince sunucu onu hemen unutur; kapıdan yürüyüp çıkmasını istemciler kendileri çizer.

## Yazı kanalları

`office` mesajları bir yazı kanalına gider. Kanallar `.env` dosyasında belirlenir:
`TEXT_CHANNELS=genel, tasarım, kahve-molası`. Her ad en fazla 19 karakterdir. Kanallardan önce yazılanlar ilk kanaldadır.

## Taş kağıt makas

Masası yoktur; ofisin her yerinde oynanır. Bir tur, başlatanın yakınındaki (yukarıdaki kurala göre) herkese
sorulur; meşgul olanlara sorulmaz ama isterlerse katılabilirler. Tur, sorulan müsait herkes seçince ya da 10 saniye
dolunca biter. İkiden çok kişi de aynı anda oynar: ortada yalnızca iki çeşit el varsa güçlü eli seçen herkes
kazanır; tek çeşit ya da üç çeşit varsa berabere biter.

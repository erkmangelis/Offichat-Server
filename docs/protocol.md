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
| `chat` | `scope`, `text`, `to?` | `scope`: `nearby`, `office`, `whisper`. `to` yalnızca fısıltıda. |
| `presence` | `presence` | `available`, `busy`, `away`. |
| `profile` | `displayName`, `jobTitle`, `statusMessage`, `appearance` | Kalıcı olarak saklanır. |
| `emote` | `emote` | `wave`, `heart`, `laugh`, `thumbsUp`, `question`, `coffee`. |
| `voice` | `state` | `off`, `muted`, `live`, `deafened`. `off` durumundan çıkana `voicePass` gönderilir. |
| `ping` | `id` | Bağlantıyı ölçer. Kişiyi etkin saymaz. |

`facing`: `down`, `up`, `left`, `right`. `pose`: `idle`, `walk`, `sit`.

### Sunucudan istemciye

| `t` | Alanlar | Not |
| --- | --- | --- |
| `welcome` | `selfId`, `walkSpeed`, `nearbyRadius`, `map`, `players`, `history`, `voice` | `hello` yanıtı. Yeniden bağlanınca her şeyin yerine geçer. `voice`: bu sunucuda ses var mı. |
| `joined`, `player` | `player` | Biri geldi; birinin profili ya da durumu değişti. |
| `left` | `id` | |
| `moves` | `moves: [{id, x, y, facing, pose}]` | Saniyede en fazla 10 kez, hareket edenlerin hepsi birlikte. |
| `correct` | `x`, `y` | Hareket reddedildi; istemci bu konuma dönmeli. |
| `chat` | `from`, `name`, `scope`, `text`, `at`, `to?` | Gönderen de kendi mesajını buradan alır. |
| `emote` | `id`, `emote` | |
| `voicePass` | `url`, `token` | Ses sunucusuna (LiveKit) giriş izni. |
| `hearing` | `people: [{id, volume, pan}]` | Sesli sohbette duyabildiğin ve seni duyabilen herkes; `volume` 0 ile 1 arasıdır; `pan` -1 (solunda) ile 1 (sağında) arasıdır. Önceki listenin yerine geçer. |
| `error` | `code` | `rate_limited`, `invalid_message`, `invalid_profile`, `message_too_long`, `player_offline`, `voice_unavailable`. |
| `pong` | `id`, `queued`, `server: {uptime, messagesIn, messagesOut, bytesIn, bytesOut}` | `ping` yanıtı. `queued`: bu istemciye gönderilmeyi bekleyen mesaj sayısı. `server`: sunucu açıldığından beri bütün istemcilerin toplamı; `uptime` saniyedir. |

### Kapanış kodları

| Kod | Anlamı | İstemci ne yapmalı |
| --- | --- | --- |
| 4001 | Anahtar geçersiz | Giriş ekranına dön |
| 4002 | Protokol sürümü desteklenmiyor | Güncelleme iste |
| 4003 | Hesap başka cihazda açıldı | Giriş ekranına dön, yeniden bağlanma |
| 4004 | İstemci mesajlara yetişemedi | Yeniden bağlan |
| diğer | Ağ sorunu ya da sunucu kapanışı | Artan aralıklarla yeniden bağlan |

## Kim kimi duyar?

- **Özel oda** (`zones[].private`): `nearby` mesajları yalnızca aynı odadakiler duyar.
- **Özel odaların dışı**: `nearbyRadius` içindeki, özel odada olmayan herkes duyar.
- **Ses** aynı kurala uyar ve uzaklaştıkça kısılır. Yalnızca sesli sohbete katılanlar duyar ve duyulur. Ayrıntılar: [voice.md](voice.md).
- **`office`**: çevrimiçi herkes. Yalnızca bu mesajlar veritabanına yazılır.
- **`whisper`**: yalnızca alıcı ve gönderen.

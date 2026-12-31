# Offichat Server

Offichat, nerede durduğunun seni kimin duyduğunu belirlediği sanal bir ofistir. Bu depo sunucusudur;
istemci [Offichat-Client](https://github.com/erkmangelis/Offichat-Client) deposundadır.

.NET 10, ASP.NET Core, EF Core ve PostgreSQL kullanır.

## Çalıştırma

PostgreSQL ile yerelde (varsayılan bağlantı `Offichat.Api/appsettings.Development.json` içinde):

```bash
dotnet run --project Offichat.Api
```

Docker ile:

```bash
echo "POSTGRES_PASSWORD=$(openssl rand -hex 24)" > .env
mkdir -p web backups
docker compose up --build
```

Sunucu `http://localhost:9000` adresinde açılır ve veritabanı tablolarını kendisi oluşturup günceller.

## Testler

```bash
dotnet test
```

Testler gerçek bir PostgreSQL sunucusunda geçici bir veritabanı oluşturur ve sonunda siler. Yereldeki
`postgres` / `12345` dışında bir sunucu için `OFFICHAT_TEST_DB` ortam değişkenine bağlantı bilgisini yaz.

## Yapı

| Proje | Görevi |
| --- | --- |
| `Offichat.Domain` | Veritabanı varlıkları |
| `Offichat.Application` | Ofisin kuralları (`OfficeWorld`), harita ve mesaj tipleri |
| `Offichat.Infrastructure` | EF Core, hesaplar, sohbet geçmişi |
| `Offichat.Api` | HTTP uçları, WebSocket bağlantıları, ayarlar |
| `Offichat.Tests` | Birim ve uçtan uca testler |

Mesajların listesi [docs/protocol.md](docs/protocol.md) içindedir.

## Ofis haritası

Harita `Offichat.Api/Maps/office.json` dosyasıdır. Sunucu hareketleri bu haritaya göre denetler ve haritayı
istemcilere gönderir; bu yüzden düzeni değiştirmek için istemciyi güncellemek gerekmez. `rows` içinde
`#` duvardır; `.` `,` `:` `;` zemin türleridir. Testler her odaya ve koltuğa ulaşılabildiğini denetler.

## Yayına alma

- **Raspberry Pi veya kendi sunucun:** [docs/raspberry-pi.md](docs/raspberry-pi.md) HTTPS, alan adı,
  yedekler ve güncellemeyi adım adım anlatır.
- **TLS:** Şifreler ve sohbet şifresiz gitmemeli. `compose.yaml` bunu Cloudflare Tunnel ile yapar. Başka bir
  ters vekil kullanırsan WebSocket'i iletmeli ve ziyaretçinin adresini `X-Forwarded-For` ile göndermeli;
  giriş denemesi sınırı bu adrese göre sayar.
- **Tarayıcı istemcisi:** Compose, `web/` klasöründeki web çıktısını `/` adresinde yayınlar.
- **Sesli sohbet:** Kapalı gelir; [docs/voice.md](docs/voice.md) nasıl açılacağını anlatır.
- **Ayarlar:** `appsettings.json` içindeki her değer ortam değişkeniyle değiştirilebilir, örneğin
  `ConnectionStrings__DefaultConnection` veya `Office__AwayAfter`.
- **Tek kopya:** Kimin nerede olduğu bellekte tutulur, bu yüzden aynı anda yalnızca bir sunucu çalıştır.
- **Gizlilik:** Yalnızca tüm ofise yazılan mesajlar saklanır; yakındakilere yazılanlar ve
  fısıltılar saklanmaz. Sesli sohbet kaydedilmez.

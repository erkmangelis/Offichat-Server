# Raspberry Pi'de yayınlama

Bu yol evdeki bir Raspberry Pi'yi kendi alan adında HTTPS ile yayınlar. Modemde port açmak gerekmez:
Pi, Cloudflare Tunnel ile dışarıya kendisi bağlanır; ev IP adresin de görünmez. Aynı adımlar başka bir
Linux sunucusunda da geçerlidir.

## Gerekenler

- 64 bit işletim sistemi kurulu bir Raspberry Pi 4 veya 5. `uname -m` çıktısı `aarch64` olmalı.
- [Docker](https://docs.docker.com/engine/install/) ve Compose eklentisi.
- Cloudflare hesabına eklenmiş bir alan adı. Başka yerden aldıysan ad sunucularını Cloudflare'e yönlendir.

Mümkünse veritabanını SD kart yerine USB SSD üzerinde tut; SD kartlar sürekli yazmada daha çabuk bozulur.

## 1. Kur

```bash
git clone https://github.com/erkmangelis/Offichat-Server.git
cd Offichat-Server
echo "POSTGRES_PASSWORD=$(openssl rand -hex 24)" > .env
chmod 600 .env
mkdir -p web backups
```

İstemcinin web çıktısını (`index.html` ve yanındaki dosyalar) `web/` klasörüne kopyala. Çıktıyı Godot'da
*Proje > Dışa Aktar > Web* ile üretebilirsin.

```bash
docker compose up -d --build
curl http://localhost:9000/health
```

İlk derleme Pi'de birkaç dakika sürebilir. Son komut `Healthy` yazmalı.

## 2. Alan adına bağla

1. Cloudflare panelinde **Networking > Tunnels > Create Tunnel** ile bir tünel oluştur.
2. Gösterilen kurulum komutunun içindeki uzun anahtarı kopyala. Komutu çalıştırma; tüneli Compose başlatacak.
3. Anahtarı `.env` dosyasına ekle: `TUNNEL_TOKEN=...`. Bu anahtar parola gibidir, kimseyle paylaşma.
4. Tüneli başlat:

   ```bash
   docker compose --profile public up -d
   ```

5. Tünel **Healthy** olunca **Routes > Add route > Published application** seç. Alan adını yaz (örneğin
   `ofis.example.com`) ve **Service URL** olarak `http://server:9000` gir.

Artık herkes `https://ofis.example.com` adresinden tarayıcıyla girebilir. Masaüstü istemcisi için:
`-- --server=https://ofis.example.com`

## Güncelleme

```bash
git pull
docker compose --profile public up -d --build
```

Yeni bir web çıktısı varsa `web/` klasöründeki dosyaları değiştirmen yeterli. Kullanıcılar kısa bir kopmadan
sonra kendiliğinden yeniden bağlanır.

## Yedekler

Veritabanı her gün `backups/` klasörüne yedeklenir ve 14 gün saklanır. Bu yedekler Pi'nin kendisindedir;
Pi veya diski bozulursa onlar da gider. Klasörü düzenli olarak başka bir yere kopyala.

Bir yedeğe dönmek, o andan sonraki her şeyi siler:

```bash
docker compose stop server
docker compose exec -T db pg_restore -U postgres -d Offichat --clean --if-exists < backups/DOSYA.dump
docker compose start server
```

## Sorun olursa

```bash
docker compose --profile public ps
docker compose logs --tail 50 server tunnel
```

## Başka bir sunucuya taşıma

Yeni makinede 1. adımı yap, son yedeği geri yükle ve `.env` içindeki `TUNNEL_TOKEN` değerini oraya taşı.
Eski makinede `docker compose --profile public down` çalıştır. Adres değişmez.

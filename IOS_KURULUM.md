# NetPulse iPhone (iOS) Kurulum Rehberi — Mac Olmadan!

Bu rehberle **Mac veya Xcode olmadan**, ücretsiz **GitHub Actions** kullanarak `NetPulse.ipa` dosyasını üretip Windows bilgisayarından **Sideloadly** (veya **AltStore**) ile kendi iPhone'una yükleyebilirsin.

---

## Adım 1: Projeyi GitHub'a Yükle
1. [github.com](https://github.com) üzerinde ücretsiz bir hesap aç (yoksa) ve **New repository** de.
2. Repo adı olarak `NetPulse` yaz, **Public** veya **Private** seçip **Create repository**'ye bas.
3. Bu klasördeki **tüm dosyaları** (`.github` klasörü dahil!) repoya yükle:
   - En kolay yol: [GitHub Desktop](https://desktop.github.com/) veya terminalde:
     ```bash
     git init
     git add .
     git commit -m "NetPulse iOS hazir"
     git branch -M main
     git remote add origin https://github.com/KULLANICI_ADIN/NetPulse.git
     git push -u origin main
     ```

---

## Adım 2: Buluttaki Mac ile `NetPulse.ipa` Üret
1. GitHub'da repodaki **Actions** sekmesine gir.
2. Sol tarafta **Build NetPulse iOS (.ipa)** iş akışını göreceksin (push yapınca otomatik başlar; başlamazsa **Run workflow** düğmesine bas).
3. Yaklaşık **3–6 dakika** içinde yeşil tik ✓ çıkınca işin içine gir.
4. En alttaki **Artifacts** bölümünden **`NetPulse-iOS-IPA`** dosyasına tıklayıp indir ve ZIP'ten çıkar → içinden **`NetPulse.ipa`** çıkacak.

---

## Adım 3: Windows'tan iPhone'una Yükle (Sideloadly)
1. Windows'a [Sideloadly](https://sideloadly.io/) indir ve kur (iTunes yüklü değilse Apple'ın sitesinden masaüstü sürümünü kur).
2. iPhone'unu **USB kablosuyla** bilgisayara bağla ve telefonda **"Bu Bilgisayara Güven"** de.
3. **Sideloadly**'yi aç:
   - **`IPA`** kutusuna indirdiğin **`NetPulse.ipa`** dosyasını sürükle.
   - **`Apple Account`** kısmına **kendi ücretsiz Apple ID e-postanı** yaz.
   - **`Start`** düğmesine bas (şifreni / 2FA kodunu isteyebilir).
4. Kurulum bitince iPhone'da:
   - **Ayarlar → Genel → VPN ve Aygıt Yönetimi** → Apple ID profiline gir → **Güven** de.
   - **Ayarlar → Gizlilik ve Güvenlik → Geliştirici Modu** kapalıysa açıp telefonu yeniden başlat.
5. Ana ekrandaki **NetPulse** ikonuna dokunup hız testini başlat!

> **Not:** Ücretsiz Apple ID ile yüklenen uygulamalar **7 gün** geçerlidir. Süre dolduğunda Sideloadly'den (veya Wi-Fi üzerinden AltStore / SideStore ile) tek tıkla yenileyebilirsin.

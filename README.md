# NetPulse — İnternet Hız Testi

Windows (`.exe`) ve macOS (`.app`) için **.NET 10 + Avalonia UI** ile geliştirilmiş modern, stabil ve hızlı bir internet hız testi uygulaması.

## Özellikler
- **Sıralı & doğru ölçüm:** Önce **Ping / Jitter**, ardından **Download (İndirme)**, sonrasında **Upload (Yükleme)**.
- **Yüksek doğruluk:** Cloudflare Speed Test uç noktaları (`speed.cloudflare.com`), 4 paralel akış, TCP slow-start ısınma filtresi ve kayan pencere (moving average) hız hesaplaması.
- **Modern arayüz:** Koyu tema, animasyonlu hız kadranı (0–1000+ Mbps dinamik ölçek), canlı alan grafiği ve ilerleme göstergesi.
- **Ölçüm geçmişi:** Son 25 test yerel olarak kaydedilir (`%AppData%\NetPulse\history.json` / `~/Library/Application Support/NetPulse/history.json`).
- **Ağ bilgisi:** Otomatik sunucu, ISS ve IP tespiti.
- **Tek tıkla kopyalama:** Test sonucunu panoya kopyalama.

## Windows (`.exe`) Derleme
```powershell
.\build-windows.ps1
```
Çıktı: `dist\windows-x64\NetPulse.exe`

## macOS (`.app`) Derleme
macOS üzerinde (veya GitHub Actions macOS runner ile):
```bash
chmod +x build-macos.sh
./build-macos.sh arm64   # Apple Silicon (M1/M2/M3/M4)
./build-macos.sh x64     # Intel Mac
```
Çıktı: `dist/osx-arm64/NetPulse.app` (veya `dist/osx-x64/NetPulse.app`)

> **Not:** İlk açılışta macOS imzasız uygulama uyarısı verirse Sağ Tık → **Aç** seçeneğini kullanabilir veya Terminal'de `xattr -cr NetPulse.app` çalıştırabilirsiniz.

## Geliştirme Modunda Çalıştırma
```bash
dotnet run
```

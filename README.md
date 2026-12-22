<p align="center"><img src="docs/img/banner.png" width="830" alt="Dertop: Masaüstünü tek tuşla topla. Tidy your desktop with one button."></p>

<p align="center">
  <a href="#türkçe"><b>Türkçe</b></a> &nbsp;·&nbsp;
  <a href="#english"><b>English</b></a> &nbsp;·&nbsp;
  <a href="https://github.com/mustafasrl/Dertop/releases/latest"><b>İndir / Download</b></a>
</p>

## Türkçe

<img align="right" src="docs/img/dertop-tr.gif" width="330" alt="Dertop 42 dosyayı klasörlere ayırıyor">

**Tek tuşa bas, dağınık dosyalar türüne göre klasörlere girsin.** Beğenmezsen Geri Al her dosyayı eski yerine koyar, masaüstü simgeleri de durdukları noktaya döner.

- **Küçük ve sade:** Tek bir `.exe`. Kurulum yok, ayarlar sayfası yok.
- **İstediğin yer:** Masaüstü, İndirilenler ya da seçtiğin bir klasör.
- **Sağlam Geri Al:** Uygulamayı kapatsan ya da işlem yarıda kesilse bile çalışır.
- **Hızlı erişim:** Sonuçtaki bir satıra tıkla, o klasör açılsın.
- **İki dil:** Dünya simgesiyle Türkçe ve İngilizce arasında geç.
- **Sana özel:** İnternete bağlanmaz, veri toplamaz, yönetici izni istemez.

<br clear="both">

### Ne nereye gider?

<img src="docs/img/folders-tr.png" width="830" alt="Resimler, PDF, Belgeler, Videolar, Sesler, Arşivler, Kısayollar, Kurulumlar ve Diğer klasörleri">

### Dosyaların güvende

- Hiçbir dosyayı silmez, üzerine yazmaz. İkinci `rapor.pdf`, `rapor (2).pdf` olur.
- Klasörlere, gizli dosyalara, betiklere ve yarım inen dosyalara dokunmaz.
- `.exe` dosyaları yerinde kalır. Yalnızca İndirilenler'de Kurulumlar klasörüne gider.
- Windows, program ve proje klasörlerini düzenlemez, çünkü bozulabilirler.

### İndir

`Dertop.exe` dosyasını [son sürüm sayfasından](https://github.com/mustafasrl/Dertop/releases/latest) indir ve aç. Windows 11 ya da Windows 10 (1903 ve sonrası) gerekir.

Dertop henüz dijital olarak imzalı değil, bu yüzden Windows seni uyarabilir:

- **"Windows bilgisayarınızı korudu":** İndirdiğin dosyaya güveniyorsan *Ek bilgi*, sonra *Yine de çalıştır*.
- **Akıllı Uygulama Denetimi:** Açıksa Dertop'u engelleyebilir ve [tek bir uygulamaya izin verilemez](https://support.microsoft.com/kb/5008908). Yalnızca Dertop için bu korumayı kapatma. İmzalı sürüm planlanıyor.

Dosyayı GitHub bu kaynak koddan derler, SHA-256 özeti sürüm sayfasında yazar.

## English

<img align="right" src="docs/img/dertop-en.gif" width="330" alt="Dertop sorting 42 files into folders">

**Press one button and loose files go into folders by type.** Not happy? Undo puts every file back, and desktop icons return to the spot where they stood.

- **Small and simple:** One `.exe`. No installation, no settings page.
- **Any place:** The desktop, Downloads or a folder you choose.
- **Solid Undo:** Works after you close the app, or if a run was interrupted.
- **Quick access:** Click a row of the result to open that folder.
- **Two languages:** Switch between English and Turkish with the globe icon.
- **Private:** No internet connection, no telemetry, no administrator rights.

<br clear="both">

### What goes where?

<img src="docs/img/folders-en.png" width="830" alt="The Pictures, PDF, Documents, Videos, Audio, Archives, Shortcuts, Installers and Other folders">

### Your files are safe

- It never deletes or overwrites a file. A second `report.pdf` becomes `report (2).pdf`.
- It leaves folders, hidden files, scripts and unfinished downloads alone.
- `.exe` files stay where they are, except in Downloads, where they go to Installers.
- It refuses Windows, program and project folders, which could stop working.

### Download

Get `Dertop.exe` from the [latest release](https://github.com/mustafasrl/Dertop/releases/latest) and open it. It needs Windows 11, or Windows 10 version 1903 or later.

Dertop is not code-signed yet, so Windows may warn you:

- **"Windows protected your PC":** choose *More info*, then *Run anyway*, if you trust the download.
- **Smart App Control:** if it is on, it may block Dertop, and it [has no exception for a single app](https://support.microsoft.com/kb/5008908). Please do not turn it off just for Dertop. A signed version is planned.

GitHub builds the file from this source, and the release page lists its SHA-256.

## Build / Derleme

You need Windows and the [.NET SDK](https://dotnet.microsoft.com/download) 8 or later. / Windows ve .NET SDK 8 ya da sonrası gerekir.

```
dotnet test tests/Dertop.Tests
dotnet build src/Dertop -c Release
```

Debug builds never touch your real folders: they work only in the folder named by `DERTOP_TEST_ROOT`. / Debug sürümü gerçek klasörlerine dokunmaz, yalnızca `DERTOP_TEST_ROOT` klasöründe çalışır.

[MIT License](LICENSE)

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using StajEvrakSistemi.Services;
using StajEvrakSistemi.Services.GoogleForm;
using StajEvrakSistemi.Services.Ek17;
using StajEvrakSistemi.Services.Ocr;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.ViewModels;

namespace StajEvrakSistemi.Controllers;

[Authorize(Roles = "Admin")]
public class AdminBasvuruController : Controller
{
    private readonly StajDbContext _db;
    private readonly GoogleFormAktarimServisi _googleFormAktarim;
    private readonly BasvuruBilgiToplayici _bilgiToplayici;

    public AdminBasvuruController(
        StajDbContext db,
        GoogleFormAktarimServisi googleFormAktarim,
        BasvuruBilgiToplayici bilgiToplayici)
    {
        _db = db;
        _googleFormAktarim = googleFormAktarim;
        _bilgiToplayici = bilgiToplayici;
    }

    [HttpGet]
    public async Task<IActionResult> Index(BasvuruFiltre filtre)
    {
        // Tamamlanan başvurular ayrı sekmede listelenir (şartname 4.2), burada gösterilmez.
        var sorgu = _db.Basvurular
            .AsNoTracking()
            .Include(b => b.OgrenciKaydi)
            .Where(b => b.Durum != BasvuruDurumu.Tamamlandi);

        // Durum / öğrenci / tarih / bölüm filtreleri (varsa) sorguya eklenir.
        var basvurular = await FiltreUygula(sorgu, filtre)
            .OrderByDescending(b => b.OlusturulmaUtc)
            .ToListAsync();

        await FiltreFormunuHazirla(filtre, durumSecilebilir: true);
        return View(basvurular);
    }

    // "Tamamlandı" sekmesi (şartname 4.2 ve 4.7): tamamlanan başvurular burada listelenir.
    // Bu başvurular öğrenci tarafından değiştirilemez; belge değiştirme/silme yalnızca admin içindir.
    [HttpGet]
    public async Task<IActionResult> Tamamlananlar(BasvuruFiltre filtre)
    {
        // Bu sekmede durum zaten hep "Tamamlandı"dır; durum filtresi kullanılmaz.
        filtre.Durum = null;

        var sorgu = _db.Basvurular
            .AsNoTracking()
            .Include(b => b.OgrenciKaydi)
            .Where(b => b.Durum == BasvuruDurumu.Tamamlandi);

        var basvurular = await FiltreUygula(sorgu, filtre)
            .OrderByDescending(b => b.OlusturulmaUtc)
            .ToListAsync();

        await FiltreFormunuHazirla(filtre, durumSecilebilir: false);
        return View(basvurular);
    }

    // Girilen filtre alanlarını sırayla sorguya ekler. Boş alan filtreye katılmaz.
    // Sorgu veritabanında (SQLite) çalışır; burada liste çekilmez, yalnızca Where eklenir.
    private static IQueryable<Basvuru> FiltreUygula(IQueryable<Basvuru> sorgu, BasvuruFiltre f)
    {
        // 1) Durum
        if (f.Durum is not null)
        {
            sorgu = sorgu.Where(b => b.Durum == f.Durum);
        }

        // 2) Öğrenci: numara ya da ad-soyadın herhangi bir parçası.
        //    Not: SQLite LIKE yalnızca ASCII harflerde büyük/küçük harf ayırmaz.
        if (!string.IsNullOrWhiteSpace(f.Ogrenci))
        {
            var kalip = $"%{f.Ogrenci.Trim()}%";
            sorgu = sorgu.Where(b =>
                EF.Functions.Like(b.OgrenciKaydi.OgrenciNo, kalip) ||
                EF.Functions.Like(b.OgrenciKaydi.AdSoyad, kalip));
        }

        // 3) Tarih aralığı. Veritabanında tarih UTC tutulur; formdaki gün yerel saate göre
        //    girildiği için UTC'ye çevrilir. Bitiş günü dahil olsun diye ertesi günün
        //    başlangıcından küçük olanlar alınır.
        if (f.BaslangicTarihi is not null)
        {
            var baslangicUtc = DateTime.SpecifyKind(f.BaslangicTarihi.Value.Date, DateTimeKind.Local)
                .ToUniversalTime();
            sorgu = sorgu.Where(b => b.OlusturulmaUtc >= baslangicUtc);
        }
        if (f.BitisTarihi is not null)
        {
            var bitisUtc = DateTime.SpecifyKind(f.BitisTarihi.Value.Date.AddDays(1), DateTimeKind.Local)
                .ToUniversalTime();
            sorgu = sorgu.Where(b => b.OlusturulmaUtc < bitisUtc);
        }

        // 4) Bölüm: listeden seçildiği için tam eşleşme aranır.
        if (!string.IsNullOrWhiteSpace(f.Bolum))
        {
            sorgu = sorgu.Where(b => b.OgrenciKaydi.Bolum == f.Bolum);
        }

        return sorgu;
    }

    // Filtre formunun ihtiyaç duyduğu verileri görünüme taşır: seçili filtre değerleri,
    // bölüm listesi ve durum kutusunun gösterilip gösterilmeyeceği.
    private async Task FiltreFormunuHazirla(BasvuruFiltre filtre, bool durumSecilebilir)
    {
        ViewData["Filtre"] = filtre;
        ViewData["DurumSecilebilir"] = durumSecilebilir;
        ViewData["Bolumler"] = await _db.OgrenciKayitlari
            .AsNoTracking()
            .Select(o => o.Bolum)
            .Distinct()
            .OrderBy(b => b)
            .ToListAsync();
    }

    // Seçilen TAMAMLANMIŞ başvurulardan Ek-17 Excel dosyasını üretip indirtir (şartname 4.7).
    // Durum kontrolü sunucuda yapılır: formdan Tamamlandı olmayan bir numara gelse bile listeye girmez.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ek17Uret(
        int[]? secilenler, string? duzenleyenAdSoyad, string? telefon)
    {
        if (secilenler is null || secilenler.Length == 0)
        {
            TempData["Hata"] = "Ek-17 için en az bir tamamlanmış başvuru seçin.";
            return RedirectToAction(nameof(Tamamlananlar));
        }

        var basvurular = await _db.Basvurular
            .AsNoTracking()
            .Include(b => b.OgrenciKaydi)
            .Include(b => b.Dosyalar)
            .Where(b => secilenler.Contains(b.Id) && b.Durum == BasvuruDurumu.Tamamlandi)
            .OrderBy(b => b.Id)
            .ToListAsync();

        if (basvurular.Count == 0)
        {
            TempData["Hata"] = "Seçilen başvurular tamamlanmış değil.";
            return RedirectToAction(nameof(Tamamlananlar));
        }

        var satirlar = new List<Ek17Satiri>();
        var bolumler = new List<string?>();
        var ogretimYillari = new List<string?>();

        foreach (var basvuru in basvurular)
        {
            var bilgi = await _bilgiToplayici.ToplaAsync(basvuru, HttpContext.RequestAborted);

            satirlar.Add(Ek17Uretici.SatirOlustur(bilgi));
            bolumler.Add(bilgi.GetValueOrDefault(Ek16AlanAdlari.Bolum));
            ogretimYillari.Add(bilgi.GetValueOrDefault(Ek16AlanAdlari.OgretimYili));
        }

        byte[] icerik = Ek17Uretici.Uret(
            satirlar,
            Ek17Uretici.BolumMetni(bolumler),
            Ek17Uretici.DonemMetni(ogretimYillari),
            duzenleyenAdSoyad?.Trim() ?? "",
            telefon?.Trim() ?? "",
            DateTime.Now);

        return File(
            icerik,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"Ek-17_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }
     [HttpGet]
public async Task<IActionResult> Belge(
    int id, [FromServices] IWebHostEnvironment ortam)
{
    var dosya = await _db.BasvuruDosyalari
        .AsNoTracking()
        .Include(d => d.Basvuru)
        .ThenInclude(b => b.OgrenciKaydi)
        .Where(d => d.BasvuruId == id)
        .OrderByDescending(d => d.Id)
        .FirstOrDefaultAsync();

    if (dosya is null)
    {
        TempData["Hata"] = "Bu başvuruya ait belge bulunamadı.";
        return RedirectToAction(nameof(Index));
    }

    ViewData["BasvuruId"] = id;
    ViewData["DosyaAdi"] = dosya.OrijinalDosyaAdi;
    ViewData["DosyaId"] = dosya.Id;
    ViewData["BelgeYonetilebilir"] =
    dosya.Basvuru.Durum == BasvuruDurumu.Tamamlandi;

    var belge = new Dictionary<string, string>();
    try
    {
        string yol = Path.Combine(
            ortam.ContentRootPath, "App_Data", "Evraklar", dosya.DepolamaAnahtari);
        belge = await Ek16BelgeOkuyucu.OkuOcrIleAsync(yol);
    }
    catch (Exception hata) when (
        hata is IOException or UnauthorizedAccessException
        or InvalidDataException or System.Xml.XmlException
        or UglyToad.PdfPig.Core.PdfDocumentFormatException)
    {
        ViewData["OkumaMesaji"] = "Belge okunamadı.";
    }

    if (belge.Count == 0)
    {
        ViewData["OkumaMesaji"] ??= "Belgeden karşılaştırılabilir alan okunamadı.";
    }

    var form = dosya.FormBilgileriJson is string json
        ? JsonSerializer.Deserialize<Ek16BasvuruBilgileri>(json)
        : null;
    var ogrenci = dosya.Basvuru.OgrenciKaydi;

    return View(new[]
    {
        Satir("Ad Soyad", form?.AdSoyad, ogrenci.AdSoyad),
        Satir("E-posta", form?.Eposta, ogrenci.Eposta),
        Satir("Telefon", form?.Telefon, ogrenci.Telefon),
        Satir("Öğrenci No", null, ogrenci.OgrenciNo),
        Satir("Kimlik Numarası", form?.KimlikNo, ogrenci.KimlikNo)
    });

      AdminBelgeSatiri Satir(string alan, string? formDegeri, string? csv)
    {
        string? okunan = belge.GetValueOrDefault(alan);
        string sol = okunan?.Trim() ?? "";
        string sag = csv?.Trim() ?? "";

        if (alan == "Telefon")
        {
            sol = new string(sol.Where(char.IsDigit).ToArray());
            sag = new string(sag.Where(char.IsDigit).ToArray());
        }

        string sonuc = sol.Length == 0 || sag.Length == 0
            ? "Veri eksik"
            : string.Equals(sol, sag, StringComparison.OrdinalIgnoreCase)
                ? "Uyumlu"
                : "Uyuşmuyor";

        return new AdminBelgeSatiri(alan, okunan, formDegeri, csv, sonuc);
    }
}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> IncelemeyeAl(int id)
        => DurumuGuncelle(id, BasvuruDurumu.Inceleniyor);
     [HttpPost]
[ValidateAntiForgeryToken]
[RequestSizeLimit(11 * 1024 * 1024)]
public async Task<IActionResult> BelgeDegistir(
    int id, int dosyaId, IFormFile? yeniDosya,
    [FromServices] IWebHostEnvironment ortam,
    [FromServices] ILogger<AdminBasvuruController> logger)
{
    var dosya = await SonTamamlanmisDosya(id);
    if (dosya is null || dosya.Id != dosyaId)
    {
        return Conflict("Bu başvurunun belgesi artık düzenlenemiyor.");
    }

    if (yeniDosya is null || yeniDosya.Length == 0 ||
        yeniDosya.Length > 10 * 1024 * 1024)
    {
        return BelgeIslemHatasi(id, "En fazla 10 MB boyutunda, boş olmayan bir dosya seçin.");
    }

    string ad = Path.GetFileName(yeniDosya.FileName.Replace('\\', '/'));
    string uzanti = Path.GetExtension(ad).ToLowerInvariant();
    using (var akim = yeniDosya.OpenReadStream())
    {
        if (!Ek16BelgeOkuyucu.FormatGecerli(akim, uzanti))
        {
            return BelgeIslemHatasi(id, "Dosyanın biçimi veya uzantısı geçersiz.");
        }
    }

    string klasor = Path.Combine(ortam.ContentRootPath, "App_Data", "Evraklar");
    string eskiYol = Path.Combine(klasor, dosya.DepolamaAnahtari);
    string anahtar = $"{Guid.NewGuid():N}{uzanti}";
    string yeniYol = Path.Combine(klasor, anahtar);
    bool dosyaOlusturuldu = false;

    try
    {
        Directory.CreateDirectory(klasor);
        await using (var hedef = new FileStream(yeniYol, FileMode.CreateNew))
        {
            dosyaOlusturuldu = true;
            await yeniDosya.CopyToAsync(hedef);
        }

        _db.DogrulamaSonuclari.RemoveRange(dosya.DogrulamaSonuclari);
        dosya.OrijinalDosyaAdi = ad;
        dosya.DepolamaAnahtari = anahtar;
        dosya.BoyutBayt = yeniDosya.Length;
        dosya.YuklenmeUtc = DateTime.UtcNow;
        dosya.FormBilgileriJson = null;
        dosya.KontrolEdilmeUtc = null;
        await _db.SaveChangesAsync();
    }
    catch (Exception hata) when (
        hata is IOException or UnauthorizedAccessException or DbUpdateException)
    {
        logger.LogWarning(hata, "Başvuru {BasvuruId} için belge değiştirilemedi.", id);
        if (dosyaOlusturuldu)
        {
            YerelBelgeyiSil(yeniYol, logger);
        }
        return BelgeIslemHatasi(id, "Belge değiştirilemedi.");
    }

    YerelBelgeyiSil(eskiYol, logger);
    return RedirectToAction(nameof(Belge), new { id });
}

[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> BelgeSil(
    int id, int dosyaId,
    [FromServices] IWebHostEnvironment ortam,
    [FromServices] ILogger<AdminBasvuruController> logger)
{
    var dosya = await SonTamamlanmisDosya(id);
    if (dosya is null || dosya.Id != dosyaId)
    {
        return Conflict("Bu başvurunun belgesi artık silinemiyor.");
    }

    string yol = Path.Combine(
        ortam.ContentRootPath, "App_Data", "Evraklar", dosya.DepolamaAnahtari);

    try
    {
        _db.DogrulamaSonuclari.RemoveRange(dosya.DogrulamaSonuclari);
        _db.BasvuruDosyalari.Remove(dosya);
        await _db.SaveChangesAsync();
    }
    catch (DbUpdateException hata)
    {
        logger.LogWarning(hata, "Başvuru {BasvuruId} için belge silinemedi.", id);
        return BelgeIslemHatasi(id, "Belge silinemedi.");
    }

    YerelBelgeyiSil(yol, logger);
    return RedirectToAction(nameof(Index));
}

private Task<BasvuruDosyasi?> SonTamamlanmisDosya(int id)
{
    return _db.BasvuruDosyalari
        .Include(d => d.DogrulamaSonuclari)
        .Where(d => d.BasvuruId == id &&
                    d.Basvuru.Durum == BasvuruDurumu.Tamamlandi)
        .OrderByDescending(d => d.Id)
        .FirstOrDefaultAsync();
}

private IActionResult BelgeIslemHatasi(int id, string mesaj)
{
    TempData["Hata"] = mesaj;
    return RedirectToAction(nameof(Belge), new { id });
}

private static void YerelBelgeyiSil(
    string yol, ILogger<AdminBasvuruController> logger)
{
    try
    {
        System.IO.File.Delete(yol);
    }
    catch (Exception hata) when (hata is IOException or UnauthorizedAccessException)
    {
        logger.LogWarning(hata, "Belge dosyası diskten silinemedi.");
    }
}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Onayla(int id)
        => DurumuGuncelle(id, BasvuruDurumu.Onaylandi);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> HataliEksikIsaretle(int id)
        => DurumuGuncelle(id, BasvuruDurumu.HataliEksik);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Tamamla(int id)
        => DurumuGuncelle(id, BasvuruDurumu.Tamamlandi);    

    private async Task<IActionResult> DurumuGuncelle(int id, BasvuruDurumu hedefDurum)
    {
        var basvuru = await _db.Basvurular
            .AsNoTracking()
            .SingleOrDefaultAsync(b => b.Id == id);

        if (basvuru is null)
        {
            return NotFound();
        }

        var oncekiDurum = basvuru.Durum;

        if (!basvuru.DurumDegistir(hedefDurum))
        {
            TempData["Hata"] = "Başvurunun mevcut durumu bu işleme izin vermiyor.";
            return RedirectToAction(nameof(Index));
        }

        var guncellenenKayit = await _db.Basvurular
            .Where(b => b.Id == id && b.Durum == oncekiDurum)
            .ExecuteUpdateAsync(guncelle => guncelle.SetProperty(b => b.Durum, hedefDurum));

        if (guncellenenKayit == 0)
        {
            TempData["Hata"] = "Başvuru durumu değişmiş. Listeyi kontrol edin.";
        }
        else if (hedefDurum == BasvuruDurumu.Tamamlandi)
        {
            // Şartname 4.6: "Tamamlandı" olunca belgedeki bilgiler Google Form'a otomatik kaydedilir.
            // Durum zaten güncellendi; forma gönderim başarısız olsa bile tamamlanma geri alınmaz,
            // sonuç admin'e mesaj olarak gösterilir (ve gerekirse "yeniden gönder" ile tekrar denenir).
            await FormaGonderVeBildir(id);

            // Tamamlanan başvuru artık "Tamamlandı" sekmesinde; admin'i oraya götürürüz.
            return RedirectToAction(nameof(Tamamlananlar));
        }

        return RedirectToAction(nameof(Index));
    }

    // Başvurunun bilgilerini Google Form'a gönderir ve sonucu admin'e TempData ile bildirir.
    private async Task FormaGonderVeBildir(int id)
    {
        var sonuc = await _googleFormAktarim.AktarAsync(id);

        if (sonuc.Durum == AktarimDurumu.Gonderildi)
        {
            TempData["Bilgi"] = $"Başvuru {id} tamamlandı. {sonuc.Mesaj}";
        }
        else
        {
            TempData["Hata"] = $"Başvuru {id} tamamlandı, ancak Google Form'a gönderilemedi: {sonuc.Mesaj}";
        }
    }
}

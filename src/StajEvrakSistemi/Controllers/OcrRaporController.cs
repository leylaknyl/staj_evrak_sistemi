using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Services.Ocr;
using StajEvrakSistemi.ViewModels;

namespace StajEvrakSistemi.Controllers;

// Belgenin OCR + doğrulama raporunu gösterir.
// Hem öğrenci (sadece kendi başvurusu) hem admin (hepsi) görebilir.
[Authorize(Roles = "Admin,Ogrenci")]
public class OcrRaporController : Controller
{
    private readonly StajDbContext _db;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IWebHostEnvironment _ortam;

    public OcrRaporController(
        StajDbContext db,
        UserManager<IdentityUser> userManager,
        IWebHostEnvironment ortam)
    {
        _db = db;
        _userManager = userManager;
        _ortam = ortam;
    }

    [HttpGet]
    public async Task<IActionResult> Goster(int basvuruId)
    {
        // Başvurunun dosyalarını getir (önce en yenisi).
        var sorgu = _db.BasvuruDosyalari
            .AsNoTracking()
            .Include(d => d.Basvuru)
            .Where(d => d.BasvuruId == basvuruId);

        // Admin her başvuruyu görebilir; öğrenci sadece kendi başvurusunu.
        // Öğrenci ile başvuru, giriş e-postası ile öğrenci kaydının e-postası eşleşerek bağlanır
        // (Ek16KontrolController'da da aynı yöntem kullanılıyor).
        if (!User.IsInRole("Admin"))
        {
            var kullanici = await _userManager.GetUserAsync(User);
            string eposta = kullanici?.Email?.Trim().ToLowerInvariant() ?? "";

            if (eposta.Length == 0)
            {
                return NotFound();
            }

            sorgu = sorgu.Where(d => d.Basvuru.OgrenciKaydi.Eposta.ToLower() == eposta);
        }

        var dosya = await sorgu.OrderByDescending(d => d.Id).FirstOrDefaultAsync();

        if (dosya is null)
        {
            return NotFound();
        }

        // OCR sonucu, evrak dosyasının yanındaki ".ocr.json" dosyasında duruyor.
        // OCR hâlâ çalışıyorsa dosya henüz yoktur: ocr == null olur.
        string yol = Path.Combine(
            _ortam.ContentRootPath, "App_Data", "Evraklar", dosya.DepolamaAnahtari);

        var ocr = await OcrSonucDeposu.OkuAsync(yol);

        var model = new OcrRaporViewModel
        {
            BasvuruId = basvuruId,
            DosyaAdi = dosya.OrijinalDosyaAdi,
            Durum = dosya.Basvuru.Durum,
            Rapor = OcrRaporOlusturucu.Olustur(ocr, dosya.YuklenmeUtc.ToLocalTime())
        };

        return View(model);
    }
}

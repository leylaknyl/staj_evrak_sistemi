using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Services.GoogleForm;

namespace StajEvrakSistemi.Controllers;

// Öğrencinin "staj evrağı teslim" Google Form adresini girmesini sağlar (şartname 4.6).
// Rol tablosunda (Bölüm 3) bu işlem Öğrenci rolüne verilmiş, o yüzden sadece Ogrenci girebilir.
[Authorize(Roles = "Ogrenci")]
public class GoogleFormController : Controller
{
    private readonly StajDbContext _db;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly GoogleFormUrlDogrulayici _dogrulayici;

    public GoogleFormController(
        StajDbContext db,
        UserManager<IdentityUser> userManager,
        GoogleFormUrlDogrulayici dogrulayici)
    {
        _db = db;
        _userManager = userManager;
        _dogrulayici = dogrulayici;
    }

    // Öğrenci panelindeki formdan gelir: hangi başvuru ve hangi adres.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Kaydet(int basvuruId, string? formUrl)
    {
        var kullanici = await _userManager.GetUserAsync(User);
        string eposta = kullanici?.Email?.Trim().ToLowerInvariant() ?? "";

        if (eposta.Length == 0)
        {
            return Challenge();
        }

        // Başvuruyu bulurken öğrencinin SADECE kendi başvurusuna izin veriyoruz:
        // giriş e-postası ile öğrenci kaydının e-postası eşleşmeli (diğer controller'larla aynı yöntem).
        // Böylece biri formu değiştirip başkasının başvuru numarasını gönderemez.
        var basvuru = await _db.Basvurular
            .FirstOrDefaultAsync(b => b.Id == basvuruId &&
                                      b.OgrenciKaydi.Eposta.ToLower() == eposta);

        if (basvuru is null)
        {
            return NotFound();
        }

        // Adresi kontrol et. Geçersizse pop-up'ta gösterilmek üzere mesajı TempData'ya koyuyoruz.
        var kontrol = await _dogrulayici.KontrolEtAsync(formUrl, HttpContext.RequestAborted);

        if (!kontrol.Gecerli)
        {
            TempData["GoogleFormUyari"] = kontrol.Mesaj;
            return RedirectToAction(nameof(PanellerController.Ogrenci), "Paneller");
        }

        // Modeldeki kurallı yöntemle kaydediyoruz: Tamamlandı durumundaysa false döner.
        if (!basvuru.GoogleFormUrlBelirle(kontrol.FormUrl!))
        {
            TempData["GoogleFormUyari"] =
                "Tamamlanan başvurunun Google Form adresi bir daha değiştirilemez.";
            return RedirectToAction(nameof(PanellerController.Ogrenci), "Paneller");
        }

        await _db.SaveChangesAsync();

        TempData["GoogleFormBasari"] =
            $"Başvuru #{basvuru.Id} için Google Form adresi kaydedildi.";

        return RedirectToAction(nameof(PanellerController.Ogrenci), "Paneller");
    }
}

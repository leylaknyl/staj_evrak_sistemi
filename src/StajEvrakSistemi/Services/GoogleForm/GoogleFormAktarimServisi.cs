using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services.Ocr;

namespace StajEvrakSistemi.Services.GoogleForm;

public enum AktarimDurumu
{
    Gonderildi,          // forma başarıyla gönderildi
    Basarisiz,           // gönderilemedi (neden Mesaj'da)
    AdresYok,            // öğrenci Google Form adresi girmemiş
    ZatenGonderilmis,    // daha önce gönderilmiş, ikinci kez göndermeyiz
    Uygunsuz             // başvuru yok ya da henüz "Tamamlandı" değil
}

public record AktarimSonucu(AktarimDurumu Durum, string Mesaj);

// "Tamamlandı" olan başvurunun bilgilerini toplayıp Google Form'a gönderten servis.
// GoogleFormGonderici formla konuşur; bu sınıf ise VERİTABANI + OCR sonucu + gönderimin kaydı ile ilgilenir.
// Görevleri ayırdık (tek sorumluluk): Gonderici veritabanını, Aktarim servisi HTTP'yi bilmez.
public class GoogleFormAktarimServisi
{
    private readonly StajDbContext _db;
    private readonly GoogleFormGonderici _gonderici;
    private readonly IWebHostEnvironment _ortam;
    private readonly ILogger<GoogleFormAktarimServisi> _log;

    public GoogleFormAktarimServisi(
        StajDbContext db,
        GoogleFormGonderici gonderici,
        IWebHostEnvironment ortam,
        ILogger<GoogleFormAktarimServisi> log)
    {
        _db = db;
        _gonderici = gonderici;
        _ortam = ortam;
        _log = log;
    }

    public async Task<AktarimSonucu> AktarAsync(int basvuruId, CancellationToken iptal = default)
    {
        var basvuru = await _db.Basvurular
            .Include(b => b.OgrenciKaydi)
            .Include(b => b.Dosyalar)
            .FirstOrDefaultAsync(b => b.Id == basvuruId, iptal);

        if (basvuru is null || basvuru.Durum != BasvuruDurumu.Tamamlandi)
        {
            return new AktarimSonucu(AktarimDurumu.Uygunsuz, "Başvuru tamamlanmış değil.");
        }

        // Aynı kayıt forma iki kez gitmesin.
        if (basvuru.GoogleFormGonderimUtc is not null)
        {
            return new AktarimSonucu(AktarimDurumu.ZatenGonderilmis, "Bu başvuru zaten Google Form'a gönderilmiş.");
        }

        if (string.IsNullOrWhiteSpace(basvuru.GoogleFormUrl))
        {
            const string mesaj = "Öğrenci Google Form adresi girmemiş; form doldurulmadı.";
            return new AktarimSonucu(AktarimDurumu.AdresYok, mesaj);
        }

        var degerler = await DegerleriTopla(basvuru, iptal);

        var sonuc = await _gonderici.GonderAsync(basvuru.GoogleFormUrl, degerler, iptal);

        // Sonucu başvuruya yazarız: başarılıysa gönderim zamanı, değilse hata nedeni (admin ekranında görünür).
        if (sonuc.Basarili)
        {
            basvuru.GoogleFormGonderimiKaydet(DateTime.UtcNow);
        }
        else
        {
            basvuru.GoogleFormHatasiKaydet(sonuc.Mesaj);
        }

        try
        {
            await _db.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata)
        {
            _log.LogWarning(hata, "Başvuru {BasvuruId} için Google Form gönderim sonucu kaydedilemedi.", basvuruId);
        }

        return new AktarimSonucu(
            sonuc.Basarili ? AktarimDurumu.Gonderildi : AktarimDurumu.Basarisiz,
            sonuc.Mesaj);
    }

    // Forma yazılabilecek tüm bilgileri "alan adı -> değer" olarak toplar.
    //  1) Önce belgeden OCR'ın okuduğu Ek-16 alanları,
    //  2) sonra öğrenci kaydı (CSV): bunlar güvenilir olduğu için aynı adlı OCR değerinin ÜZERİNE yazar.
    private async Task<Dictionary<string, string>> DegerleriTopla(Basvuru basvuru, CancellationToken iptal)
    {
        var degerler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var dosya = basvuru.Dosyalar.OrderByDescending(d => d.Id).FirstOrDefault();
        if (dosya is not null)
        {
            try
            {
                string yol = Path.Combine(
                    _ortam.ContentRootPath, "App_Data", "Evraklar", dosya.DepolamaAnahtari);

                var ocr = await OcrSonucDeposu.OkuAsync(yol, iptal);

                if (ocr is not null)
                {
                    foreach (var alan in ocr.Alanlar.Where(a => a.Dolu))
                    {
                        degerler[alan.Ad] = alan.Deger.Trim();
                    }
                }
            }
            catch (Exception hata) when (
                hata is IOException or UnauthorizedAccessException or JsonException)
            {
                // OCR sonucu okunamazsa öğrenci kaydındaki bilgilerle devam ederiz.
                _log.LogWarning(hata, "Başvuru {BasvuruId} için OCR sonucu okunamadı.", basvuru.Id);
            }
        }

        var ogrenci = basvuru.OgrenciKaydi;

        void Yaz(string ad, string? deger)
        {
            if (!string.IsNullOrWhiteSpace(deger))
            {
                degerler[ad] = deger.Trim();
            }
        }

        Yaz(Ek16AlanAdlari.AdSoyad, ogrenci.AdSoyad);
        Yaz(Ek16AlanAdlari.OgrenciNo, ogrenci.OgrenciNo);
        Yaz(Ek16AlanAdlari.Bolum, ogrenci.Bolum);
        Yaz("E-posta", ogrenci.Eposta);
        Yaz("Telefon", ogrenci.Telefon);
        Yaz("Kimlik No", ogrenci.KimlikNo);
        Yaz("Başvuru No", basvuru.Id.ToString());

        return degerler;
    }
}

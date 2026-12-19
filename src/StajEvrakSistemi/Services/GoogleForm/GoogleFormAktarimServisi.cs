using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Models;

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
// GoogleFormGonderici formla konuşur, BasvuruBilgiToplayici bilgileri toplar; bu sınıf ise bunları
// birleştirip gönderimin sonucunu veritabanına kaydeder.
// Görevleri ayırdık (tek sorumluluk): her sınıfın tek bir işi var.
public class GoogleFormAktarimServisi
{
    private readonly StajDbContext _db;
    private readonly GoogleFormGonderici _gonderici;
    private readonly BasvuruBilgiToplayici _bilgiToplayici;
    private readonly ILogger<GoogleFormAktarimServisi> _log;

    public GoogleFormAktarimServisi(
        StajDbContext db,
        GoogleFormGonderici gonderici,
        BasvuruBilgiToplayici bilgiToplayici,
        ILogger<GoogleFormAktarimServisi> log)
    {
        _db = db;
        _gonderici = gonderici;
        _bilgiToplayici = bilgiToplayici;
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

        // Bilgileri topla, sonra formdaki olası sütun başlıklarını da ekleyerek (Genislet) gönder.
        var bilgiler = await _bilgiToplayici.ToplaAsync(basvuru, iptal);
        var degerler = FormSutunAdlari.Genislet(bilgiler);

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
}

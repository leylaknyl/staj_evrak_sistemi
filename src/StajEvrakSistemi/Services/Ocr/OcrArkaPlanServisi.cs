using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services.Ocr;

// Uygulama açık olduğu sürece arka planda çalışır; kuyruktaki dosyaları sırayla OCR'dan geçirir.
public class OcrArkaPlanServisi : BackgroundService
{
    private readonly OcrIslemKuyrugu kuyruk;
    private readonly IServiceScopeFactory kapsamUreticisi;
    private readonly ILogger<OcrArkaPlanServisi> logger;

    public OcrArkaPlanServisi(
        OcrIslemKuyrugu kuyruk,
        IServiceScopeFactory kapsamUreticisi,
        ILogger<OcrArkaPlanServisi> logger)
    {
        this.kuyruk = kuyruk;
        this.kapsamUreticisi = kapsamUreticisi;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken durdurma)
    {
        try
        {
            // Kuyruğa yeni iş geldikçe döngü çalışır; iş yoksa burada bekler.
            await foreach (var isi in kuyruk.OkuAsync(durdurma))
            {
                try
                {
                    // BackgroundService tekil (singleton) olduğu için OCR servisini
                    // her iş için ayrı bir "kapsam" (scope) içinden alıyoruz.
                    using var kapsam = kapsamUreticisi.CreateScope();
                    var ocr = kapsam.ServiceProvider.GetRequiredService<IOcrServisi>();

                    var sonuc = await ocr.OkuAsync(isi.DosyaYolu, durdurma);
                    await OcrSonucDeposu.KaydetAsync(isi.DosyaYolu, sonuc, durdurma);

                    logger.LogInformation(
                        "OCR tamamlandı. Dosya #{Id}, başarılı: {Basarili}",
                        isi.BasvuruDosyasiId, sonuc.Basarili);

                    // OCR bitti: belgeyi kurallarla kontrol edip başvuru durumunu güncelle.
                    await DurumuGuncelleAsync(kapsam.ServiceProvider, isi, sonuc, durdurma);
                }
                catch (Exception hata) when (hata is not OperationCanceledException)
                {
                    // Bir dosyadaki hata diğerlerini durdurmasın.
                    logger.LogError(hata, "OCR işlenemedi. Dosya #{Id}", isi.BasvuruDosyasiId);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Uygulama kapanıyor, normal durum.
        }
    }

    // OCR sonucunu doğrulama kurallarından geçirir ve başvurunun durumunu otomatik ilerletir:
    //   Yüklendi -> İnceleniyor (hata yoksa; onayı admin verir)
    //   Yüklendi -> İnceleniyor -> Hatalı/Eksik (kurallardan biri tutmadıysa)
    private async Task DurumuGuncelleAsync(
        IServiceProvider servisler, OcrIsi isi, OcrSonucu sonuc, CancellationToken iptal)
    {
        // OCR çalışmadıysa (ör. .doc dosyası) kuralları işletemeyiz; durumu olduğu gibi bırakıyoruz,
        // admin belgeyi elle inceler.
        if (!sonuc.Basarili)
        {
            return;
        }

        var db = servisler.GetRequiredService<StajDbContext>();

        var dosya = await db.BasvuruDosyalari
            .AsNoTracking()
            .Include(d => d.Basvuru)
            .FirstOrDefaultAsync(d => d.Id == isi.BasvuruDosyasiId, iptal);

        if (dosya is null)
        {
            return;
        }

        var basvuru = dosya.Basvuru;
        var oncekiDurum = basvuru.Durum;

        // Sadece yeni yüklenen başvuruları kendimiz ilerletiriz.
        // Admin zaten karar verdiyse (Onaylandı, Tamamlandı ...) o kararı ezmeyiz.
        if (oncekiDurum != BasvuruDurumu.Yuklendi)
        {
            return;
        }

        var rapor = OcrRaporOlusturucu.Olustur(sonuc, dosya.YuklenmeUtc.ToLocalTime());

        if (rapor is null)
        {
            return;
        }

        // Durum geçişleri Basvuru.DurumDegistir ile yapılır: izin verilmeyen geçişi reddeder.
        // Yüklendi'den doğrudan Hatalı/Eksik'e geçilemediği için önce İnceleniyor'a alıyoruz.
        basvuru.DurumDegistir(BasvuruDurumu.Inceleniyor);

        if (rapor.HataVar)
        {
            basvuru.DurumDegistir(BasvuruDurumu.HataliEksik);
        }

        var yeniDurum = basvuru.Durum;

        // Durumu sadece hâlâ "önceki durumdaysa" güncelle: arada biri (admin/öğrenci)
        // değiştirdiyse onun yaptığını bozmayız.
        await db.Basvurular
            .Where(b => b.Id == basvuru.Id && b.Durum == oncekiDurum)
            .ExecuteUpdateAsync(g => g.SetProperty(b => b.Durum, yeniDurum), iptal);

        logger.LogInformation(
            "Başvuru #{Id} OCR sonrası durumu: {Durum} ({Hata} hata, {Uyari} uyarı)",
            basvuru.Id, yeniDurum, rapor.HataSayisi, rapor.UyariSayisi);
    }
}

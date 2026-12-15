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
}

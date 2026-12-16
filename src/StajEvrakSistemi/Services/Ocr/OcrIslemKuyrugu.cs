using System.Threading.Channels;

namespace StajEvrakSistemi.Services.Ocr;

// Kuyruğa konan tek bir iş: hangi dosya OCR'a girecek.
public record OcrIsi(int BasvuruDosyasiId, string DosyaYolu);

// Yükleme sırasında işleri sıraya koyan, arka plan servisinin de buradan alıp işlediği kuyruk.
// Böylece öğrenci OCR bitmesini beklemeden yüklemesini tamamlar ("arka planda çalışan API").
public class OcrIslemKuyrugu
{
    // Channel: thread-safe, bellek içi kuyruk. Sınırsız, çünkü iş sayısı küçük.
    private readonly Channel<OcrIsi> kanal = Channel.CreateUnbounded<OcrIsi>();

    public void Ekle(OcrIsi isi) => kanal.Writer.TryWrite(isi);

    public IAsyncEnumerable<OcrIsi> OkuAsync(CancellationToken iptal)
        => kanal.Reader.ReadAllAsync(iptal);
}

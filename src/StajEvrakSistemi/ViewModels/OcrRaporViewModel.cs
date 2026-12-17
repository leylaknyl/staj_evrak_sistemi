using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services.Ocr;

namespace StajEvrakSistemi.ViewModels;

// OCR rapor ekranının (OcrRapor/Goster) ihtiyaç duyduğu bilgiler.
public class OcrRaporViewModel
{
    public int BasvuruId { get; set; }

    public string DosyaAdi { get; set; } = string.Empty;

    public BasvuruDurumu Durum { get; set; }

    // null: OCR henüz bitmedi (arka planda çalışıyor), ekran "işleniyor" gösterir.
    public OcrRaporu? Rapor { get; set; }
}

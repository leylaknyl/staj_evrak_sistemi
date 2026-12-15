namespace StajEvrakSistemi.Services.Ocr;

// OCR'ın belgeden okuduğu tek bir alan (örn. "Ad Soyad" -> "Ayşe Yılmaz").
public class OcrAlani
{
    // Alanın adı (Ek16AlanAdlari içindeki sabit adlardan biri: "Ad Soyad", "Öğrenci No" ...)
    public string Ad { get; set; } = string.Empty;

    // OCR'ın okuduğu değer. Alan boşsa ya da okunamadıysa boş string.
    public string Deger { get; set; } = string.Empty;

    // OCR'ın güven puanı (0-1). Sağlayıcı vermiyorsa null.
    public double? Guven { get; set; }

    // Alan dolu mu? (Boş alan kontrolü için: Gün 2'de Ece bunu kullanacak)
    public bool Dolu => !string.IsNullOrWhiteSpace(Deger);
}

// Bir belgenin OCR sonucunun tamamı. Diske JSON olarak kaydedilir.
public class OcrSonucu
{
    // OCR çalışabildi mi? false ise Hata alanına bak.
    public bool Basarili { get; set; }

    public string? Hata { get; set; }

    // Hangi servis üretti: "Sahte" veya "Azure"
    public string Saglayici { get; set; } = string.Empty;

    // Belgeden okunan ham metin
    public string HamMetin { get; set; } = string.Empty;

    public List<OcrAlani> Alanlar { get; set; } = new();

    // İmza / kaşe / onay alanları: true = dolu, false = boş,
    // null = servis bunu tespit edemedi (metin OCR'ı imzayı göremez).
    public bool? OgrenciOnayiDolu { get; set; }
    public bool? DanismanOnayiDolu { get; set; }
    public bool? IsverenImzasiVar { get; set; }
    public bool? IsverenKasesiVar { get; set; }

    // İşveren kısmı (firma + yetkili bilgileri + imza/kaşe) tamamen dolu mu?
    // null = tablo okunamadı, bilinmiyor.
    public bool? IsverenBilgileriDolu { get; set; }

    public DateTime OlusturulmaUtc { get; set; } = DateTime.UtcNow;
}

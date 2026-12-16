namespace StajEvrakSistemi.Services.Ocr;

// OCR servisinin sözleşmesi (SOYUTLAMA - Abstraction).
// Sistem Azure mı, Tesseract mı kullanıldığını bilmez; sadece bu arayüzü bilir.
// Servis değişirse yalnızca yeni bir sınıf yazılır, diğer kodlar değişmez.
public interface IOcrServisi
{
    // Verilen dosyayı okur ve sonucu döner. Hata olsa bile exception fırlatmak yerine
    // Basarili=false ve Hata mesajıyla dönmelidir (arka plan işi çökmesin diye).
    Task<OcrSonucu> OkuAsync(string dosyaYolu, CancellationToken iptal = default);
}

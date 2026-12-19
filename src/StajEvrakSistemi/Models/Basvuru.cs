namespace StajEvrakSistemi.Models;

public class Basvuru
{
    public int Id { get; set; }

    public int OgrenciKaydiId { get; set; }
    public OgrenciKaydi OgrenciKaydi { get; set; } = null!;

    public BasvuruDurumu Durum { get; private set; } = BasvuruDurumu.Yuklendi;
    //kapsulleme 
    public DateTime OlusturulmaUtc { get; set; } = DateTime.UtcNow;

    // Öğrencinin girdiği "staj evrağı teslim" Google Form adresi (şartname 4.6).
    // private set: adres dışarıdan doğrudan atanamaz; sadece aşağıdaki GoogleFormUrlBelirle
    // ile, yani kontrolden geçtikten sonra atanır. Bu da kapsüllemenin (encapsulation) bir örneği.
    public string? GoogleFormUrl { get; private set; }

    public List<BasvuruDosyasi> Dosyalar { get; set; } = new();

    // Bilgilerin Google Form'a ne zaman gönderildiği (şartname 4.6). null = henüz gönderilmedi.
    // Gönderim yalnızca bir kez yapılsın diye bu alan doluysa tekrar gönderilmez.
    public DateTime? GoogleFormGonderimUtc { get; private set; }

    // Son gönderim denemesi başarısız olduysa nedeni (admin ekranında gösterilir).
    public string? GoogleFormHatasi { get; private set; }

    // Gönderim başarılı olunca çağrılır: zamanı yazar, eski hata mesajını temizler.
    public void GoogleFormGonderimiKaydet(DateTime utc)
    {
        GoogleFormGonderimUtc = utc;
        GoogleFormHatasi = null;
    }

    // Gönderim başarısız olunca çağrılır. Uzun mesajları veritabanı için kısaltırız.
    public void GoogleFormHatasiKaydet(string hata)
    {
        GoogleFormHatasi = hata.Length > 500 ? hata[..500] : hata;
    }

    // Kontrolden geçmiş Google Form adresini kaydeder.
    // Tamamlandı durumundaki başvuru bir daha değiştirilemez (şartname 5), o yüzden false döner.
    public bool GoogleFormUrlBelirle(string url)
    {
        if (Durum == BasvuruDurumu.Tamamlandi)
        {
            return false;
        }

        GoogleFormUrl = url;
        return true;
    }

    public bool DurumDegistir(BasvuruDurumu yeniDurum)
    {
        bool izinli = (Durum, yeniDurum) switch
        {
            (BasvuruDurumu.Yuklendi, BasvuruDurumu.Inceleniyor) => true,
            (BasvuruDurumu.Inceleniyor, BasvuruDurumu.HataliEksik) => true,
            (BasvuruDurumu.Inceleniyor, BasvuruDurumu.Onaylandi) => true,
            (BasvuruDurumu.HataliEksik, BasvuruDurumu.Yuklendi) => true,
            (BasvuruDurumu.Onaylandi, BasvuruDurumu.Tamamlandi) => true,
            _ => false
        };

        if (!izinli)
        {
            return false;
        }

        Durum = yeniDurum;
        return true;
    }
}
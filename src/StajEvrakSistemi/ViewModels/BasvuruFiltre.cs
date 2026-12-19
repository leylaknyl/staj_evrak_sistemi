using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.ViewModels;

// Admin başvuru listelerindeki filtre alanları (Gün 5: durum, öğrenci, tarih, bölüm).
// Değerler formdan GET sorgu parametresi olarak gelir; boş bırakılan alan filtreye katılmaz.
public class BasvuruFiltre
{
    // Başvurunun durumu (Yüklendi, İnceleniyor, ...). Boşsa tüm durumlar.
    public BasvuruDurumu? Durum { get; set; }

    // Öğrenci numarası ya da ad-soyaddan bir parça.
    public string? Ogrenci { get; set; }

    // Başvurunun oluşturulma tarihi aralığı (iki uç da dahil).
    public DateTime? BaslangicTarihi { get; set; }
    public DateTime? BitisTarihi { get; set; }

    // Öğrencinin bölümü (listeden seçilir, tam eşleşme aranır).
    public string? Bolum { get; set; }

    // Hiçbir filtre girilmediyse true döner (görünümde "Temizle" bağlantısı için kullanılır).
    public bool Bos =>
        Durum is null
        && string.IsNullOrWhiteSpace(Ogrenci)
        && BaslangicTarihi is null
        && BitisTarihi is null
        && string.IsNullOrWhiteSpace(Bolum);
}

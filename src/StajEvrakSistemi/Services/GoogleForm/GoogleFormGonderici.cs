using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StajEvrakSistemi.Services.GoogleForm;

// Google Form'daki tek bir sorunun bizim için gerekli bilgileri.
//   Baslik     : sorunun başlığı (örn. "Ad Soyad")
//   GirisNo    : Google'ın bu soruya verdiği numara; form gönderirken "entry.<GirisNo>" olarak kullanılır
//   Zorunlu    : form bu soruyu boş bırakmaya izin vermiyor mu?
//   Tur        : 0 kısa yanıt, 1 paragraf, 2 çoktan seçmeli, 3 açılır menü, 4 onay kutusu ...
//   Secenekler : seçmeli sorularda seçeneklerin yazıları
public record GoogleFormSorusu(
    string Baslik, long GirisNo, bool Zorunlu, int Tur, List<string> Secenekler);

// Gönderimin sonucu. Eslesmeyenler: forma yazacak değer bulamadığımız sorular (rapor için).
public record GonderimSonucu(bool Basarili, string Mesaj, List<string> Eslesmeyenler);

// Belge "Tamamlandı" olunca bilgileri öğrencinin Google Form'una OTOMATİK kaydeden servis
// (şartname 4.6: "Tamamlandı durumuna geçtiğinde belgedeki bilgiler Google Form'a otomatik kaydedilir").
//
// Nasıl çalışıyor?
//   1) Form sayfasını indiririz. Sayfanın içinde FB_PUBLIC_LOAD_DATA_ adlı bir veri vardır;
//      formdaki soruların başlıkları ve numaraları orada durur.
//   2) Her sorunun başlığını elimizdeki bilgilerle (OCR alanları + öğrenci kaydı) eşleştiririz.
//   3) Eşleşen değerleri, tarayıcıda "Gönder"e basılmış gibi, formun formResponse adresine POST ederiz.
//
// Şartnamede "formda olması gereken sütunlar" listesi boş olduğu için sütun adlarını sabit yazmadık:
// formdaki soru başlığına bakıp eşleştiriyoruz. Eşleşmeyen sorular rapora yazılır.
public class GoogleFormGonderici
{
    private const string FormIsareti = "FB_PUBLIC_LOAD_DATA_";

    private readonly HttpClient _http;

    public GoogleFormGonderici(HttpClient http)
    {
        _http = http;
    }

    // formAdresi : öğrencinin kaydettiği (Parça 1'de doğrulanmış) Google Form adresi
    // degerler   : "alan adı -> değer" sözlüğü (örn. "Ad Soyad" -> "Ayşe Yılmaz")
    public async Task<GonderimSonucu> GonderAsync(
        string formAdresi,
        IReadOnlyDictionary<string, string> degerler,
        CancellationToken iptal = default)
    {
        try
        {
            // --- 1. Form sayfasını indir ---
            using var sayfa = await _http.GetAsync(formAdresi, iptal);

            if (!sayfa.IsSuccessStatusCode)
            {
                return Hatali($"Forma ulaşılamadı (HTTP {(int)sayfa.StatusCode}).");
            }

            string html = await sayfa.Content.ReadAsStringAsync(iptal);
            Uri? gercekAdres = sayfa.RequestMessage?.RequestUri;

            // Kısa link (forms.gle) yönlendirilmiş olabilir; formResponse adresini GERÇEK adresten üretiriz.
            string? gonderimAdresi = GonderimAdresiUret(gercekAdres);
            if (gonderimAdresi is null)
            {
                return Hatali("Form adresinden gönderim adresi üretilemedi.");
            }

            // --- 2. Soruları oku ---
            List<GoogleFormSorusu> sorular = SorulariOku(html);
            if (sorular.Count == 0)
            {
                return Hatali(
                    "Formdaki sorular okunamadı (form giriş gerektiriyor ya da yalnızca bölüm/başlık içeriyor olabilir).");
            }

            // --- 3. Soruları değerlerle eşleştir ---
            var normalDegerler = new List<(string Anahtar, string Deger)>();
            foreach (var cift in degerler)
            {
                string anahtar = Normalle(cift.Key);
                if (anahtar.Length > 0 && !string.IsNullOrWhiteSpace(cift.Value))
                {
                    normalDegerler.Add((anahtar, cift.Value.Trim()));
                }
            }

            var gonderilecek = new List<KeyValuePair<string, string>>();
            var eslesmeyenler = new List<string>();
            var eslesmeyenZorunlular = new List<string>();

            int doldurulan = 0;

            foreach (var soru in sorular)
            {
                string? deger = DegerBul(soru, normalDegerler);

                // Tarih sorularında Google değeri üç parça ister: yıl, ay, gün.
                DateTime tarih = default;
                bool tarihGecerli = soru.Tur == 9 && deger is not null && TarihAyristir(deger, out tarih);

                if (deger is null || (soru.Tur == 9 && !tarihGecerli))
                {
                    eslesmeyenler.Add(soru.Baslik);
                    if (soru.Zorunlu)
                    {
                        eslesmeyenZorunlular.Add(soru.Baslik);
                    }
                    continue;
                }

                if (soru.Tur == 9)
                {
                    gonderilecek.Add(new KeyValuePair<string, string>($"entry.{soru.GirisNo}_year", tarih.Year.ToString()));
                    gonderilecek.Add(new KeyValuePair<string, string>($"entry.{soru.GirisNo}_month", tarih.Month.ToString()));
                    gonderilecek.Add(new KeyValuePair<string, string>($"entry.{soru.GirisNo}_day", tarih.Day.ToString()));
                }
                else
                {
                    gonderilecek.Add(new KeyValuePair<string, string>($"entry.{soru.GirisNo}", deger));
                }

                doldurulan++;
            }

            // Zorunlu bir soruya değer bulamadıysak Google zaten kabul etmez; boşuna istek atmayalım.
            if (eslesmeyenZorunlular.Count > 0)
            {
                return new GonderimSonucu(
                    false,
                    "Formdaki zorunlu sorulara karşılık gelen bilgi bulunamadı: " +
                    string.Join(", ", eslesmeyenZorunlular) + ".",
                    eslesmeyenler);
            }

            if (gonderilecek.Count == 0)
            {
                return new GonderimSonucu(
                    false,
                    "Formdaki hiçbir soru belge bilgileriyle eşleşmedi, form doldurulmadı.",
                    eslesmeyenler);
            }

            // fvv=1: Google'ın normal form gönderiminde eklediği işaret.
            gonderilecek.Add(new KeyValuePair<string, string>("fvv", "1"));

            // --- 4. Formu gönder ---
            using var icerik = new FormUrlEncodedContent(gonderilecek);
            using var yanit = await _http.PostAsync(gonderimAdresi, icerik, iptal);

            // Giriş sayfasına yönlendirildiysek form herkese açık değildir.
            if (yanit.RequestMessage?.RequestUri?.Host.Contains(
                    "accounts.google", StringComparison.OrdinalIgnoreCase) == true)
            {
                return new GonderimSonucu(
                    false, "Form giriş (Google hesabı) istiyor, otomatik doldurulamadı.", eslesmeyenler);
            }

            if (!yanit.IsSuccessStatusCode)
            {
                return new GonderimSonucu(
                    false,
                    $"Google formu kabul etmedi (HTTP {(int)yanit.StatusCode}).",
                    eslesmeyenler);
            }

            string mesaj = $"Form yanıtı gönderildi ({doldurulan} soru dolduruldu).";
            if (eslesmeyenler.Count > 0)
            {
                mesaj += " Boş bırakılan isteğe bağlı sorular: " + string.Join(", ", eslesmeyenler) + ".";
            }

            return new GonderimSonucu(true, mesaj, eslesmeyenler);
        }
        catch (TaskCanceledException) when (!iptal.IsCancellationRequested)
        {
            // HttpClient zaman aşımında TaskCanceledException fırlatır.
            return Hatali("Google Form'a zamanında ulaşılamadı.");
        }
        catch (HttpRequestException)
        {
            return Hatali("Google Form'a ulaşılamadı. İnternet bağlantısını kontrol edin.");
        }
        catch (JsonException)
        {
            return Hatali("Form soruları okunamadı (sayfa yapısı beklenenden farklı).");
        }
    }

    private static GonderimSonucu Hatali(string mesaj)
        => new(false, mesaj, new List<string>());

    // https://docs.google.com/forms/d/e/<ID>/viewform  ->  https://docs.google.com/forms/d/e/<ID>/formResponse
    private static string? GonderimAdresiUret(Uri? adres)
    {
        if (adres is null)
        {
            return null;
        }

        var eslesme = Regex.Match(adres.AbsolutePath, @"/forms/(?:u/\d+/)?d/(?:e/)?[^/]+");
        if (!eslesme.Success)
        {
            return null;
        }

        return adres.GetLeftPart(UriPartial.Authority) + eslesme.Value + "/formResponse";
    }

    // ---------------------------------------------------------------------
    // Soruları sayfadan okuma
    // ---------------------------------------------------------------------

    // Sayfadaki "FB_PUBLIC_LOAD_DATA_ = [ ... ]" verisini JSON olarak ayrıştırıp soruları çıkarır.
    // Verinin yapısı Google'ın iç yapısıdır (resmi API değil); bu yüzden her adımda null/uzunluk
    // kontrolü yapıyoruz, beklenmedik bir yapıda hata vermek yerine boş liste döneriz.
    // Soru kayıtlarında: [1] başlık, [3] tür, [4][0][0] giriş numarası, [4][0][1] seçenekler, [4][0][2] zorunlu mu.
    private static List<GoogleFormSorusu> SorulariOku(string html)
    {
        var sonuc = new List<GoogleFormSorusu>();

        int isaret = html.IndexOf(FormIsareti, StringComparison.Ordinal);
        if (isaret < 0)
        {
            return sonuc;
        }

        int baslangic = html.IndexOf('[', isaret);
        if (baslangic < 0)
        {
            return sonuc;
        }

        string? json = DengeliParcayiAl(html, baslangic);
        if (json is null)
        {
            return sonuc;
        }

        using var belge = JsonDocument.Parse(json);

        var ogeler = Al(belge.RootElement, 1, 1);
        if (ogeler is null || ogeler.Value.ValueKind != JsonValueKind.Array)
        {
            return sonuc;
        }

        foreach (var oge in ogeler.Value.EnumerateArray())
        {
            string? baslik = Metin(oge, 1);
            long? tur = Sayi(oge, 3);
            long? girisNo = Sayi(oge, 4, 0, 0);
            var girisler = Al(oge, 4);

            // Başlık/bölüm gibi soru olmayan öğelerde [4] yoktur; tablo (grid) sorularında birden fazla giriş vardır.
            if (string.IsNullOrWhiteSpace(baslik) || tur is null || girisNo is null ||
                girisler is null || girisler.Value.GetArrayLength() != 1)
            {
                continue;
            }

            var secenekler = new List<string>();
            var secenekDizisi = Al(oge, 4, 0, 1);
            if (secenekDizisi is not null && secenekDizisi.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var secenek in secenekDizisi.Value.EnumerateArray())
                {
                    string? yazi = Metin(secenek, 0);
                    if (!string.IsNullOrEmpty(yazi))
                    {
                        secenekler.Add(yazi);
                    }
                }
            }

            bool zorunlu = Sayi(oge, 4, 0, 2) == 1;

            sonuc.Add(new GoogleFormSorusu(baslik.Trim(), girisNo.Value, zorunlu, (int)tur.Value, secenekler));
        }

        return sonuc;
    }

    // İç içe dizilerde yol izler: Al(x, 4, 0, 1) = x[4][0][1]. Yol yoksa null döner (hata fırlatmaz).
    private static JsonElement? Al(JsonElement oge, params int[] yol)
    {
        JsonElement simdiki = oge;

        foreach (int sira in yol)
        {
            if (simdiki.ValueKind != JsonValueKind.Array || sira >= simdiki.GetArrayLength())
            {
                return null;
            }

            simdiki = simdiki[sira];
        }

        return simdiki;
    }

    private static string? Metin(JsonElement oge, params int[] yol)
    {
        var e = Al(oge, yol);
        if (e is not null && e.Value.ValueKind == JsonValueKind.String)
        {
            return e.Value.GetString();
        }

        return null;
    }

    private static long? Sayi(JsonElement oge, params int[] yol)
    {
        var e = Al(oge, yol);
        if (e is not null && e.Value.ValueKind == JsonValueKind.Number &&
            e.Value.TryGetInt64(out long sayi))
        {
            return sayi;
        }

        return null;
    }

    // metin[baslangic] bir '[' karakteridir; ona karşılık gelen ']' karakterine kadar olan parçayı döndürür.
    // Tırnak içindeki köşeli parantezleri saymamak için "metin içinde miyiz?" durumunu takip ederiz.
    private static string? DengeliParcayiAl(string metin, int baslangic)
    {
        int derinlik = 0;
        bool metinIci = false;
        bool kacis = false;

        for (int i = baslangic; i < metin.Length; i++)
        {
            char c = metin[i];

            if (metinIci)
            {
                if (kacis) { kacis = false; }
                else if (c == '\\') { kacis = true; }
                else if (c == '"') { metinIci = false; }
                continue;
            }

            if (c == '"')
            {
                metinIci = true;
            }
            else if (c == '[')
            {
                derinlik++;
            }
            else if (c == ']')
            {
                derinlik--;
                if (derinlik == 0)
                {
                    return metin.Substring(baslangic, i - baslangic + 1);
                }
            }
        }

        return null;
    }

    // ---------------------------------------------------------------------
    // Eşleştirme
    // ---------------------------------------------------------------------

    // Sorunun başlığına uyan değeri bulur; bulamazsa null.
    // Önce birebir eşleşme, sonra "biri diğerini içeriyor" eşleşmesi aranır (en uzun anahtar öncelikli).
    // Seçmeli sorularda değer, seçeneklerden birine uymuyorsa null döner (Google geçersiz seçeneği reddeder).
    private static string? DegerBul(
        GoogleFormSorusu soru, List<(string Anahtar, string Deger)> degerler)
    {
        string baslik = Normalle(soru.Baslik);
        if (baslik.Length == 0)
        {
            return null;
        }

        // Yalnızca metin ve seçmeli türleri dolduruyoruz (tarih, saat, dosya, ölçek vb. atlanır).
        // (9 = tarih: değer metin olarak bulunur, gönderirken yıl/ay/gün'e ayrılır.)
        bool metinTuru = soru.Tur is 0 or 1 or 9;
        bool secmeliTur = soru.Tur is 2 or 3 or 4;
        if (!metinTuru && !secmeliTur)
        {
            return null;
        }

        string? bulunan = null;

        foreach (var (anahtar, deger) in degerler)
        {
            if (anahtar == baslik)
            {
                bulunan = deger;
                break;
            }
        }

        if (bulunan is null)
        {
            int enUzun = 0;

            foreach (var (anahtar, deger) in degerler)
            {
                bool icerir =
                    (anahtar.Length >= 5 && baslik.Contains(anahtar, StringComparison.Ordinal)) ||
                    (baslik.Length >= 5 && anahtar.Contains(baslik, StringComparison.Ordinal));

                if (icerir && anahtar.Length > enUzun)
                {
                    bulunan = deger;
                    enUzun = anahtar.Length;
                }
            }
        }

        if (bulunan is null || metinTuru)
        {
            return bulunan;
        }

        // Seçmeli soru: değeri seçeneklerden biriyle eşleştir, gönderirken seçeneğin yazısını kullan.
        string normalDeger = Normalle(bulunan);
        foreach (string secenek in soru.Secenekler)
        {
            if (Normalle(secenek) == normalDeger)
            {
                return secenek;
            }
        }

        return null;
    }

    // "15.03.2027" gibi tarihleri okur (Ek-16'daki biçim GG.AA.YYYY).
    private static bool TarihAyristir(string metin, out DateTime tarih)
    {
        return DateTime.TryParseExact(
            metin.Trim(),
            new[] { "dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd", "dd/MM/yyyy" },
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out tarih);
    }

    // Karşılaştırma için: Türkçe küçük harf, aksanları sadeleştir, harf/rakam dışını at.
    // "Öğrenci No" ve "Ogrenci no" aynı sonucu verir: "ogrencino".
    private static string Normalle(string? metin)
    {
        if (string.IsNullOrWhiteSpace(metin))
        {
            return "";
        }

        var sonuc = new StringBuilder();

        foreach (char harf in metin.ToLower(new CultureInfo("tr-TR")))
        {
            char c = harf switch
            {
                'ı' => 'i', 'ş' => 's', 'ç' => 'c', 'ğ' => 'g',
                'ö' => 'o', 'ü' => 'u', 'â' => 'a', 'î' => 'i', 'û' => 'u',
                _ => harf
            };

            if (char.IsLetterOrDigit(c))
            {
                sonuc.Append(c);
            }
        }

        return sonuc.ToString();
    }
}

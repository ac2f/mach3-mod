using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Mach3Uzaktan
{
    /// <summary>Bütün ayarlar. Kullanıcı klasöründe durur: ~/.mach3_uzaktan/ayarlar.json</summary>
    public sealed class Ayar
    {
        public int surum = 1;
        public int port = 8030;
        public string pin = "";
        public double[] adimlar = { 0.01, 0.1, 1, 10 };
        public int[] hizlar = { 5, 25, 50, 100 };
        public bool[] ters = { false, false, false };   // yalnızca düğmelerin ekrandaki yeri
        public bool programDugmeleri = true;

        public static string Klasor
        {
            get
            {
                string k = Environment.GetEnvironmentVariable("MACH3_UZAKTAN_KLASOR");
                return !string.IsNullOrEmpty(k) ? k : Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".mach3_uzaktan");
            }
        }

        static string Yol { get { return Path.Combine(Klasor, "ayarlar.json"); } }

        public static Ayar Yukle()
        {
            Ayar a = null;
            try
            {
                if (File.Exists(Yol))
                    a = new JavaScriptSerializer().Deserialize<Ayar>(File.ReadAllText(Yol, Encoding.UTF8));
            }
            catch (Exception h)
            {
                Gunluk.Yaz("Ayar dosyası okunamadı, varsayılanlar kullanılıyor: " + h.Message);
                try { File.Copy(Yol, Yol + ".bozuk", true); } catch (Exception) { }
            }
            if (a == null) a = new Ayar();
            bool yeni = a.Duzelt();
            if (yeni)
                try { a.Kaydet(); }
                catch (Exception h) { Gunluk.Yaz("Ayar kaydedilemedi, PIN bu açılışlık: " + h.Message); }
            return a;
        }

        /// <summary>Geçersiz değerleri varsayılana çevirir. PIN üretildiyse true.</summary>
        public bool Duzelt()
        {
            Ayar v = new Ayar();
            if (port < 1024 || port > 65535) port = v.port;
            List<double> ad = new List<double>();
            if (adimlar != null) foreach (double d in adimlar) if (d > 0 && d <= Jog.AzamiAdim && !ad.Contains(d)) ad.Add(d);
            ad.Sort();
            if (ad.Count > 6) ad.RemoveRange(6, ad.Count - 6);
            adimlar = ad.Count > 0 ? ad.ToArray() : v.adimlar;
            List<int> hz = new List<int>();
            if (hizlar != null) foreach (int h in hizlar) if (h >= 1 && h <= 100 && !hz.Contains(h)) hz.Add(h);
            hz.Sort();
            if (hz.Count > 6) hz.RemoveRange(6, hz.Count - 6);
            hizlar = hz.Count > 0 ? hz.ToArray() : v.hizlar;
            if (ters == null || ters.Length != 3) ters = v.ters;
            if (!PinGecerli(pin)) { pin = PinUret(); return true; }
            return false;
        }

        public static bool PinGecerli(string p)
        {
            if (p == null || p.Length < 4 || p.Length > 8) return false;
            foreach (char c in p) if (c < '0' || c > '9') return false;
            return true;
        }

        static string PinUret()
        {
            byte[] b = new byte[4];
            using (RandomNumberGenerator r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return (BitConverter.ToUInt32(b, 0) % 900000 + 100000).ToString();
        }

        public void Kaydet()
        {
            Directory.CreateDirectory(Klasor);
            string gecici = Yol + ".yeni";
            File.WriteAllText(gecici, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
            if (File.Exists(Yol)) File.Replace(gecici, Yol, null); else File.Move(gecici, Yol);
        }

        /// <summary>Telefona giden kısım: port ve PIN gönderilmez.</summary>
        public string TelefonJson()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["t"] = "ayar"; d["adimlar"] = adimlar; d["hizlar"] = hizlar; d["ters"] = ters;
            d["programDugmeleri"] = programDugmeleri;
            return new JavaScriptSerializer().Serialize(d);
        }

        /// <summary>Telefondan gelen ayar; port ve PIN buradan değiştirilemez.</summary>
        public Ayar TelefondanGuncelle(string json)
        {
            Ayar g = new JavaScriptSerializer().Deserialize<Ayar>(json);
            if (g == null) throw new FormatException("boş ayar");
            g.port = port; g.pin = pin; g.surum = surum;
            g.Duzelt();
            return g;
        }
    }

    public static class Gunluk
    {
        static readonly object Kilit = new object();
        public static void Yaz(string s)
        {
            try
            {
                lock (Kilit)
                {
                    Directory.CreateDirectory(Ayar.Klasor);
                    string y = Path.Combine(Ayar.Klasor, "olaylar.log");
                    if (File.Exists(y) && new FileInfo(y).Length > 500000)
                    {
                        File.Copy(y, y + ".eski", true);
                        File.Delete(y);
                    }
                    File.AppendAllText(y, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + s + "\r\n", Encoding.UTF8);
                }
            }
            catch (Exception) { }   // günlük yazılamadı diye Mach3 etkilenmemeli
        }
    }
}

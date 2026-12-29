// Mach3'ün çağırdığı giriş noktaları. giris.il bunları düz C dışa aktarımı
// yapar. Hiçbir istisna Mach3'e sızmamalı: sızarsa Mach3 kapanır.
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Mach3Uzaktan
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void FDugme(short kod);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate double FDro(short kod);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void FDroYaz(short kod, double deger);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] public delegate bool FLed(short kod);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void FMdi([MarshalAs(UnmanagedType.LPStr)] string satir);

    sealed class GercekMach : IMach
    {
        public FDugme FDugme; public FDro FDro; public FDroYaz FDroYaz; public FLed FLed; public FMdi FMdi;
        public bool Hazir { get { return FDugme != null && FDro != null && FDroYaz != null && FLed != null && FMdi != null; } }
        public void Dugme(int kod) { FDugme((short)kod); }
        public double Dro(int kod) { return FDro((short)kod); }
        public void DroYaz(int kod, double d) { FDroYaz((short)kod, d); }
        public void Mdi(string satir) { FMdi(satir); }
        public bool Led(int kod) { return FLed((short)kod); }
    }

    /// <summary>Mach3'ün ana iş parçacığındaki gizli pencere: komutlar gelir gelmez burada çalışır.</summary>
    sealed class Kopru : NativeWindow
    {
        const int WM_TIMER = 0x113, WM_IS = 0x8000 + 77;
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr no, uint ms, IntPtr f);
        [DllImport("user32.dll")] static extern bool KillTimer(IntPtr h, IntPtr no);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        readonly ConcurrentQueue<Action> _isler = new ConcurrentQueue<Action>();
        readonly Action _tik;
        readonly IntPtr _pencere;

        public Kopru(Action tik)
        {
            _tik = tik;
            CreateParams p = new CreateParams();
            p.Parent = new IntPtr(-3);       // HWND_MESSAGE: görünmez
            CreateHandle(p);
            _pencere = Handle;
            SetTimer(_pencere, new IntPtr(1), 25, IntPtr.Zero);
        }

        public void Calistir(Action a) { _isler.Enqueue(a); PostMessage(_pencere, WM_IS, IntPtr.Zero, IntPtr.Zero); }

        public void Bosalt()
        {
            Action a;
            while (_isler.TryDequeue(out a))
                try { a(); } catch (Exception h) { Gunluk.Yaz("Komut hatası: " + h); }
        }

        public void Kapat() { KillTimer(_pencere, new IntPtr(1)); DestroyHandle(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_IS) { Bosalt(); return; }
            if (m.Msg == WM_TIMER) { _tik(); return; }
            base.WndProc(ref m);
        }
    }

    public static class Giris
    {
        static readonly GercekMach M = new GercekMach();
        static readonly Stopwatch Saat = Stopwatch.StartNew();
        static readonly IntPtr Ad = Marshal.StringToHGlobalAnsi("Mach3Uzaktan - telefon kumandasi");
        static Ayar _ayar;
        static Jog _jog;
        static Kopru _kopru;
        static Sunucu _sunucu;
        static string _sonDurum;
        static long _sonYayin, _sonHata = -60000, _sonDeneme;
        static string _portHatasi;
        static bool _durdu;
        static volatile string _dosya = "";      // Mach3'te yüklü dosya
        static string _dosyaImza = "", _dosyaMesaji = "{\"t\":\"dosya\",\"ad\":\"\"}";
        static long _sonDosya;
        static int _imzaBakiliyor;

        static void Koru(string nerede, Action a)
        {
            try { a(); }
            catch (Exception h)
            {
                if (Saat.ElapsedMilliseconds - _sonHata > 5000) { _sonHata = Saat.ElapsedMilliseconds; Gunluk.Yaz(nerede + ": " + h); }
            }
        }

        static T Isaretci<T>(IntPtr p) where T : class
        {
            return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        // ---- Mach3'ün çağırdıkları ----------------------------------------
        /// <summary>1 = sıradan eklenti. 0 dönmek "hareket kartı benim" demektir ve UsbMove'u devre dışı bırakır!</summary>
        public static int InitControl(IntPtr motor, IntPtr kur, IntPtr plan, IntPtr gorunum) { return 1; }
        public static void SetDoButton(IntPtr f) { Koru("SetDoButton", delegate { M.FDugme = Isaretci<FDugme>(f); }); }
        public static void SetSetDRO(IntPtr f) { Koru("SetSetDRO", delegate { M.FDroYaz = Isaretci<FDroYaz>(f); }); }
        public static void SetGetDRO(IntPtr f) { Koru("SetGetDRO", delegate { M.FDro = Isaretci<FDro>(f); }); }
        public static void SetGetLED(IntPtr f) { Koru("SetGetLED", delegate { M.FLed = Isaretci<FLed>(f); }); }
        public static void SetCode(IntPtr f) { Koru("SetCode", delegate { M.FMdi = Isaretci<FMdi>(f); }); }
        public static IntPtr SetProName(IntPtr profil) { return Ad; }
        public static void PostInitControl() { }
        public static void Reset() { }
        public static void JogOn(short eksen, short yon, double hiz) { }
        public static void JogOff(short eksen) { }

        public static void Config()
        {
            Koru("Config", delegate
            {
                Ayar a = _ayar ?? Ayar.Yukle();
                string baslik = _kopru == null ? "Eklenti henüz çalışmıyor (listede etkinleştirip Mach3'ü yeniden açın). Adres:"
                              : _sunucu == null ? "Port açılamadı! Başka bir port yazıp kaydedin. Adres:"
                              : "Telefonun tarayıcısına şu adresi yazın:";
                using (AyarPenceresi p = new AyarPenceresi(a, baslik))
                {
                    if (p.ShowDialog() != DialogResult.OK) return;
                    if (_ayar != null) a = _ayar;       // pencere açıkken telefon ayarı değiştirmiş olabilir
                    bool ayni = a.port == p.Port && a.pin == p.Pin && _sunucu != null;
                    a.port = p.Port; a.pin = p.Pin;
                    try { a.Kaydet(); }
                    catch (Exception h) { Gunluk.Yaz("Ayar kaydedilemedi: " + h); MessageBox.Show("Ayar dosyası yazılamadı: " + h.Message, "Mach3 Uzaktan"); }
                    if (_kopru == null || ayni) return;
                    SunucuBaslat();
                    if (_sunucu == null)
                        MessageBox.Show("Port " + a.port + " şu an açılamadı, eklenti denemeyi sürdürüyor. Telefon bağlanamazsa başka bir port yazın.", "Mach3 Uzaktan");
                }
            });
        }

        /// <summary>Eklenti etkinse Mach3 saniyede ~10 kez çağırır.</summary>
        public static void Update()
        {
            if (_durdu) return;
            Koru("Update", delegate
            {
                if (_kopru == null)
                {
                    if (!M.Hazir) return;
                    _ayar = Ayar.Yukle();
                    _jog = new Jog(M, delegate { return Saat.ElapsedMilliseconds; }, Uyar);
                    _kopru = new Kopru(Tik);
                    SunucuBaslat();
                }
                _kopru.Bosalt();
                Tik();                       // zamanlayıcı gecikirse yedek
            });
        }

        public static void StopPlug()
        {
            Koru("StopPlug", delegate
            {
                _durdu = true;
                if (_jog != null) _jog.HepsiniDurdur();
                if (_sunucu != null) { _sunucu.Kapat(); _sunucu = null; }
                if (_kopru != null) { _kopru.Kapat(); _kopru = null; }
                Gunluk.Yaz("Eklenti kapandı.");
            });
        }

        // ---- iç işler -----------------------------------------------------
        static void SunucuBaslat()
        {
            if (_sunucu != null) { _jog.HepsiniDurdur(); _sunucu.Kapat(); _sunucu = null; }
            _sonDeneme = Saat.ElapsedMilliseconds;
            Sunucu s = new Sunucu(_ayar.port, _ayar.pin, Sayfalar(), Komut, Koptu, delegate { return _dosya; });
            try
            {
                s.Baslat();
                _sunucu = s; _portHatasi = null;
                Gunluk.Yaz("Eklenti hazır, port " + _ayar.port);
            }
            catch (System.Net.Sockets.SocketException h)
            {
                // Mach3 kapanıp hemen açılınca port kısa süre dolu kalabilir: Tik yeniden dener.
                string m = "Port " + _ayar.port + " açılamadı: " + h.Message + " (Config > Config Plugins > CONFIG'ten değiştirin)";
                if (m != _portHatasi) { _portHatasi = m; Gunluk.Yaz(m); }
            }
        }

        static Dictionary<string, byte[]> Sayfalar()
        {
            Dictionary<string, byte[]> d = new Dictionary<string, byte[]>();
            Encoding u = Encoding.UTF8;
            d["/"] = u.GetBytes(u.GetString(Kaynak("index.html")).Replace("/*YOL.JS*/", u.GetString(Kaynak("yol.js"))));
            foreach (string ad in new string[] { "uygulama.webmanifest", "ikon-180.png", "ikon-192.png", "ikon-512.png" }) d["/" + ad] = Kaynak(ad);
            return d;
        }

        static byte[] Kaynak(string ad)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ad))
            {
                byte[] b = new byte[s.Length];
                int o = 0, n;
                while (o < b.Length && (n = s.Read(b, o, b.Length - o)) > 0) o += n;
                return b;
            }
        }

        static string Tirnak(string s) { return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(s); }
        static string Mesaj(string m) { return "{\"t\":\"mesaj\",\"m\":" + Tirnak(m) + "}"; }

        static void Uyar(string m)
        {
            Gunluk.Yaz(m);
            if (_sunucu != null) _sunucu.HerkeseGonder(Mesaj(m));
        }

        // Ağ iş parçacığından gelir -> ana iş parçacığına devret.
        static void Komut(Istemci i, string m)
        {
            Kopru k = _kopru;
            if (k != null) k.Calistir(delegate { Isle(i, m); });
        }

        static void Koptu(Istemci i)
        {
            Kopru k = _kopru;
            if (k != null) k.Calistir(delegate { _jog.IstemciKoptu(i.No); });
        }

        /// <summary>
        /// Wi-Fi takılınca komutlar kuyrukta bekler, bağlantı gelince hepsi birden ulaşır.
        /// Hareket başlatan ya da sıfır değiştiren komut, telefonun gördüğü son durumun
        /// zamanını taşır; bayatsa uygulanmaz. Durduran komutlar her zaman uygulanır.
        /// </summary>
        const int AzamiKomutYasiMs = 1500;
        static string Bayat(string[] p)
        {
            bool gerekli = p[0] == "bas" || p[0] == "adim" || p[0] == "sifirla" || p[0] == "konum" || p[0] == "merkez" || p[0] == "git" || p[0] == "kesim" || p[0] == "resetcik"
                || (p[0] == "spindle" && p.Length > 1 && p[1] == "ac")
                || (p[0] == "program" && p.Length > 1 && (p[1] == "basla" || p[1] == "basasar"));
            if (!gerekli) return null;
            string s = p[p.Length - 1];
            long an;
            if (s.Length < 2 || s[0] != '@' || !long.TryParse(s.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out an))
                return "Komut anlaşılamadı. Sayfayı yenileyin.";
            return Saat.ElapsedMilliseconds - an > AzamiKomutYasiMs ? "Komut geç ulaştı, uygulanmadı. Tekrar basın." : null;
        }

        static void Isle(Istemci i, string m)
        {
            string[] p = m.Split(' ');
            string hata = null;
            try
            {
                hata = Bayat(p);
                if (hata != null) { i.Gonder(Mesaj(hata)); return; }
                switch (p[0])
                {
                    case "baglandi":
                        Gunluk.Yaz("Cihaz bağlandı: " + i.Ip);
                        i.Gonder(_ayar.TelefonJson()); i.Gonder(_dosyaMesaji); _sonDurum = null; break;
                    case "bas": hata = _jog.Bas(i.No, long.Parse(p[1]), EksenNo(p[2]), Yon(p[3])); break;
                    case "canli": for (int k = 1; k < p.Length; k++) _jog.Canli(i.No, long.Parse(p[k])); break;
                    case "birak": _jog.Birak(i.No, long.Parse(p[1])); break;
                    case "dur": _jog.HepsiniDurdur(); break;
                    case "adim": hata = _jog.Adim(EksenNo(p[1]), Yon(p[2]), Ondalik(p[3])); break;
                    case "hiz": hata = _jog.HizAyarla(Ondalik(p[1])); break;
                    case "sifirla": hata = _jog.Sifirla(EksenNo(p[1])); break;
                    case "konum": hata = _jog.KonumYaz(EksenNo(p[1]), Ondalik(p[2])); break;
                    case "merkez":
                        if (p[1] != "xy" && p[1] != "z" && p[1] != "xyz") { hata = "Bilinmeyen komut."; break; }
                        Gunluk.Yaz("Merkeze gönder " + p[1] + ": " + i.Ip);
                        hata = _jog.MerkezeGit(i.No, p[1] != "z", p[1] != "xy"); break;
                    case "git":
                        Gunluk.Yaz("Konuma git" + m.Substring(3, m.LastIndexOf('@') - 3) + ": " + i.Ip);
                        hata = KonumaGit(i, p); break;
                    case "hizli":
                        if (p[1] == "1") _jog.HizliBas(i.No); else if (p[1] == "0") _jog.HizliBirak(i.No); else hata = "Bilinmeyen komut.";
                        break;
                    case "spindle": hata = Spindle(p[1], i); break;
                    case "kesim": hata = _jog.KesimHizi(Ondalik(p[1])); break;
                    case "acil": _jog.AcilDurdur(); Gunluk.Yaz("ACİL DURDUR: " + i.Ip); break;
                    case "resetcik": _jog.ResettenCik(); break;
                    case "program": hata = Program(p[1], i); break;
                    case "ayar":
                        _ayar = _ayar.TelefondanGuncelle(m.Substring(5));
                        _ayar.Kaydet();
                        _sunucu.HerkeseGonder(_ayar.TelefonJson());
                        i.Gonder(Mesaj("Ayarlar kaydedildi."));
                        break;
                    default: hata = "Bilinmeyen komut."; break;
                }
            }
            catch (FormatException) { hata = "Komut anlaşılamadı."; }
            catch (OverflowException) { hata = "Komut anlaşılamadı."; }
            catch (IndexOutOfRangeException) { hata = "Komut anlaşılamadı."; }
            catch (Exception h) { Gunluk.Yaz("Komut hatası: " + h); hata = "İşlem yapılamadı: " + h.Message; }
            if (hata != null) i.Gonder(Mesaj(hata));
        }

        /// <summary>git is|makine|fark X12.5 Y-3 @an. Yazılmayan eksen oynamaz.</summary>
        static string KonumaGit(Istemci i, string[] p)
        {
            if (p[1] != "is" && p[1] != "makine" && p[1] != "fark") return "Bilinmeyen komut.";
            double?[] h = new double?[Jog.Eksen];
            for (int k = 2; k < p.Length - 1; k++)
            {
                int e = p[k].Length > 1 ? EksenNo(p[k].Substring(0, 1)) : -1;
                if (e < 0 || h[e].HasValue) return "Komut anlaşılamadı.";
                double d = Ondalik(p[k].Substring(1)), su = M.Dro(Kod.DroIs + e);
                h[e] = p[1] == "is" ? d : p[1] == "fark" ? su + d : d - M.Dro(Kod.DroMakine + e) + su;
            }
            return _jog.Git(i.No, h);
        }

        static string Spindle(string ne, Istemci i)
        {
            if (ne != "ac" && ne != "kapat") return "Bilinmeyen komut.";
            if (ne == "ac" && !_ayar.programDugmeleri) return "Telefondan başlatma ayarlardan kapatılmış.";
            Gunluk.Yaz("Spindle " + ne + ": " + i.Ip);
            return _jog.Spindle(ne == "ac");
        }

        static string Program(string ne, Istemci i)
        {
            // Durdurmak her zaman serbest; başlatmak ayara bağlı.
            if (ne == "durdur") { _jog.ProgramDurdur(); return null; }
            if (ne == "duraklat") { _jog.ProgramDuraklat(); return null; }
            if (!_ayar.programDugmeleri) return "Program düğmeleri ayarlardan kapatılmış.";
            if (ne == "basla") { Gunluk.Yaz("Program başlat: " + i.Ip); return _jog.ProgramBasla(i.No); }
            if (ne == "basasar") return _jog.BasaSar();
            return "Bilinmeyen komut.";
        }

        // NumberStyles.Float: "0,1" binlik ayırıcı sanılıp 1 okunmasın, reddedilsin.
        static double Ondalik(string s) { return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture); }
        static int EksenNo(string s) { return s.Length == 1 ? "XYZ".IndexOf(s[0]) : -1; }
        static int Yon(string s) { return s == "+" ? 1 : s == "-" ? -1 : 0; }

        static void Tik()
        {
            Koru("Tik", delegate
            {
                if (_jog == null || _durdu) return;
                _jog.Tik();
                long t = Saat.ElapsedMilliseconds;
                if (t - _sonDosya > 1000) { _sonDosya = t; DosyaBak(); }
                if (_sunucu == null) { if (t - _sonDeneme > 2000) SunucuBaslat(); return; }
                if (t - _sonYayin < 45) return;
                string d = DurumJson();
                if (d == _sonDurum && t - _sonYayin < 500) return;
                _sonDurum = d; _sonYayin = t;
                _sunucu.Yayinla(d.Substring(0, d.Length - 1) + ",\"an\":" + t.ToString(CultureInfo.InvariantCulture) + "}");
            });
        }

        // Dosya ağ sürücüsünde olabilir: disk işi ana iş parçacığını (Mach3'ü) bekletmesin.
        static void DosyaBak()
        {
            string yol = YukluDosya.Yol();
            if (Interlocked.Exchange(ref _imzaBakiliyor, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string imza = yol.Length == 0 ? "" : YukluDosya.Imza(yol);
                Kopru k = _kopru;
                if (k != null) k.Calistir(delegate { DosyaGeldi(yol, imza); });
                Interlocked.Exchange(ref _imzaBakiliyor, 0);
            });
        }

        static void DosyaGeldi(string yol, string imza)
        {
            if (imza.Length == 0) yol = "";
            if (yol == _dosya && imza == _dosyaImza) return;
            bool degisti = yol.Length > 0 && yol == _dosya;     // aynı dosya, içi diskte değişmiş
            _dosya = yol; _dosyaImza = imza;
            _dosyaMesaji = "{\"t\":\"dosya\",\"ad\":" + Tirnak(yol.Length == 0 ? "" : Path.GetFileName(yol)) + ",\"imza\":" + Tirnak(imza) + "}";
            if (_sunucu == null) return;
            _sunucu.HerkeseGonder(_dosyaMesaji);
            if (degisti) _sunucu.HerkeseGonder(Mesaj("Dosya diskte değişti. Mach3'te yeniden yüklediğinizden emin olun."));
        }

        static string Sabit(double d) { return d.ToString("0.000", CultureInfo.InvariantCulture); }
        static string Mm(int kod) { return Sabit(M.Dro(kod)); }
        static string Tam(int kod) { return M.Dro(kod).ToString("0", CultureInfo.InvariantCulture); }
        static string Bool(bool b) { return b ? "true" : "false"; }

        static string DurumJson()
        {
            StringBuilder s = new StringBuilder("{\"t\":\"durum\",\"is\":[", 256);
            for (int i = 0; i < 3; i++) s.Append(i > 0 ? "," : "").Append(Mm(Kod.DroIs + i));
            s.Append("],\"makine\":[");
            for (int i = 0; i < 3; i++) s.Append(i > 0 ? "," : "").Append(Mm(Kod.DroMakine + i));
            s.Append("],\"jog\":[");
            for (int i = 0; i < 3; i++) s.Append(i > 0 ? "," : "").Append(Bool(_jog.Hareketli(i)));
            s.Append("],\"hiz\":").Append(_jog.AyarliHiz.ToString("0.#", CultureInfo.InvariantCulture));
            s.Append(",\"hizli\":").Append(Bool(_jog.Hizli));
            s.Append(",\"reset\":").Append(Bool(M.Led(Kod.LedReset)));
            s.Append(",\"mesgul\":").Append(Bool(_jog.ProgramCalisiyor));
            s.Append(",\"bekliyor\":").Append(Bool(M.Led(Kod.LedBekliyor)));
            s.Append(",\"merkez\":").Append(Bool(_jog.MerkezeGidiyor));
            double[] dk = _jog.Durak;            // duraklatılan yer, makine koordinatı
            s.Append(",\"durak\":").Append(dk == null ? "null" : "[" + Sabit(dk[0]) + "," + Sabit(dk[1]) + "," + Sabit(dk[2]) + "]");
            s.Append(",\"donuyor\":").Append(Bool(_jog.DurakDonuyor));
            s.Append(",\"spindle\":").Append(Bool(_jog.SpindleDonuyor)).Append(",\"s\":").Append(Tam(Kod.DroS));
            s.Append(",\"kesim\":").Append(Tam(Kod.DroKesim)).Append(",\"f\":").Append(Tam(Kod.DroF));
            s.Append(",\"gercek\":").Append(Tam(Kod.DroGercekHiz));
            s.Append(",\"satir\":").Append(((long)M.Dro(Kod.DroSatir)).ToString(CultureInfo.InvariantCulture));
            return s.Append('}').ToString();
        }
    }
}

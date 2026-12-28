// Mach3'te yüklü G-kod dosyasının yolu. Mach3 bunu eklentilere vermez; kendi
// belleğinde tutar. Adresler yalnızca R2.63 içindir: başka sürümde boş döner.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Mach3Uzaktan
{
    static class YukluDosya
    {
        const int Taban = 0x400000, SurumDamgasi = 0x476925C8;   // Mach3.exe PE zaman damgası
        const int Motor = 0x68D584, Ad = 0x11BB70;               // motor nesnesi -> CString

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        // Doğrudan okumak yerine: adres geçersizse çökmez, false döner.
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr s, IntPtr adres, byte[] b, IntPtr n, out IntPtr okunan);

        static bool Oku(int adres, byte[] b)
        {
            IntPtr n;
            return ReadProcessMemory(GetCurrentProcess(), new IntPtr(adres), b, new IntPtr(b.Length), out n) && n.ToInt32() == b.Length;
        }

        static int Sayi(int adres)
        {
            byte[] b = new byte[4];
            return Oku(adres, b) ? BitConverter.ToInt32(b, 0) : 0;
        }

        static readonly bool Tanidik = Sayi(Taban + Sayi(Taban + 0x3C) + 8) == SurumDamgasi;
        static readonly string Deneme = Environment.GetEnvironmentVariable("MACH3_UZAKTAN_DOSYA");   // yalnızca testler için

        /// <summary>Tam yol; dosya yoksa ya da Mach3 sürümü tanınmıyorsa "".</summary>
        public static string Yol()
        {
            if (!string.IsNullOrEmpty(Deneme)) return Deneme;
            if (!Tanidik) return "";
            int m = Sayi(Motor);
            int p = m == 0 ? 0 : Sayi(m + Ad);
            if (p == 0) return "";
            int boy = Sayi(p - 12);                              // CString başlığı: uzunluk
            if (boy <= 3 || boy > 1024) return "";
            byte[] b = new byte[boy];
            return Oku(p, b) ? Encoding.Default.GetString(b) : "";
        }

        /// <summary>Dosyanın o anki hâlini anlatan kısa imza; değişince telefon yeniden çeker.</summary>
        public static string Imza(string yol)
        {
            try
            {
                FileInfo f = new FileInfo(yol);
                return f.Exists ? f.Length + "-" + f.LastWriteTimeUtc.Ticks : "";
            }
            catch (Exception) { return ""; }
        }
    }
}

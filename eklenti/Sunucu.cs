// Tek portta HTTP + WebSocket. HttpListener yönetici izni istediği için
// doğrudan TcpListener kullanılır. Ağ iş parçacıkları Mach3'e DOKUNMAZ;
// komutları Komut olayıyla ana iş parçacığına devreder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Mach3Uzaktan
{
    public sealed class Sunucu
    {
        const int AzamiIstemci = 8;
        const int AzamiMesaj = 4096;
        const long AzamiDosya = 40L * 1024 * 1024;

        readonly int _port;
        readonly string _pin;
        readonly Dictionary<string, byte[]> _sayfalar;   // yol -> içerik; listede olmayan hiçbir şey verilmez
        readonly Action<Istemci, string> _komut;
        readonly Action<Istemci> _koptu;
        readonly Func<string> _dosya;
        readonly string _anahtar = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");   // PIN girene verilir, /dosya için
        readonly Dictionary<int, Istemci> _istemciler = new Dictionary<int, Istemci>();
        readonly Dictionary<string, int[]> _yanlis = new Dictionary<string, int[]>();   // ip -> {sayı, tick}
        TcpListener _dinle;
        volatile bool _kapandi;
        int _sayac, _baglanti;

        public Sunucu(int port, string pin, Dictionary<string, byte[]> sayfalar, Action<Istemci, string> komut, Action<Istemci> koptu, Func<string> dosya)
        {
            _port = port; _pin = pin; _sayfalar = sayfalar; _komut = komut; _koptu = koptu; _dosya = dosya;
        }

        public void Baslat()
        {
            _dinle = new TcpListener(IPAddress.Any, _port);
            _dinle.Server.ExclusiveAddressUse = true;
            _dinle.Start(16);
            Is(Kabul);
        }

        static void Is(ThreadStart f)
        {
            // Yakalanmayan istisna Mach3'ü kapatır; hiçbiri buradan dışarı çıkmamalı.
            Thread t = new Thread(delegate() { try { f(); } catch (Exception h) { Gunluk.Yaz("Ağ hatası: " + h); } }, 256 * 1024);
            t.IsBackground = true;
            t.Start();
        }

        public void Kapat()
        {
            _kapandi = true;
            try { _dinle.Stop(); } catch (Exception) { }
            foreach (Istemci i in Liste()) i.Kapat();
        }

        public Istemci[] Liste()
        {
            lock (_istemciler) { Istemci[] a = new Istemci[_istemciler.Count]; _istemciler.Values.CopyTo(a, 0); return a; }
        }

        public void Yayinla(string durum) { foreach (Istemci i in Liste()) i.Durum(durum); }
        public void HerkeseGonder(string mesaj) { foreach (Istemci i in Liste()) i.Gonder(mesaj); }

        void Kabul()
        {
            while (!_kapandi)
            {
                TcpClient c;
                try { c = _dinle.AcceptTcpClient(); }
                catch (Exception) { if (_kapandi) return; Thread.Sleep(100); continue; }
                try { Karsila(c); }
                catch (Exception h) { Gunluk.Yaz("Bağlantı kabul edilemedi: " + h.Message); c.Close(); }
            }
        }

        void Karsila(TcpClient k)
        {
            if (!YerelAg(((IPEndPoint)k.Client.RemoteEndPoint).Address) || Interlocked.Increment(ref _baglanti) > 32)
            {
                if (_baglanti > 32) Interlocked.Decrement(ref _baglanti);
                k.Close();
                return;
            }
            try
            {
                Is(delegate
                {
                    try { Konus(k); }
                    catch (Exception) { }   // kopan bağlantı olağandır
                    finally { Interlocked.Decrement(ref _baglanti); k.Close(); }
                });
            }
            catch (Exception) { Interlocked.Decrement(ref _baglanti); throw; }
        }

        /// <summary>Yalnızca ev/atölye ağı; yanlışlıkla internete açılırsa cevap verilmez.</summary>
        public static bool YerelAg(IPAddress a)
        {
            if (IPAddress.IsLoopback(a)) return true;
            byte[] b = a.GetAddressBytes();
            if (b.Length != 4) return false;
            return b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] < 32)
                || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] < 128);
        }

        void Konus(TcpClient c)
        {
            c.NoDelay = true;              // jog için: küçük paketleri bekletme
            c.ReceiveTimeout = 5000; c.SendTimeout = 3000;
            NetworkStream s = c.GetStream();
            string ilk; Dictionary<string, string> b;
            if (!BaslikOku(s, out ilk, out b)) return;
            string[] p = ilk.Split(' ');
            if (p.Length < 2 || p[0] != "GET") { Yanit(s, "405 Method Not Allowed", "text/plain", new byte[0]); return; }
            string yol = p[1].Split('?')[0];
            byte[] sayfa;
            if (_sayfalar.TryGetValue(yol, out sayfa))
            {
                Yanit(s, "200 OK", yol.EndsWith(".png") ? "image/png" : yol.EndsWith(".webmanifest") ? "application/manifest+json" : "text/html; charset=utf-8", sayfa);
                return;
            }
            if (yol == "/dosya") { DosyaGonder(s, b); return; }
            if (yol != "/ws") { Yanit(s, "404 Not Found", "text/plain", new byte[0]); return; }

            string anahtar, kaynak, ev;
            b.TryGetValue("sec-websocket-key", out anahtar);
            b.TryGetValue("origin", out kaynak); b.TryGetValue("host", out ev);
            // Başka bir web sitesi, tarayıcı üzerinden tezgâha bağlanamasın.
            if (anahtar == null || ev == null || kaynak != "http://" + ev)
            { Yanit(s, "403 Forbidden", "text/plain", new byte[0]); return; }
            string kabul;
            using (SHA1 sha = SHA1.Create())
                kabul = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(anahtar + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            byte[] y = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + kabul + "\r\n\r\n");
            s.Write(y, 0, y.Length);
            Oturum(c, s);
        }

        /// <summary>Yalnızca Mach3'te o an yüklü dosyayı verir; istemci yol belirtemez.</summary>
        void DosyaGonder(NetworkStream s, Dictionary<string, string> b)
        {
            string a;
            if (!b.TryGetValue("x-anahtar", out a) || a != _anahtar) { Yanit(s, "403 Forbidden", "text/plain", new byte[0]); return; }
            string yol = _dosya();
            if (yol.Length == 0) { Yanit(s, "404 Not Found", "text/plain", new byte[0]); return; }
            FileStream f;
            try { f = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
            catch (Exception) { Yanit(s, "404 Not Found", "text/plain", new byte[0]); return; }
            using (f)
            {
                long kalan = f.Length;
                if (kalan > AzamiDosya) { Yanit(s, "413 Payload Too Large", "text/plain", new byte[0]); return; }
                Baslik(s, "200 OK", "application/octet-stream", kalan);
                byte[] t = new byte[65536];
                int n;
                while (kalan > 0 && (n = f.Read(t, 0, (int)Math.Min(t.Length, kalan))) > 0) { s.Write(t, 0, n); kalan -= n; }
            }
        }

        void Oturum(TcpClient c, NetworkStream s)
        {
            string ip = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString();
            c.ReceiveTimeout = 15000;      // istemci saniyede bir yoklama gönderir
            Istemci i = new Istemci(Interlocked.Increment(ref _sayac), ip, c, s);
            bool kayitli = false;
            Is(i.YazmaDongusu);
            try
            {
                string m;
                while (!_kapandi && (m = CerceveOku(s, i)) != null)
                {
                    if (m.StartsWith("yokla ")) { i.Gonder("{\"t\":\"yokla\",\"n\":" + Sayi(m.Substring(6)) + "}"); continue; }
                    if (!i.Girdi)
                    {
                        string hata = Giris(ip, m);
                        if (hata == null)
                            lock (_istemciler)
                            {
                                if (_istemciler.Count >= AzamiIstemci) hata = "Çok fazla cihaz bağlı.";
                                else { _istemciler[i.No] = i; kayitli = true; i.Girdi = true; }
                            }
                        if (hata != null) { i.Gonder("{\"t\":\"giris\",\"tamam\":false,\"mesaj\":\"" + hata + "\"}"); continue; }
                        i.Gonder("{\"t\":\"giris\",\"tamam\":true,\"anahtar\":\"" + _anahtar + "\"}");
                        _komut(i, "baglandi");
                        continue;
                    }
                    _komut(i, m);
                }
            }
            finally
            {
                if (kayitli) { lock (_istemciler) _istemciler.Remove(i.No); _koptu(i); }
                i.Kapat();
            }
        }

        static string Sayi(string s)
        {
            long n;
            return long.TryParse(s, out n) ? n.ToString() : "0";
        }

        string Giris(string ip, string m)
        {
            lock (_yanlis)
            {
                int[] y;
                int simdi = Environment.TickCount;
                if (_yanlis.TryGetValue(ip, out y))
                {
                    if (unchecked(simdi - y[1]) > 30000) { _yanlis.Remove(ip); y = null; }
                    else if (y[0] >= 5) return "Çok fazla yanlış PIN. 30 saniye bekleyin.";
                }
                if (m == "giris " + _pin) { _yanlis.Remove(ip); return null; }
                if (y == null) { if (_yanlis.Count > 200) _yanlis.Clear(); y = new int[2]; _yanlis[ip] = y; }
                y[0]++; y[1] = simdi;
                return "PIN yanlış.";
            }
        }

        // ---- HTTP / WebSocket çerçeveleri ---------------------------------
        static bool BaslikOku(Stream s, out string ilk, out Dictionary<string, string> b)
        {
            ilk = null; b = new Dictionary<string, string>();
            StringBuilder t = new StringBuilder();
            while (t.Length < 8192)
            {
                int c = s.ReadByte();
                if (c < 0) return false;
                t.Append((char)c);
                if (c == '\n' && t.Length >= 4 && t[t.Length - 2] == '\r' && t[t.Length - 3] == '\n')
                {
                    string[] satirlar = t.ToString().Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                    if (satirlar.Length == 0) return false;
                    ilk = satirlar[0];
                    for (int i = 1; i < satirlar.Length; i++)
                    {
                        int k = satirlar[i].IndexOf(':');
                        if (k > 0) b[satirlar[i].Substring(0, k).Trim().ToLowerInvariant()] = satirlar[i].Substring(k + 1).Trim();
                    }
                    return true;
                }
            }
            return false;
        }

        static void Yanit(Stream s, string durum, string tur, byte[] govde)
        {
            Baslik(s, durum, tur, govde.Length);
            s.Write(govde, 0, govde.Length); s.Flush();
        }

        static void Baslik(Stream s, string durum, string tur, long boy)
        {
            byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 " + durum + "\r\nContent-Type: " + tur + "\r\nContent-Length: " + boy
                + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nConnection: close\r\n\r\n");
            s.Write(h, 0, h.Length);
        }

        static bool Tam(Stream s, byte[] b, int n)
        {
            int o = 0;
            while (o < n) { int k = s.Read(b, o, n - o); if (k <= 0) return false; o += k; }
            return true;
        }

        /// <summary>Bir metin mesajı okur; bağlantı bittiyse ya da çerçeve bozuksa null.</summary>
        static string CerceveOku(Stream s, Istemci i)
        {
            byte[] b = new byte[8];
            while (true)
            {
                if (!Tam(s, b, 2)) return null;
                int islem = b[0] & 15, n = b[1] & 127;
                if ((b[0] & 0x80) == 0 || (b[1] & 0x80) == 0) return null;   // parçalı ya da maskesiz
                if (n == 126) { if (!Tam(s, b, 2)) return null; n = b[0] << 8 | b[1]; }
                else if (n == 127) return null;
                if (n > AzamiMesaj) return null;
                byte[] maske = new byte[4], veri = new byte[n];
                if (!Tam(s, maske, 4) || !Tam(s, veri, n)) return null;
                for (int k = 0; k < n; k++) veri[k] ^= maske[k & 3];
                if (islem == 8) return null;
                if (islem == 1) return Encoding.UTF8.GetString(veri);
                if (islem == 9) i.Pong(veri);
            }
        }
    }

    /// <summary>Bir telefon. Yazma ayrı iş parçacığındadır: yavaş telefon kimseyi bekletmez.</summary>
    public sealed class Istemci
    {
        public readonly int No;
        public readonly string Ip;
        public volatile bool Girdi;
        readonly TcpClient _c;
        readonly NetworkStream _s;
        readonly Queue<byte[]> _kuyruk = new Queue<byte[]>();
        readonly AutoResetEvent _var = new AutoResetEvent(false);
        byte[] _durum;             // yalnızca EN SON durum tutulur, birikme olmaz
        volatile bool _kapali;

        public Istemci(int no, string ip, TcpClient c, NetworkStream s) { No = no; Ip = ip; _c = c; _s = s; }

        static byte[] Cerceve(int islem, byte[] v)
        {
            int bas = v.Length < 126 ? 2 : 4;
            byte[] f = new byte[bas + v.Length];
            f[0] = (byte)(0x80 | islem);
            if (bas == 2) f[1] = (byte)v.Length;
            else { f[1] = 126; f[2] = (byte)(v.Length >> 8); f[3] = (byte)v.Length; }
            Buffer.BlockCopy(v, 0, f, bas, v.Length);
            return f;
        }

        void Ekle(byte[] f)
        {
            lock (_kuyruk) { if (_kuyruk.Count > 100) { Kapat(); return; } _kuyruk.Enqueue(f); }
            _var.Set();
        }

        public void Gonder(string m) { Ekle(Cerceve(1, Encoding.UTF8.GetBytes(m))); }
        public void Pong(byte[] v) { Ekle(Cerceve(10, v)); }

        public void Durum(string m)
        {
            byte[] f = Cerceve(1, Encoding.UTF8.GetBytes(m));
            lock (_kuyruk) _durum = f;
            _var.Set();
        }

        public void YazmaDongusu()
        {
            try
            {
                while (!_kapali)
                {
                    _var.WaitOne(1000);
                    while (!_kapali)
                    {
                        byte[] f;
                        lock (_kuyruk)
                        {
                            if (_kuyruk.Count > 0) f = _kuyruk.Dequeue();
                            else { f = _durum; _durum = null; }
                        }
                        if (f == null) break;
                        _s.Write(f, 0, f.Length);
                    }
                }
            }
            catch (Exception) { Kapat(); }
        }

        public void Kapat()
        {
            _kapali = true;
            try { _c.Close(); } catch (Exception) { }
            _var.Set();
        }
    }
}

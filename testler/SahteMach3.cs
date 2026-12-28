// Eklentiyi Mach3'ün yaptığı gibi yükler: LoadLibrary + aynı işlev adları,
// aynı sıra, saniyede 10 Update, Windows mesaj döngüsü. Tezgâh gerekmez.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class SahteMach3
{
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string y);
    [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string a);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void V();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void VP(IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr PP(IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] delegate bool Init(IntPtr a, IntPtr b, IntPtr c, IntPtr d);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Dg(short k);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate double Dr(short k);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Dy(short k, double d);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] delegate bool Ld(short k);
    [DllImport("kernel32")] static extern IntPtr VirtualAlloc(IntPtr a, IntPtr n, uint t, uint p);
    [DllImport("kernel32")] static extern void GetSystemTimePreciseAsFileTime(out long t);   // UtcNow 15 ms'lik adımlarla ilerler
    static double Simdi() { long t; GetSystemTimePreciseAsFileTime(out t); return t / 10000.0 - 11644473600000.0; }
    static IntPtr _h; static int _ana;
    /// <summary>Aynı süreçteki .NET kendi işaretçisini tanıyıp geri çevirir; araya yerel "jmp" koyup Mach3'teki gibi gerçek C işlevi yap.</summary>
    static IntPtr Yerel(Delegate d)
    {
        IntPtr hedef = Marshal.GetFunctionPointerForDelegate(d), k = VirtualAlloc(IntPtr.Zero, (IntPtr)16, 0x3000, 0x40);
        Marshal.WriteByte(k, 0xE9); Marshal.WriteInt32(k, 1, hedef.ToInt32() - k.ToInt32() - 5);
        return k;
    }
    static T Al<T>(string ad) where T : class
    {
        IntPtr p = GetProcAddress(_h, ad);
        if (p == IntPtr.Zero) throw new Exception("Defective Plugin: " + ad);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
    }
    static void Ana() { if (Environment.CurrentManagedThreadId != _ana) { Console.WriteLine("HATA: ana is parcacigi disindan cagri"); Environment.Exit(3); } }

    [STAThread]
    static int Main(string[] a)
    {
        _ana = Environment.CurrentManagedThreadId;
        SahteMakine m = new SahteMakine(); m.Konum[0] = 512.25; m.Konum[1] = 1040; m.Konum[2] = -12.5; m.Ofset[0] = 500; m.Ofset[1] = 1000;
        Stopwatch s = Stopwatch.StartNew();
        m.Olay = delegate(string o) { Console.WriteLine(Simdi().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + o); };
        _h = LoadLibrary(a[0]);
        if (_h == IntPtr.Zero) { Console.WriteLine("YUKLENEMEDI " + Marshal.GetLastWin32Error()); return 2; }
        Dg dg = delegate(short k) { Ana(); m.Dugme(k); }; Dr dr = delegate(short k) { Ana(); return m.Dro(k); };
        Dy dy = delegate(short k, double d) { Ana(); m.DroYaz(k, d); }; Ld ld = delegate(short k) { Ana(); return m.Led(k); };
        VP kod = delegate(IntPtr p) { Ana(); m.Mdi(Marshal.PtrToStringAnsi(p)); };
        bool init = Al<Init>("InitControl")(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (!init) { Console.WriteLine("HATA: hareket karti sayildi"); return 4; }
        Al<VP>("SetDoButton")(Yerel(dg)); Al<VP>("SetSetDRO")(Yerel(dy));
        Al<VP>("SetGetDRO")(Yerel(dr)); Al<VP>("SetGetLED")(Yerel(ld));
        Al<VP>("SetCode")(Yerel(kod));
        Console.WriteLine("AD " + Marshal.PtrToStringAnsi(Al<PP>("SetProName")(Marshal.StringToHGlobalAnsi("Mach3Mill"))));
        Al<V>("Reset")(); Al<V>("PostInitControl")();
        V guncelle = Al<V>("Update"), dur = Al<V>("StopPlug"), ayar = Al<V>("Config");
        Timer t = new Timer(); t.Interval = 100; t.Tick += delegate { guncelle(); }; t.Start();
        double son = 0; Timer f = new Timer(); f.Interval = 10;
        f.Tick += delegate { double n = s.Elapsed.TotalSeconds; m.Ilerle(n - son); son = n; }; f.Start();
        double sure = double.Parse(a[1]);
        Timer b = new Timer(); b.Interval = (int)(sure * 1000); b.Tick += delegate { Application.ExitThread(); }; b.Start();
        if (a.Length > 2) { Timer c = new Timer(); c.Interval = 800; c.Tick += delegate { c.Stop(); ayar(); }; c.Start(); }
        Application.Run();
        dur(); Console.WriteLine("KAPANDI"); GC.KeepAlive(dg); GC.KeepAlive(dr); GC.KeepAlive(dy); GC.KeepAlive(ld); GC.KeepAlive(kod);
        return 0;
    }
}

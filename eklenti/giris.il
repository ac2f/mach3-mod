// C# doğrudan C işlevi dışa aktaramaz; bu ince katman aktarır ve asıl kodu
// (kaynak olarak gömülü Mach3UzaktanCekirdek.dll) bellekten yükler. Sonuç TEK DLL.
.assembly extern mscorlib { .publickeytoken = (B7 7A 5C 56 19 34 E0 89) .ver 4:0:0:0 }
.assembly extern Mach3UzaktanCekirdek { .ver 0:0:0:0 }
.assembly Mach3Uzaktan { .ver 3:0:0:0 }
.mresource public Mach3UzaktanCekirdek.dll { }
.module Mach3Uzaktan.dll
.subsystem 0x0002
.corflags 0x00000002

.data VT = int32[14]
.vtfixup [14] int32 fromunmanaged at VT

.class private abstract auto ansi sealed Yukleyici extends [mscorlib]System.Object
{
  .field private static class [mscorlib]System.Reflection.Assembly cekirdek

  .method private static class [mscorlib]System.Reflection.Assembly Bul(object g, class [mscorlib]System.ResolveEventArgs a) cil managed
  {
    .maxstack 8
    .locals init (class [mscorlib]System.IO.Stream s, uint8[] b)
    ldarg.1
    callvirt instance string [mscorlib]System.ResolveEventArgs::get_Name()
    ldstr "Mach3UzaktanCekirdek"
    callvirt instance bool [mscorlib]System.String::StartsWith(string)
    brtrue.s BIZIM
    ldnull
    ret
  BIZIM:
    ldsfld class [mscorlib]System.Reflection.Assembly Yukleyici::cekirdek
    brtrue.s VAR
    call class [mscorlib]System.Reflection.Assembly [mscorlib]System.Reflection.Assembly::GetExecutingAssembly()
    ldstr "Mach3UzaktanCekirdek.dll"
    callvirt instance class [mscorlib]System.IO.Stream [mscorlib]System.Reflection.Assembly::GetManifestResourceStream(string)
    stloc.0
    ldloc.0
    callvirt instance int64 [mscorlib]System.IO.Stream::get_Length()
    conv.i4
    newarr [mscorlib]System.Byte
    stloc.1
    ldloc.0
    ldloc.1
    ldc.i4.0
    ldloc.1
    ldlen
    conv.i4
    callvirt instance int32 [mscorlib]System.IO.Stream::Read(uint8[], int32, int32)
    pop
    ldloc.1
    call class [mscorlib]System.Reflection.Assembly [mscorlib]System.Reflection.Assembly::Load(uint8[])
    stsfld class [mscorlib]System.Reflection.Assembly Yukleyici::cekirdek
  VAR:
    ldsfld class [mscorlib]System.Reflection.Assembly Yukleyici::cekirdek
    ret
  }

  .method private static specialname rtspecialname void .cctor() cil managed
  {
    .maxstack 8
    call class [mscorlib]System.AppDomain [mscorlib]System.AppDomain::get_CurrentDomain()
    ldnull
    ldftn class [mscorlib]System.Reflection.Assembly Yukleyici::Bul(object, class [mscorlib]System.ResolveEventArgs)
    newobj instance void [mscorlib]System.ResolveEventHandler::.ctor(object, native int)
    callvirt instance void [mscorlib]System.AppDomain::add_AssemblyResolve(class [mscorlib]System.ResolveEventHandler)
    ret
  }
  // .cctor'u çekirdeğe ilk dokunuştan ÖNCE çalıştırır
  .method assembly static void Hazirla() cil managed noinlining
  { ldsfld class [mscorlib]System.Reflection.Assembly Yukleyici::cekirdek
    pop
    ret }
}
//DISA_AKTARIM

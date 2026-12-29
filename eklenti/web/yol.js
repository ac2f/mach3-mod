// Takım yolu: G-kodu telefonda çözülür (Mach3'e yük binmez) ve canlı konumla çizilir.
// Konumlar İŞ koordinatıdır; Mach3'ün iş DRO'suyla aynı eksen takımı.
const Yol=(()=>{
"use strict";
const bekle=()=>new Promise(r=>setTimeout(r));

// ---- G-kod -> noktalar. tur: 0 hızlı, 1 kesim, 2 atla (çizilmez) ----
async function coz(metin){
  let n=0, boy=4096, P=new Float32Array(boy*3), T=new Uint8Array(boy), S=new Uint32Array(boy);
  let x=null,y=null,z=null, g=0, artimli=false, mutlakIJ=false, birim=1, duz=17, delR=0, delZ=0, geri98=true;
  const uyari=new Set(), kutu=[1e9,1e9,1e9,-1e9,-1e9,-1e9], tum=[1e9,1e9,1e9,-1e9,-1e9,-1e9];
  const genislet=(k,a,b,c)=>{ if(a<k[0])k[0]=a; if(b<k[1])k[1]=b; if(c<k[2])k[2]=c; if(a>k[3])k[3]=a; if(b>k[4])k[4]=b; if(c>k[5])k[5]=c };
  function ekle(a,b,c,tur,satir){
    if(n===boy){ boy*=2; const p=new Float32Array(boy*3),t=new Uint8Array(boy),s=new Uint32Array(boy); p.set(P);t.set(T);s.set(S); P=p;T=t;S=s }
    if(tur===1&&n) genislet(kutu,P[n*3-3],P[n*3-2],P[n*3-1]);
    if(tur===1) genislet(kutu,a,b,c);
    genislet(tum,a,b,c);
    P[n*3]=a; P[n*3+1]=b; P[n*3+2]=c; T[n]=tur; S[n]=satir; n++;
  }
  function yay(hx,hy,hz,w,saat,satir){
    // düzleme göre (a,b) çemberde, c boyunca doğrusal
    const D=duz===17?[0,1,2]:duz===18?[2,0,1]:[1,2,0], b0=[x,y,z], b1=[hx,hy,hz], IJ=[w.I,w.J,w.K];
    const a0=b0[D[0]],o0=b0[D[1]],a1=b1[D[0]],o1=b1[D[1]]; let ma,mo;
    if(w.R!==undefined&&w.I===undefined&&w.J===undefined&&w.K===undefined){
      const r=w.R*birim, da=a1-a0, d=o1-o0, q=Math.hypot(da,d); if(!q) return;
      let h=Math.sqrt(Math.max(0,r*r-q*q/4))/q; if(saat!==(r<0)) h=-h;
      ma=(a0+a1)/2-d*h; mo=(o0+o1)/2+da*h;
    }else{
      const i=(IJ[D[0]]||0)*birim, j=(IJ[D[1]]||0)*birim, hata=(p,q)=>Math.abs(Math.hypot(a0-p,o0-q)-Math.hypot(a1-p,o1-q));
      let mut=mutlakIJ;
      if(hata(mut?i:a0+i,mut?j:o0+j)>.05&&hata(mut?a0+i:i,mut?o0+j:j)<.02) mut=!mut;   // Mach3 IJ kipi dosyada yazmaz
      ma=mut?i:a0+i; mo=mut?j:o0+j;
    }
    const r=Math.hypot(a0-ma,o0-mo); if(!(r>0)||r>1e7){ ekle(hx,hy,hz,1,satir); return }
    let t0=Math.atan2(o0-mo,a0-ma), f=Math.atan2(o1-mo,a1-ma)-t0;
    if(saat){ while(f>=-1e-7) f-=2*Math.PI } else while(f<=1e-7) f+=2*Math.PI;
    const m=Math.min(360,Math.max(2,Math.ceil(Math.abs(f)/(2*Math.acos(Math.max(.5,1-.02/r))))));
    for(let k=1;k<m;k++){ const t=t0+f*k/m,b=[0,0,0]; b[D[0]]=ma+r*Math.cos(t); b[D[1]]=mo+r*Math.sin(t); b[D[2]]=b0[D[2]]+(b1[D[2]]-b0[D[2]])*k/m; ekle(b[0],b[1],b[2],1,satir) }
    ekle(hx,hy,hz,1,satir);
  }
  const yorum=[]; let takim;                 // {s:satır, y:yazı, onemli}: yorumlar, takım değişimi, program duruşu
  const satirlar=metin.split(/\r\n|\n|\r/), re=/([A-Z])\s*([-+]?(?:\d+\.?\d*|\.\d+))/g;
  let son=performance.now();
  for(let i=0;i<satirlar.length;i++){
    if((i&255)===0&&performance.now()-son>25){ await bekle(); son=performance.now() }   // ACİL düğmesi hep yanıt versin
    let s=satirlar[i], not=""; if(!s) continue;
    if(s.includes("(")||s.includes(";")) s=s.replace(/\(([^)]*)\)?|;(.*)/g,(_,a,b)=>{ const t=(a===undefined?b:a).replace(/^\s*MSG\s*,/i,"").trim(); if(t) not+=(not?" · ":"")+t; return "" });
    const yorumYeri=yorum.length; if(not) yorum.push({s:i+1,y:not,onemli:false});
    s=s.toUpperCase(); if(s.trimStart()[0]==="%"||s.trimStart()[0]==="/") continue;
    if(/[#\[]/.test(s)){ uyari.add("değişken/ifade"); continue }
    const w={}, G=[]; let m, bitti=false, olay=0; re.lastIndex=0;
    while((m=re.exec(s))){ const v=+m[2]; if(m[1]==="G") G.push(v); else if(m[1]==="M"){ if(v===2||v===30) bitti=true; else if(v===6) olay=1; else if(v===0||v===1) olay=2; else if(v===98||v===97) uyari.add("alt program") } else w[m[1]]=v }
    if(w.T!==undefined) takim=w.T;
    if(olay){ const y=(olay===1?"Takım değiştir"+(takim===undefined?"":": T"+takim):"Program burada duraklar")+(not?" · "+not:""); yorum[yorumYeri]={s:i+1,y,onemli:true} }
    let atla=false;
    for(const v of G){
      if(v===0||v===1||v===2||v===3) g=v;
      else if(v===17||v===18||v===19) duz=v; else if(v===20) birim=25.4; else if(v===21) birim=1;
      else if(v===90) artimli=false; else if(v===91) artimli=true; else if(v===90.1) mutlakIJ=true; else if(v===91.1) mutlakIJ=false;
      else if(v===73||(v>=81&&v<=89)) { g=v; delR=z||0; delZ=z||0 } else if(v===80) g=0; else if(v===98) geri98=true; else if(v===99) geri98=false;
      else if(v===4||v===10||v===28||v===30||v===53) atla=true;
      else if(v===92||v===52||v===51||v===68||v===16){ uyari.add("G"+v); if(v===92||v===52) atla=true }
    }
    if(!atla&&(w.X!==undefined||w.Y!==undefined||w.Z!==undefined||((g===2||g===3)&&(w.I!==undefined||w.J!==undefined)))){
      const yeni=(v,e)=>v===undefined?e:artimli?(e||0)+v*birim:v*birim;
      if(g>=73){
        const hx=yeni(w.X,x)||0, hy=yeni(w.Y,y)||0, ilk=z||0;
        if(w.R!==undefined) delR=w.R*birim; if(w.Z!==undefined) delZ=w.Z*birim;
        ekle(hx,hy,ilk,x===null||y===null?2:0,i+1); ekle(hx,hy,delR,0,i+1); ekle(hx,hy,delZ,1,i+1);
        x=hx;y=hy;z=geri98?Math.max(ilk,delR):delR; ekle(x,y,z,0,i+1);
      }else{
        const hx=yeni(w.X,x), hy=yeni(w.Y,y), hz=yeni(w.Z,z);
        if(x===null||y===null||z===null){ if(hx!==null&&hy!==null) ekle(hx,hy,hz||0,x===null||y===null?2:g?1:0,i+1) }
        else if(g===2||g===3) yay(hx,hy,hz,w,g===2,i+1);
        else ekle(hx,hy,hz,g?1:0,i+1);
        x=hx;y=hy;z=hz;
      }
    }
    if(bitti) break;
  }
  return {n,P,T,S,kutu:kutu[0]<=kutu[3]?kutu:n?tum:null,uyari:[...uyari],satirSayisi:satirlar.length,satirlar,yorum};
}

// ---- çizim: alt katman yol (seyrek), üst katman takım (her durumda) ----
const $=id=>document.getElementById(id), RENK={hizli:"#4a5660",kesim:"#6fb7e8",biten:"#58c08a",takim:"#f2b134",cizgi:"#3a434a"};
let yol=null, egik=false, takip=false, ol=1,kx=0,ky=0, cizili=null, biten=0, acik=false, W=0,H=0,dpr=1, bekleyen=0, uc=null, satir=0, isaretli=null;
const C30=Math.cos(Math.PI/6);
const u=(x,y)=>egik?(x-y)*C30:x, v=(x,y,z)=>egik?(x+y)*.5+z:y;

function boyut(){
  const k=$("tuval"); W=k.clientWidth; H=k.clientHeight; dpr=Math.min(2,devicePixelRatio||1);
  for(const c of [$("yolc"),$("ucc")]){ c.width=W*dpr; c.height=H*dpr }
}
function sigdir(){
  if(!W) return;
  const k=yol&&yol.kutu||[-50,-50,0,50,50,0]; let a=1e9,b=1e9,c=-1e9,d=-1e9;
  for(let i=0;i<8;i++){ const x=k[i&1?3:0],y=k[i&2?4:1],z=k[i&4?5:2],p=u(x,y),q=v(x,y,z); a=Math.min(a,p);c=Math.max(c,p);b=Math.min(b,q);d=Math.max(d,q) }
  const h=H-46;   // altta düğmeler var
  ol=Math.min((W-36)/Math.max(c-a,.5),(h-28)/Math.max(d-b,.5)); kx=W/2-(a+c)/2*ol; ky=h/2+(b+d)/2*ol; tamCiz();
}
function parca(c,i0,i1,tur,renk,kal){       // [i0,i1) parçaları; pikselden kısa olanları birleştirir
  const {P,T}=yol; c.strokeStyle=renk; c.lineWidth=kal; c.beginPath(); let px=0,py=0,ac=false,say=0;
  for(let i=Math.max(1,i0);i<i1;i++){
    if(T[i]!==tur){ if(ac){ c.lineTo(px,py); ac=false } continue }
    const j=i*3;
    if(!ac){ px=kx+u(P[j-3],P[j-2])*ol; py=ky-v(P[j-3],P[j-2],P[j-1])*ol; c.moveTo(px,py); ac=true; var sx=px,sy=py }
    px=kx+u(P[j],P[j+1])*ol; py=ky-v(P[j],P[j+1],P[j+2])*ol;
    if(Math.abs(px-sx)+Math.abs(py-sy)>.7){ c.lineTo(px,py); sx=px; sy=py; if(++say>4000){ c.stroke(); c.beginPath(); c.moveTo(px,py); say=0 } }
  }
  if(ac) c.lineTo(px,py);
  c.stroke();
}
function bitenSira(){                        // yürütülen satıra kadarki nokta sayısı
  if(!yol) return 0; let a=0,b=yol.n; while(a<b){ const o=(a+b)>>1; if(yol.S[o]<=satir) a=o+1; else b=o } return a;
}
function tamCiz(){
  clearTimeout(bekleyen); bekleyen=0; if(!acik||!W) return;
  const e=$("yolc"), c=e.getContext("2d"); e.style.transform="none"; c.setTransform(dpr,0,0,dpr,0,0); c.clearRect(0,0,W,H); c.lineJoin="round";
  c.strokeStyle=RENK.cizgi; c.lineWidth=1; c.beginPath();
  const s=Math.max(W,H)/ol*2; for(const [a,b] of [[1,0],[0,1]]){ c.moveTo(kx-u(a*s,b*s)*ol,ky+v(a*s,b*s,0)*ol); c.lineTo(kx+u(a*s,b*s)*ol,ky-v(a*s,b*s,0)*ol) } c.stroke();
  c.fillStyle="#9aa6ad"; c.font="12px sans-serif"; c.fillText("X0 Y0",kx+5,ky-5); if(!egik) c.fillText("Gitmek için bir noktaya dokunun",8,18);
  biten=bitenSira();
  if(yol){ parca(c,0,yol.n,0,RENK.hizli,1); parca(c,biten,yol.n,1,RENK.kesim,1.4); parca(c,0,biten,1,RENK.biten,2) }
  cizili={ol,kx,ky}; ucCiz();
}
function oynat(){                            // parmak hareketi: hazır resmi kaydır, durunca yeniden çiz
  if(cizili){ const s=ol/cizili.ol; $("yolc").style.transform=`translate(${kx-cizili.kx*s}px,${ky-cizili.ky*s}px) scale(${s})` }
  ucCiz(); clearTimeout(bekleyen); bekleyen=setTimeout(tamCiz,90);
}
function ucCiz(){
  const c=$("ucc").getContext("2d"); c.setTransform(dpr,0,0,dpr,0,0); c.clearRect(0,0,W,H);
  if(isaretli){ const x=kx+u(isaretli[0],isaretli[1])*ol, y=ky-v(isaretli[0],isaretli[1],0)*ol; c.strokeStyle=c.fillStyle="#ff7a6e"; c.lineWidth=2; c.beginPath(); c.arc(x,y,11,0,7); c.stroke(); c.beginPath(); c.arc(x,y,3,0,7); c.fill() }
  if(!uc) return;
  const x=kx+u(uc[0],uc[1])*ol, y=ky-v(uc[0],uc[1],uc[2])*ol;
  if(x<0||y<0||x>W||y>H){                    // görüntü dışında: kenarda yönünü göster
    const a=Math.atan2(y-H/2,x-W/2), k=Math.min((W/2-14)/Math.abs(Math.cos(a)||1e-9),(H/2-14)/Math.abs(Math.sin(a)||1e-9));
    c.save(); c.translate(W/2+Math.cos(a)*k,H/2+Math.sin(a)*k); c.rotate(a); c.fillStyle=RENK.takim; c.beginPath(); c.moveTo(10,0); c.lineTo(-7,8); c.lineTo(-7,-8); c.fill(); c.restore(); return;
  }
  c.strokeStyle="#14171a"; c.lineWidth=5; const sek=()=>{ c.beginPath(); c.arc(x,y,8,0,7); c.moveTo(x-15,y); c.lineTo(x+15,y); c.moveTo(x,y-15); c.lineTo(x,y+15); c.stroke() };
  sek(); c.strokeStyle=RENK.takim; c.lineWidth=2; sek();
}
function durum(d){
  uc=d.is; satir=d.satir; if(!acik||!W) return; kodDurum();
  const b=bitenSira();
  if(yol&&cizili&&!bekleyen){
    if(b<biten) return tamCiz();
    if(b>biten){ const c=$("yolc").getContext("2d"); parca(c,biten,b,1,RENK.biten,2); biten=b }
  }
  if(takip){ const x=kx+u(uc[0],uc[1])*ol, y=ky-v(uc[0],uc[1],uc[2])*ol; if(x<W*.15||x>W*.85||y<H*.15||y>H*.85){ kx+=W/2-x; ky+=H/2-y; return tamCiz() } }
  ucCiz(); bilgi();
}

// ---- satır listesi: yalnız görünen satırlar çizilir, 300 bin satırda da akar ----
let kodda=false, tumu=false, elle=-1e9, sonVurgu=-1;
const AZAMI_BOY=8e6;                         // tarayıcının kaldırdığı öğe yüksekliği sınırlı
function yorumSira(){                        // yürütülen satırdan önceki son yorum; yoksa -1
  if(!yol||!(satir>0)) return -1; let a=0,b=yol.yorum.length; while(a<b){ const o=(a+b)>>1; if(yol.yorum[o].s<=satir) a=o+1; else b=o } return a-1;
}
function kodCiz(kaydir){
  if(!kodda||!acik) return;
  const k=$("kod"), ic=$("kodic"), n=yol?(tumu?yol.satirlar.length:yol.yorum.length):0, R=tumu?30:50, gor=k.clientHeight;
  $("kodbos").hidden=n>0; $("kodbos").textContent=!dosya.ad?"Mach3'te yüklü dosya yok.":!yol?(hata||"Yükleniyor…"):"Bu dosyada yorum satırı yok.";
  const gercek=n*R+60, boy=Math.min(AZAMI_BOY,gercek); ic.style.height=boy+"px";
  const carp=boy>gor?(gercek-gor)/(boy-gor):1, v=tumu?(satir>0?satir-1:-1):yorumSira();
  if(kaydir&&v>=0) k.scrollTop=Math.max(0,(v*R-gor/3)/carp);
  sonVurgu=v;
  const ust=k.scrollTop*carp, i0=Math.max(0,Math.floor(ust/R)), i1=Math.min(n,Math.ceil((ust+gor)/R)+1), l=[];
  for(let i=i0;i<i1;i++){
    const y=tumu?null:yol.yorum[i], d=document.createElement("div"), no=document.createElement("span"), t=document.createElement("b");
    no.textContent=tumu?i+1:y.s; t.textContent=tumu?yol.satirlar[i].slice(0,300):y.y;
    d.className=(i===v?"su ":"")+(tumu?(/[(;]/.test(yol.satirlar[i])?"not":""):y.onemli?"onemli":""); d.style.height=R+"px";
    d.style.top=(k.scrollTop+i*R-ust)+"px"; d.append(no,t); l.push(d);
  }
  $("kodsatir").className=tumu?"tumu":""; $("kodsatir").replaceChildren(...l);
}
function kodDurum(){                         // program ilerledikçe
  const i=yorumSira(), y=i<0?"":yol.yorum[i].y, e=$("yolyorum");
  if(e.textContent!==y) e.textContent=y; e.hidden=!y||kodda;
  if(kodda&&(tumu?(satir>0?satir-1:-1):i)!==sonVurgu) kodCiz(performance.now()-elle>5000);
}
function kodYap(b,t){
  kodda=b; tumu=t; elle=-1e9; $("kod").hidden=!b;
  for(const [ad,g] of [["yolkod",!b],["yolsigdir",!b],["yoltakip",!b],["yolegik",!b],["kodcizim",b],["kodyorum",b],["kodtumu",b]]) $(ad).hidden=!g;
  $("kodyorum").setAttribute("aria-pressed",!t); $("kodtumu").setAttribute("aria-pressed",t);
  if(b){ $("kod").scrollTop=0; kodCiz(true) } kodDurum();
}

// ---- dosya ----
let dosya={ad:"",imza:""}, yuklu="", hata="", yukleniyor=false, anahtar="";
const mm=a=>a.toFixed(1).replace(".",",");
function bilgi(){
  let s;
  if(!dosya.ad) s="Mach3'te yüklü dosya yok. Takımın konumu yine de gösterilir.";
  else if(hata) s=dosya.ad+": "+hata;
  else if(yukleniyor||!yol) s=dosya.ad+" yükleniyor…";
  else{ const k=yol.kutu;
    s=dosya.ad+" · satır "+Math.min(satir,yol.satirSayisi)+"/"+yol.satirSayisi+(k?` · X ${mm(k[0])}…${mm(k[3])} · Y ${mm(k[1])}…${mm(k[4])} · Z ${mm(k[2])}…${mm(k[5])}`:"");
    if(yol.uyari.length) s+=" · Çizim eksik olabilir: "+yol.uyari.join(", ") }
  if($("yolbilgi").textContent!==s){ $("yolbilgi").textContent=s; if(!yol) kodCiz() }
}
function metinYap(b){                        // yorumlardaki Türkçe harfler: UTF-8 değilse Windows Türkçesi
  try{ return new TextDecoder("utf-8",{fatal:true}).decode(b) }catch(e){ return new TextDecoder("windows-1254").decode(b) }
}
async function yukle(){
  if(!acik||yukleniyor||!anahtar) return;
  if(!dosya.ad){ if(yol){ yol=null; yuklu=""; tamCiz(); kodDurum() } hata=""; return bilgi() }
  const istenen=dosya.ad+dosya.imza; if(yuklu===istenen) return;
  yukleniyor=true; hata=""; yol=null; tamCiz(); bilgi();
  try{
    const y=await fetch("/dosya",{headers:{"X-Anahtar":anahtar}});
    if(!y.ok) throw new Error(y.status===413?"dosya çok büyük (40 MB üstü).":"dosya okunamadı.");
    const c=await coz(metinYap(await y.arrayBuffer()));
    if(istenen===dosya.ad+dosya.imza){ yol=c; yuklu=istenen; if(!c.n) hata="çizilecek hareket bulunamadı." }
  }catch(e){ hata=e instanceof TypeError?"bağlantı koptu.":e.message; yuklu="" }
  yukleniyor=false; bilgi();
  if(istenen!==dosya.ad+dosya.imza) return yukle();
  sigdir(); $("kod").scrollTop=0; kodCiz(true); kodDurum();
}

// ---- parmak ----
const parmak=new Map();
let dokunma=null;                            // kısa dokunuş = "buraya git"
function dokun(x,y,git){
  if(egik) return mesaj("Nokta seçmek için 3B'yi kapatın.");
  let a=(x-kx)/ol, b=(ky-y)/ol, k=false, en=14/ol; const bak=(p,q)=>{ const m=Math.hypot(p-(x-kx)/ol,q-(ky-y)/ol); if(m<en){ en=m; a=p; b=q; k=true } };
  bak(0,0); if(yol) for(let i=0;i<yol.n;i++) bak(yol.P[i*3],yol.P[i*3+1]);      // yakındaki köşeye yapış
  git([a,b,k]);
}
function kur(git){
  const t=$("tuval");
  t.onpointerdown=o=>{ dokunma=parmak.size||o.button?null:[o.pointerId,o.clientX,o.clientY,performance.now()]; parmak.set(o.pointerId,[o.offsetX,o.offsetY]); try{t.setPointerCapture(o.pointerId)}catch(e){} };
  t.onpointermove=o=>{
    const e=parmak.get(o.pointerId); if(!e) return; if(dokunma){ if(Math.hypot(o.clientX-dokunma[1],o.clientY-dokunma[2])<8) return; dokunma=null } const r=t.getBoundingClientRect(), y=[o.clientX-r.left,o.clientY-r.top];
    if(parmak.size===1){ kx+=y[0]-e[0]; ky+=y[1]-e[1]; if(takip&&Math.hypot(y[0]-e[0],y[1]-e[1])>2) takipYap(false) }
    else if(parmak.size===2){
      const b=[...parmak].find(p=>p[0]!==o.pointerId)[1], s=Math.hypot(y[0]-b[0],y[1]-b[1])/Math.max(1,Math.hypot(e[0]-b[0],e[1]-b[1]));
      buyut(s,(y[0]+b[0])/2,(y[1]+b[1])/2); kx+=(y[0]-e[0])/2; ky+=(y[1]-e[1])/2;
    }
    parmak.set(o.pointerId,y); oynat();
  };
  t.onpointerup=o=>{ parmak.delete(o.pointerId); const d=dokunma; dokunma=null; if(d&&d[0]===o.pointerId&&performance.now()-d[3]<600){ const r=t.getBoundingClientRect(); dokun(o.clientX-r.left,o.clientY-r.top,git) } };
  t.onpointercancel=t.onlostpointercapture=o=>parmak.delete(o.pointerId);
  t.onwheel=o=>{ o.preventDefault(); const r=t.getBoundingClientRect(); buyut(Math.exp(-o.deltaY*.0015),o.clientX-r.left,o.clientY-r.top); oynat() };
  $("yolegik").onclick=()=>{ egik=!egik; $("yolegik").setAttribute("aria-pressed",egik); sigdir() };
  $("yolsigdir").onclick=sigdir;
  $("yolkod").onclick=()=>kodYap(true,false); $("kodcizim").onclick=()=>kodYap(false,false); $("kodyorum").onclick=()=>kodYap(true,false); $("kodtumu").onclick=()=>kodYap(true,true);
  $("kod").onscroll=()=>kodCiz(false); $("kod").onpointerdown=$("kod").onwheel=()=>{ elle=performance.now() };
  $("kodsatir").onclick=o=>{ const d=o.target.closest("div"), t=d&&d.lastChild; if(t&&(t.scrollWidth>t.clientWidth||t.scrollHeight>t.clientHeight+2)) mesaj(t.textContent) };
  $("yoltakip").onclick=()=>takipYap(!takip);
  new ResizeObserver(()=>{ if(!acik) return; const w=W,h=H; boyut(); kodCiz(); if(!w||Math.abs(w-W)>40||Math.abs(h-H)>120) sigdir(); else tamCiz() }).observe(t);
}
function takipYap(b){ takip=b; $("yoltakip").setAttribute("aria-pressed",b); if(b&&uc){ const x=kx+u(uc[0],uc[1])*ol,y=ky-v(uc[0],uc[1],uc[2])*ol; kx+=W/2-x; ky+=H/2-y; tamCiz() } }
function buyut(s,x,y){ const e=ol; ol=Math.min(400,Math.max(.005,ol*s)); s=ol/e; kx=x-(x-kx)*s; ky=y-(y-ky)*s }
return {
  kur, durum, coz,
  isaret(p){ if(String(p)===String(isaretli)) return; isaretli=p; if(acik&&W) ucCiz() },
  goster(b){ acik=b; if(b){ boyut(); sigdir(); bilgi(); yukle(); kodCiz(true) } },
  dosyaGeldi(d){ dosya=d; bilgi(); yukle() },
  anahtarGeldi(a){ anahtar=a; hata=""; yukle() },
  bak(){ return {yol,ol,kx,ky,biten,uc,acik,W,H} }
};
})();

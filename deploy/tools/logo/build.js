
// node build.js <out folder>: every raster of the logo, the mascot and the icons, plus a preview of all themes
const {chromium}=require('playwright'),fs=require('fs'),path=require('path');const L=require('./lib.js');
const out=process.argv[2];fs.mkdirSync(out,{recursive:true});
(async()=>{const b=await chromium.launch();const p=await b.newPage({deviceScaleFactor:1});
 await p.setContent(`<style>${L.css}</style><span style="font-family:Unc">a</span><span style="font-family:CinD">a</span><span style="font-family:Cin">a</span>`);await p.evaluate(()=>document.fonts.ready);
 const only=process.env.ONLY&&new RegExp(process.env.ONLY);
 const shot=async(svg,w,h,file)=>{if(only&&!only.test(file))return;/* still drawn above: the panes depend on the order */await p.setViewportSize({width:w,height:h});await p.evaluate(([s,w,h])=>{document.body.style.cssText='margin:0;background:transparent';document.body.innerHTML=s.replace('<svg ',`<svg width="${w}" height="${h}" style="display:block" `)},[svg,w,h]);await p.evaluate(()=>document.fonts.ready);await p.screenshot({path:path.join(out,file),omitBackground:true})};
 const list=[{id:'rainbow',name:'Arc-en-ciel',bg:'#120a1b',accent:'#ffc62b'},...L.THEMES];
 for(const t of list){const light=parseInt(t.bg.slice(1,3),16)>150;/* the full lettering reads better on a light header */ const sm=light?{a:L.wordA,b:L.wordB}:{a:L.smallA,b:L.smallB};const q=t.id=='rainbow'?L.RAINP:L.pal(t);
  await shot(L.markA(q,t.accent),360,360,`${t.id}-a-mark.png`);await shot(L.wordA(q.wA),L.WW,L.WH,`${t.id}-a-word.png`);
  await shot(sm.a(q.wA),L.WW/2,L.WH/2,`${t.id}-a-small.png`);if(q.wB){await shot(L.markB(q,t.accent),360,360,`${t.id}-b-mark.png`);await shot(L.wordB(q.wB),L.WW,L.WH,`${t.id}-b-word.png`)}}
 const names=['welcome','listening','searching','asleep','oops','bravo'];for(let i=0;i<6;i++)await shot(L.pose(L.M[i][2]),440,420,`owl-${names[i]}.png`);
 for(const s of[256,128,64])await shot(L.icoBig,s,s,`ico-${s}.png`);for(const s of[48,40,32,24,20,16])await shot(L.icoSmall,s,s,`ico-${s}.png`);
 await shot(L.icoTile(.95),512,512,'icon-512.png');await shot(L.icoTile(.95),192,192,'icon-192.png');await shot(L.icoTile(.95),180,180,'apple-touch-icon.png');await shot(L.icoTile(.78),512,512,'icon-maskable.png');
 const im=f=>'data:image/png;base64,'+fs.readFileSync(path.join(out,f)).toString('base64');
 const cell=(t,v)=>`<div style="display:flex;align-items:center;gap:10px;padding:14px 18px;background:${t.bg};border-radius:14px"><img src="${im(`${t.id}-${v}-mark.png`)}" height="104"><img src="${im(`${t.id}-${v}-word.png`)}" height="84"></div>`;
 const q=await b.newPage({viewport:{width:1240,height:600},deviceScaleFactor:1.5});
 await q.setContent(`<body style="margin:0;background:#26262b;color:#fff;font:15px sans-serif;padding:24px 30px"><div style="display:grid;grid-template-columns:120px 1fr 1fr;gap:12px;align-items:center"><b></b><b>A · Lettres anciennes</b><b>B · Lettres royales</b>${L.THEMES.map(t=>`<b>${t.name}</b>${cell(t,'a')}${cell(t,'b')}`).join('')}</div></body>`);
 await q.waitForTimeout(500);await q.screenshot({path:'themes.png',fullPage:true});
 await q.setContent(`<body style="margin:0;background:#202024;padding:20px;display:flex;gap:18px;align-items:end">${[256,128,64,48,40,32,24,20,16].map(s=>`<img src="${im(`ico-${s}.png`)}">`).join('')}<img src="${im('icon-192.png')}"></body>`);await q.waitForTimeout(200);await q.screenshot({path:'ico.png'});
 await b.close()})()
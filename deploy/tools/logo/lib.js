const {chromium}=require('playwright'),fs=require('fs');
const f=(p,w)=>'data:font/woff2;base64,'+fs.readFileSync(`node_modules/@fontsource/${p}/files/${p}-latin-${w}-normal.woff2`).toString('base64');
const css=`@font-face{font-family:Unc;src:url(${f('uncial-antiqua',400)})}@font-face{font-family:CinD;src:url(${f('cinzel-decorative',900)})}@font-face{font-family:Lil;src:url(${f('lilita-one',400)})}@font-face{font-family:Cin;src:url(${f('cinzel',900)})}`;
let seed=11;const R=(a=1,b=0)=>{seed=(seed*16807)%2147483647;return b+(seed/2147483647)*(a-b)};
const defs=`<linearGradient id="au" x2="0" y2="1"><stop offset="0" stop-color="#fff6cc"/><stop offset=".38" stop-color="#f3c659"/><stop offset=".54" stop-color="#b0701f"/><stop offset=".62" stop-color="#ffe79c"/><stop offset="1" stop-color="#c98a2b"/></linearGradient>
<linearGradient id="bod" x2="0" y2="1"><stop offset="0" stop-color="#8a4be0"/><stop offset=".5" stop-color="#4b1d91"/><stop offset="1" stop-color="#1f0a45"/></linearGradient>
<linearGradient id="fea"><stop offset="0" stop-color="#4a1c92"/><stop offset=".45" stop-color="#a56cf0"/><stop offset=".8" stop-color="#f3e6ff"/><stop offset="1" stop-color="#fffaf0"/></linearGradient>
<linearGradient id="feb"><stop offset="0" stop-color="#1f0a45"/><stop offset=".6" stop-color="#5a26ad"/><stop offset="1" stop-color="#9a5cf0"/></linearGradient>
<radialGradient id="disc"><stop offset=".45" stop-color="#fff3da"/><stop offset="1" stop-color="#c79bf5"/></radialGradient>
<radialGradient id="iris"><stop offset="0" stop-color="#fff7b0"/><stop offset=".55" stop-color="#ffb21e"/><stop offset="1" stop-color="#d8560a"/></radialGradient>
<radialGradient id="halo"><stop offset="0" stop-color="#b46bff" stop-opacity=".75"/><stop offset=".55" stop-color="#7a2fe0" stop-opacity=".28"/><stop offset="1" stop-color="#7a2fe0" stop-opacity="0"/></radialGradient>
<linearGradient id="pg"><stop offset="0" stop-color="#e2b978"/><stop offset=".3" stop-color="#fff6dc"/><stop offset="1" stop-color="#eccb90"/></linearGradient>
<filter id="gw" filterUnits="userSpaceOnUse" x="-400" y="-300" width="2000" height="1000"><feGaussianBlur stdDeviation="9"/></filter>
<filter id="bev" filterUnits="userSpaceOnUse" x="-100" y="-100" width="1500" height="800"><feGaussianBlur in="SourceAlpha" stdDeviation="1.8" result="b"/><feSpecularLighting in="b" surfaceScale="5" specularConstant=".9" specularExponent="24" lighting-color="#fffbe0" result="s"><feDistantLight azimuth="235" elevation="50"/></feSpecularLighting><feComposite in="s" in2="SourceAlpha" operator="in" result="s"/><feMerge><feMergeNode in="SourceGraphic"/><feMergeNode in="s"/></feMerge></filter>`;
const K='stroke="#150627" stroke-linejoin="round" stroke-linecap="round"';
const both=s=>s+`<g transform="scale(-1 1)">${s}</g>`;
function wing(up){let o='';
  const back=up?[-74,-56,-38,-20,-2,16]:[-34,-18,-2,14,30];
  back.forEach((a,i)=>{const L=1.12-i*.07;o+=`<path transform="translate(26 4) rotate(${a}) scale(${L} 1)" d="M0,-12 C50,-26 118,-26 172,-6 Q176,8 160,15 C110,22 50,18 0,12Z" fill="url(#feb)" stroke-width="3" ${K}/>`});
  const fr=up?[-66,-47,-28,-9,10,28]:[-26,-9,8,25,42];
  fr.forEach((a,i)=>{const L=.98-i*.09;o+=`<g transform="translate(26 8) rotate(${a}) scale(${L} .95)"><path d="M0,-11 C46,-25 106,-26 158,-9 L152,13 C104,20 46,17 0,11Z" fill="url(#fea)" stroke-width="3" ${K}/><path d="M78,-10 Q112,-13 144,-5 M80,-2 Q112,-5 143,2 M82,6 Q110,4 134,8" fill="none" stroke="#7a4bb8" stroke-width="2.2" stroke-linecap="round" opacity=".7"/></g>`});
  return o}
function owl({up=true,phones=false,book=true,glow=true,wide=0,nowing=false,perch=false}={}){
  let ch='';for(let r=0;r<4;r++){const n=5-r;for(let i=0;i<n;i++){const x=(i-(n-1)/2)*17,y=14+r*17;ch+=`<path d="M${x-9},${y-4} Q${x-8},${y+12} ${x},${y+15} Q${x+8},${y+12} ${x+9},${y-4}Z" fill="${['#f3e6ff','#d9b8ff','#b98af5','#9560e0'][r]}" stroke-width="1.8" ${K}/>`}}
  const body=`<path d="M-50,-22 C-62,36 -36,86 0,104 C36,86 62,36 50,-22Z" fill="url(#bod)" stroke-width="4" ${K}/>${ch}`;
  const claws=both(`<path d="M12,94 q-6,14 -1,20 M20,92 q0,14 4,20 M28,87 q6,12 11,17" fill="none" stroke="url(#au2)" stroke-width="7" stroke-linecap="round"/>`);
  let bk='';if(book){for(let i=5;i>=0;i--)bk+=both(`<path d="M0,${128+i*3} C34,${108+i*3} 92,${106+i*3} 136,${118+i*3} L144,${136+i*3} C96,${124+i*3} 34,${128+i*3} 0,${148+i*3}Z" fill="${i?(i%2?'#caa568':'#f1dcae'):'url(#pg)'}" stroke-width="1.2" ${K}/>`);bk=both(`<path d="M0,154 C40,134 100,132 158,144 L162,154 C104,144 40,148 0,170Z" fill="#a3203a" stroke="url(#au2)" stroke-width="3"/>`)+bk}
  const head=`<path d="M-68,-122 C-52,-104 -26,-98 0,-98 C26,-98 52,-104 68,-122 C76,-92 76,-54 58,-26 C42,-4 20,2 0,14 C-20,2 -42,-4 -58,-26 C-76,-54 -76,-92 -68,-122Z" fill="url(#bod)" stroke="url(#au)" stroke-width="5" stroke-linejoin="round"/>`+
    both(`<path d="M8,-88 C28,-92 50,-98 63,-112 C60,-98 50,-88 36,-84Z" fill="#c79bf5" opacity=".8"/>`);
  const eye=both(`<circle cx="29" cy="-51" r="30" fill="url(#disc)" stroke-width="3" ${K}/>`+[...Array(12)].map((_,i)=>`<path transform="rotate(${i*30} 29 -51)" d="M29,-79 v7" stroke="#9560e0" stroke-width="2.4" stroke-linecap="round"/>`).join('')+(glow?`<circle cx="29" cy="-51" r="21" fill="#ffb21e" filter="url(#gw)" opacity=".75"/>`:'')+`<circle cx="29" cy="-51" r="20" fill="url(#iris)" stroke="url(#au)" stroke-width="3.5"/><circle cx="28" cy="-51" r="10.5" fill="#12051f"/>`)+`<circle cx="33" cy="-56" r="4.6" fill="#fff"/><circle cx="-24" cy="-56" r="4.6" fill="#fff"/>`;
  const brow=both(`<path d="M2,-62 C14,-80 38,-86 66,-88 C50,-74 24,-70 2,-52Z" fill="url(#au)" stroke-width="2" ${K}/>`);
  const beak=`<path d="M-10,-40 Q0,-46 10,-40 Q8,-24 0,-14 Q-8,-24 -10,-40Z" fill="url(#au)" stroke-width="2.5" ${K}/>`;
  const hp=phones?`<path d="M-72,-50 C-84,-150 84,-150 72,-50" fill="none" stroke="#150627" stroke-width="20"/><path d="M-72,-50 C-84,-150 84,-150 72,-50" fill="none" stroke="#ff3f9a" stroke-width="13"/><path d="M-62,-92 C-48,-130 48,-130 62,-92" fill="none" stroke="#ffc1dd" stroke-width="3.5" stroke-linecap="round"/>`+both(`<rect x="60" y="-78" width="26" height="56" rx="12" fill="#ff3f9a" stroke-width="4" ${K}/><rect x="80" y="-66" width="11" height="32" rx="5" fill="#ffd34d" stroke-width="3" ${K}/><path d="M102,-66 q12,16 0,32 M114,-76 q20,26 0,52" fill="none" stroke="#ffd34d" stroke-width="5" stroke-linecap="round"/>`):'';
  return `<linearGradient id="au2" gradientUnits="userSpaceOnUse" x1="0" y1="85" x2="0" y2="165"><stop offset="0" stop-color="#ffeaa8"/><stop offset="1" stop-color="#b9781f"/></linearGradient>`+(nowing?"":both(wide?`<g transform="translate(-6 -6) scale(${wide} 1.12)">${wing(up)}</g>`:wing(up)))+bk+body+(book||perch?claws:'')+head+eye+brow+beak+hp}
const spark=(n,W,H,s=1)=>[...Array(n)].map(()=>{const x=R(W,0),y=R(H,0),r=R(5,1.6)*s;return `<path d="M${x},${y-r*2} Q${x},${y} ${x+r*2},${y} Q${x},${y} ${x},${y+r*2} Q${x},${y} ${x-r*2},${y} Q${x},${y} ${x},${y-r*2}Z" fill="${R()<.6?'#ffe9a0':'#d9a3ff'}" opacity="${R(1,.4)}"/>`}).join('');
const title=(x,y,size,len,font='CinD',txt='AthenaeuM')=>{const T=a=>`<text x="${x}" y="${y}" font-family="${font}" font-size="${size}" textLength="${len}" lengthAdjust="spacingAndGlyphs" stroke-linejoin="round" ${a}>${txt}</text>`;
  return `<g filter="url(#gw)" opacity=".85">${T('fill="#9b3dff" stroke="#9b3dff" stroke-width="12"')}</g><g transform="translate(2 6)">${T('fill="#22083f" stroke="#22083f" stroke-width="11"')}</g>${T('fill="#4b1d91" stroke="#4b1d91" stroke-width="6"')}<g filter="url(#bev)">${T('fill="url(#au)"')}</g>`};
const svg=(W,H,b)=>`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}"><defs>${defs}</defs>${b}</svg>`;
const fly=a=>a.map(([x,y,r,k])=>`<g transform="translate(${x} ${y}) rotate(${r}) scale(${k})"><path d="M-24,-30 Q0,-42 24,-30 Q18,0 26,30 Q0,20 -22,32 Q-16,0 -24,-30Z" fill="url(#pg)" stroke-width="2" ${K}/><path d="M-14,-20 Q0,-26 14,-20 M-12,-8 Q0,-14 14,-8 M-12,4 Q0,-2 15,4" stroke="#8a6238" stroke-width="2.4" fill="none"/></g>`).join('');


const uniq=(s,k)=>s.replace(/id="(\w+)"/g,`id="$1${k}"`).replace(/url\(#(\w+)\)/g,`url(#$1${k})`);

const {Delaunay}=require('d3-delaunay');
const lead='#0a0612', L=(w=4)=>`stroke="${lead}" stroke-width="${w}" stroke-linejoin="round" stroke-linecap="round"`;
const RAIN=['#e8263b','#ff7a1f','#ffc62b','#35b557','#12a5b8','#2368e0','#6b35d9','#d42f98'];
const pt=(r,a)=>`${(r*Math.cos(a)).toFixed(1)},${(r*Math.sin(a)).toFixed(1)}`;
const gdefs=`<filter id="glass" x="-2%" y="-2%" width="104%" height="104%"><feTurbulence type="fractalNoise" baseFrequency=".018 .03" numOctaves="3" seed="8" result="n"/><feDiffuseLighting in="n" surfaceScale="7" lighting-color="#fff" result="l"><feDistantLight azimuth="235" elevation="55"/></feDiffuseLighting><feComposite in="SourceGraphic" in2="l" operator="arithmetic" k1="1.25" k2=".12" result="m"/><feComposite in="m" in2="SourceAlpha" operator="in"/></filter>
<radialGradient id="lum"><stop offset="0" stop-color="#fff6cf" stop-opacity=".75"/><stop offset=".45" stop-color="#fff" stop-opacity=".16"/><stop offset="1" stop-color="#04020c" stop-opacity=".42"/></radialGradient>`;
// owl made of panes. c: wings (list), body, head, face
function gowl(c,{mood='',extra=''}={}){let w='';
  const A=[-72,-53,-34,-15,4,23],n=A.length;
  A.forEach((a,i)=>{const s=1.13-i*.075,k=c.wing[i%c.wing.length],k2=c.wing[(i+3)%c.wing.length];
    w+=`<g transform="translate(24 6) rotate(${a}) scale(${s} 1.08)"><path d="M96,-19 C130,-20 156,-12 170,-2 Q168,10 156,16 C134,18 116,18 96,16Z" fill="${k}"/><path d="M48,-17 Q72,-20 96,-19 V16 Q70,16 48,13Z" fill="${c.pale||'#fff3cf'}"/><path d="M0,-10 Q24,-15 48,-17 V13 Q22,11 0,9Z" fill="${k2}"/></g>`});
  const scal=[];for(let r=0;r<4;r++){const m=5-r;for(let i=0;i<m;i++){const x=(i-(m-1)/2)*19,y=16+r*19;scal.push(`<path d="M${x-9.5},${y-6} V${y+4} Q${x-8},${y+14} ${x},${y+16} Q${x+8},${y+14} ${x+9.5},${y+4} V${y-6}Z" fill="${c.chest[(r+i)%c.chest.length]}"/>`)}}
  const body=`<path d="M-54,-20 C-66,38 -38,90 0,110 C38,90 66,38 54,-20Z" fill="${c.body}"/>${scal.join('')}`;
  const bk=both(`<path d="M0,128 C30,108 66,104 100,110 L104,134 C68,128 32,132 0,152Z" fill="#fff3cf"/><path d="M100,110 Q124,112 146,119 L154,142 Q128,136 104,134Z" fill="#ffd97a"/><path d="M0,152 C40,132 104,130 156,142 L162,156 C106,146 40,150 0,172Z" fill="${c.book||'#e8263b'}"/>`);
  const feet=both(`<path d="M13,98 l-7,20 M23,96 l0,20 M33,91 l8,18" stroke="${lead}" stroke-width="13" stroke-linecap="round"/><path d="M13,98 l-7,20 M23,96 l0,20 M33,91 l8,18" stroke="#ffb52e" stroke-width="6.5" stroke-linecap="round"/>`);
  const head=both(`<path d="M0,-98 C26,-98 54,-106 70,-126 C74,-112 77,-96 76,-82 C54,-86 22,-84 0,-62Z" fill="${c.head}"/><path d="M76,-82 C76,-60 72,-42 58,-24 C42,-2 20,4 0,18 V-62 C22,-84 54,-86 76,-82Z" fill="${c.face}"/>`);
  const eye=both(`<circle cx="30" cy="-48" r="29" fill="#fff3cf"/>`+[...Array(8)].map((_,i)=>`<path transform="rotate(${i*45+22} 30 -48)" d="M30,-77 V-66" stroke-width="3"/>`).join('')+`<circle cx="30" cy="-48" r="19" fill="#ffae17"/><circle cx="30" cy="-48" r="9.5" fill="${lead}"/><circle cx="26" cy="-53" r="4" fill="#fff" stroke="none"/>`)+
   both(`<path d="M0,-62 C18,-82 44,-86 74,-84 C54,-70 24,-66 0,-46Z" fill="#ffc62b"/>`)+`<path d="M-11,-40 Q0,-48 11,-40 Q9,-22 0,-12 Q-9,-22 -11,-40Z" fill="#ff7a1f"/>`;
  const disc=both(`<circle cx="30" cy="-48" r="29" fill="#fff3cf"/>`+[...Array(8)].map((_,i)=>`<path transform="rotate(${i*45+22} 30 -48)" d="M30,-77 V-66" stroke-width="3"/>`).join(''));
  const bk2=y=>`<path transform="translate(0 ${y})" d="M-11,-40 Q0,-48 11,-40 Q9,-22 0,-12 Q-9,-22 -11,-40Z" fill="#ff7a1f"/>`;
  const brows=(dy,rot)=>both(`<path transform="translate(0 ${dy}) rotate(${rot} 30 -78)" d="M4,-66 C18,-84 44,-88 70,-84 C52,-72 26,-68 4,-56Z" fill="#ffc62b"/>`);
  const moods={
   sleep:disc+both(`<circle cx="30" cy="-48" r="20" fill="${c.head}"/><path d="M10,-46 Q30,-28 50,-46" fill="none" stroke-width="6"/>`)+brows(2,14)+bk2(0),
   happy:disc+both(`<circle cx="30" cy="-48" r="20" fill="#ffae17"/><path d="M15,-42 Q30,-64 45,-42" fill="none" stroke-width="8"/>`)+brows(-8,14)+bk2(2),
   wow:both(`<circle cx="31" cy="-49" r="33" fill="#fff3cf"/><circle cx="31" cy="-49" r="24" fill="#ffae17"/><circle cx="31" cy="-49" r="7" fill="${lead}"/>`)+brows(-24,16)+`<path d="M-11,-36 Q0,-44 11,-36 L6,-24 H-6Z" fill="#ff7a1f"/><ellipse cx="0" cy="-14" rx="8" ry="9" fill="#7d1426"/>`};
  const face=moods[mood]||eye;
  return `<g ${L(5)}>${both(w)}${bk}${body}${head}</g>${feet}<g ${L(3.6)}>${face}${extra}</g>`}
const PAL={rain:{wing:RAIN,chest:['#ffc62b','#ff7a1f','#d42f98','#6b35d9'],body:'#2368e0',head:'#6b35d9',face:'#4423a8'},
 violet:{wing:['#7a2fe0','#b06bff','#5a1cc0','#d49bff'],chest:['#e6c8ff','#b06bff','#8a3be0'],body:'#4a14a8',head:'#7a2fe0',face:'#36107e',book:'#a8238a'},
 gold:{wing:['#ffc62b','#ff8a1f','#e8263b','#ffe07a'],chest:['#fff0b0','#ffc62b','#ff8a1f'],body:'#b3202e',head:'#d43a1f',face:'#7d1426',book:'#2368e0'},
 night:{wing:['#2368e0','#4ea8ff','#1b3fa8','#9ad6ff'],chest:['#e2f4ff','#9ad6ff','#4ea8ff'],body:'#16307f',head:'#2450c0',face:'#122560'},
 green:{wing:['#1f9a5a','#5fd08a','#0f6e5a','#c4e86a'],chest:['#f0ffc0','#a8e070','#35b557'],body:'#0c5a48',head:'#15805a',face:'#0a4438',book:'#d08a23'}};
const ring=(r1,r2,n,cols,o=0)=>[...Array(n)].map((_,i)=>{const a=i*2*Math.PI/n+o,b=a+2*Math.PI/n;return `<path d="M${pt(r1,a)} L${pt(r2,a)} A${r2},${r2} 0 0 1 ${pt(r2,b)} L${pt(r1,b)} A${r1},${r1} 0 0 0 ${pt(r1,a)}Z" fill="${cols[i%cols.length]}"/>`}).join('');
const petals=(r1,r2,n,cols,o=0)=>[...Array(n)].map((_,i)=>{const a=i*2*Math.PI/n+o,d=Math.PI/n*.86;return `<path d="M${pt(r1,a)} Q${pt(r2*.86,a-d)} ${pt(r2,a)} Q${pt(r2*.86,a+d)} ${pt(r1,a)}Z" fill="${cols[i%cols.length]}"/>`}).join('');
const dots=(r,n,s,cols,o=0)=>[...Array(n)].map((_,i)=>{const a=i*2*Math.PI/n+o;return `<circle cx="${r*Math.cos(a)}" cy="${r*Math.sin(a)}" r="${s}" fill="${cols[i%cols.length]}"/>`}).join('');
const round=(inner,pal,glow='#a85cff')=>`<g transform="translate(260 260)"><circle r="246" fill="${glow}" filter="url(#gw)" opacity=".7"/><circle r="246" fill="${lead}" stroke="url(#au)" stroke-width="10"/><g filter="url(#glass)"><g ${L(5)}>${inner}</g></g><circle r="238" fill="url(#lum)"/><g filter="url(#glass)">${gowl(pal)}</g></g>`;
const em=(b,W=520,H=520)=>`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}"><defs>${defs}${gdefs}</defs>${b}</svg>`;
// 1 cathedral rose
const V1=em(round(`<circle r="238" fill="#16206b"/>`+ring(200,238,24,RAIN)+petals(60,198,12,['#2368e0','#d42f98','#35b557','#6b35d9','#e8263b','#12a5b8'])+dots(184,12,13,['#ffc62b','#ff7a1f'],Math.PI/12),PAL.rain));
// 2 sunrise
const V2=em(round(ring(0,150,20,['#fff0b0','#ffc62b'])+ring(150,205,20,['#ff9a2b','#ff7a1f','#e8453b','#ff7a1f'])+ring(205,238,20,['#a8203a','#7d1a5a']),PAL.night,'#ff9a2b'));
// 3 violet & gold (theme)
const V3=em(round(ring(200,238,32,['#4a14a8','#ffc62b','#7a2fe0','#4a14a8'])+`<circle r="200" fill="#1d0a52"/>`+petals(50,196,16,['#5a1cc0','#8a3be0'])+dots(180,16,9,['#ffc62b'],Math.PI/16),PAL.violet));
// 4 forest
const V4=em(round(`<circle r="238" fill="#0b3b46"/>`+ring(204,238,28,['#0f6e5a','#c4e86a','#1f9a5a','#ffc62b'])+petals(40,200,18,['#12a5b8','#35b557','#0f6e5a'])+dots(188,18,8,['#e8263b','#ffc62b'],Math.PI/18),PAL.gold,'#35d08a'));
// 5 gothic arch, moon and books
function arch(){const P='M30,650 V290 C30,150 130,60 250,18 C370,60 470,150 470,290 V650Z';let v='';const pts=[...Array(90)].map(()=>[R(500,0),R(560,0)]);const vor=Delaunay.from(pts).voronoi([0,0,500,560]);
 const C=y=>y<150?['#1b2f9a','#2450c0','#3a2aa8']:y<320?['#2368e0','#5a3bd9','#7a2fe0']:['#8a3be0','#c0359a','#e2577a'];
 pts.forEach((p,i)=>{const q=vor.renderCell(i);const c=C(p[1]);if(q)v+=`<path d="${q}" fill="${c[i%3]}"/>`});
 let bks='';const cols=['#e8263b','#ffc62b','#12a5b8','#6b35d9','#ff7a1f','#35b557','#d42f98','#2368e0'];let x=36;let i=0;while(x<468){const w=[26,34,22,30,24][i%5],h=[78,66,86,72,60][i%5];bks+=`<rect x="${x}" y="${646-h}" width="${w}" height="${h}" fill="${cols[i%8]}"/><rect x="${x}" y="${646-h+14}" width="${w}" height="9" fill="#ffe07a"/>`;x+=w;i++}
 return `<clipPath id="ar"><path d="${P}"/></clipPath><path d="${P}" fill="#a85cff" filter="url(#gw)" opacity=".7"/><path d="${P}" fill="${lead}"/><g clip-path="url(#ar)"><g filter="url(#glass)"><g ${L(4)}>${v}<circle cx="250" cy="250" r="165" fill="#ffe9a0"/><path d="M250,85 V415 M85,250 H415 M133,133 L367,367 M367,133 L133,367"/><circle cx="250" cy="250" r="165" fill="none"/>${[[110,190],[390,190],[250,56],[70,330],[430,330]].map(([a,b])=>`<path transform="translate(${a} ${b}) scale(1.5)" d="M0,-11 L3,-3 L11,0 L3,3 L0,11 L-3,3 L-11,0 L-3,-3Z" fill="#fff3cf"/>`).join('')}</g><g ${L(4)}>${bks}</g></g><g transform="translate(250 385) scale(1.06)" filter="url(#glass)">${gowl(PAL.rain)}</g></g><path d="${P}" fill="none" stroke="url(#au)" stroke-width="13" stroke-linejoin="round"/>`}
const V5=em(arch(),500,664);
// 6 seal: the name in the ring
const V6=em(`<g transform="translate(260 260)"><circle r="246" fill="#2fa8ff" filter="url(#gw)" opacity=".6"/><circle r="246" fill="${lead}" stroke="url(#au)" stroke-width="10"/><g filter="url(#glass)"><g ${L(5)}>${ring(178,238,16,['#1b3fa8','#2450c0'])}${ring(0,178,16,['#0e8f9e','#12a5b8','#2368e0','#5a3bd9'],Math.PI/16)}</g></g><circle r="178" fill="url(#lum)"/><circle r="178" fill="none" stroke="url(#au)" stroke-width="5"/><g transform="translate(0 -2) scale(.84)" filter="url(#glass)">${gowl(PAL.gold)}</g><path id="tp" d="M-192,0 A192,192 0 0 1 192,0" fill="none"/><path id="bt" d="M-223,0 A223,223 0 0 0 223,0" fill="none"/><g font-family="Cin" text-anchor="middle" fill="url(#au)" stroke="${lead}" stroke-width="5" paint-order="stroke"><text font-size="50" letter-spacing="9"><textPath href="#tp" startOffset="50%">ATHENAEUM</textPath></text><text font-size="26" letter-spacing="5"><textPath href="#bt" startOffset="50%">LIVRES · BD · AUDIO</textPath></text></g></g>`);
// wordmarks: letters cut in glass
function word(cols,font,txt,size,y,W=760){const pts=[...Array(150)].map(()=>[R(W+20,0),R(200,0)]);const v=Delaunay.from(pts).voronoi([-20,-20,W+60,220] /* the swash of the last letter goes past the text */);
 const T=a=>`<text x="10" y="${y}" font-family="${font}" font-size="${size}" textLength="${W}" lengthAdjust="spacingAndGlyphs" stroke-linejoin="round" ${a}>${txt}</text>`;
 return `<clipPath id="wc">${T('')}</clipPath><g filter="url(#gw)" opacity=".75">${T(`fill="${cols[0][0]}" stroke="${cols[2%cols.length][0]}" stroke-width="10"`)}</g>${T('fill="url(#au)" stroke="url(#au)" stroke-width="17"')}${T(`fill="${lead}" stroke="${lead}" stroke-width="9"`)}<g clip-path="url(#wc)"><g filter="url(#glass)"><g ${L(3)}>${pts.map((p,i)=>`<path d="${v.renderCell(i)}" fill="${cols[Math.min(cols.length-1,Math.floor(p[0]/(W+20)*cols.length))][i%3]}"/>`).join('')}</g></g></g>`}
const RB=[['#e8263b','#ff5a4a','#c21a45'],['#ff7a1f','#ff9a2b','#f0552b'],['#ffc62b','#ffe07a','#ffab1f'],['#35b557','#7fd84f','#1f9a5a'],['#12a5b8','#3fd0d0','#0e8f9e'],['#2368e0','#4ea8ff','#1b4fc0'],['#6b35d9','#9a5cf0','#5a1cc0'],['#d42f98','#f05ab8','#b02fc0']];
const VG=[['#b06bff','#d49bff','#7a2fe0'],['#8a3be0','#c084ff','#ffc62b'],['#7a2fe0','#b06bff','#e6c8ff']];
const inner=(s,x,y,w,h,vb,k)=>uniq(s,k).replace(/^<svg [^>]*>/,`<svg x="${x}" y="${y}" width="${w}" height="${h}" viewBox="${vb}">`).replace(/href="#(tp|bt)"/g,`href="#$1${k}"`);
const W1=em(inner(V1,0,0,330,330,'0 0 520 520','i1')+`<g transform="translate(372 70)">${word(RB,'Unc','Athenaeum',186,142)}</g>`,1200,330);
const W2=em(inner(V3,0,0,330,330,'0 0 520 520','i2')+`<g transform="translate(372 70)">${word(VG,'CinD','AthenaeuM',140,136)}</g>`,1200,330);
const W3=em(inner(V2,0,0,330,330,'0 0 520 520','i3')+`<g transform="translate(372 70)">${word(RB,'Lil','ATHENAEUM',190,162)}</g>`,1200,330);

const phones=`<path d="M-76,-46 C-92,-160 92,-160 76,-46" fill="none" stroke="${lead}" stroke-width="22"/><path d="M-76,-46 C-92,-160 92,-160 76,-46" fill="none" stroke="#f0408f" stroke-width="13"/>`+both(`<rect x="62" y="-78" width="28" height="60" rx="12" fill="#f0408f"/><rect x="86" y="-64" width="12" height="32" rx="5" fill="#ffc62b"/>`)+`<g fill="#12a5b8"><path d="M128,-96 v-46 l34,-8 v44"/><circle cx="120" cy="-94" r="11"/><circle cx="154" cy="-104" r="11"/></g>`;
const zzz=`<g fill="#9ad6ff"><path d="M92,-104 h30 v9 l-17,20 h17 v10 h-32 v-9 l17,-20 h-15z"/><path d="M130,-152 h38 v11 l-22,25 h22 v12 h-40 v-11 l22,-25 h-20z"/></g>`;
const loupe=`<path d="M66,-14 L104,40" stroke-width="20"/><path d="M66,-14 L104,40" stroke="#c9782a" stroke-width="11"/><circle cx="34" cy="-50" r="43" fill="#9ae4ff" fill-opacity=".35" stroke="${lead}" stroke-width="17"/><circle cx="34" cy="-50" r="43" fill="none" stroke="#ffc62b" stroke-width="9"/><path d="M12,-70 Q20,-82 34,-83" stroke="#fff" stroke-width="5" fill="none"/>`;
const what=`<g><path d="M104,-150 q0,-26 26,-26 q26,0 26,24 q0,16 -16,24 v14 h-19 v-24 q18,-8 18,-16 q0,-7 -9,-7 q-9,0 -9,11z" fill="#ffc62b"/><circle cx="131" cy="-98" r="11" fill="#ffc62b"/></g>`;
const stars=[[-120,-120,1.6],[118,-128,2],[150,-70,1.2],[-150,-66,1.1]].map(([x,y,k])=>`<path transform="translate(${x} ${y}) scale(${k})" d="M0,-13 L4,-4 L13,0 L4,4 L0,13 L-4,4 L-13,0 L-4,-4Z" fill="#ffc62b"/>`).join('');
const pose=o=>em(`<ellipse cx="220" cy="210" rx="210" ry="200" fill="url(#halo)"/><g transform="translate(220 222)" filter="url(#glass)">${gowl(PAL.rain,o)}</g>`,440,420);
const M=[['Bienvenue','accueil, connexion',{}],['À l\'écoute','livre audio ou podcast en lecture',{mood:'happy',extra:phones}],['En recherche','recherche, scan des bibliothèques',{extra:loupe}],['Endormie','minuterie de sommeil, serveur arrêté',{mood:'sleep',extra:zzz}],['Oups !','page introuvable, erreur',{mood:'wow',extra:what}],['Bravo !','livre terminé, installation réussie',{mood:'happy',extra:stars}]];

// ======================================================= one glass palette per interface theme
const hex=h=>[1,3,5].map(i=>parseInt(h.substr(i,2),16)/255);
const toHsl=h=>{const[r,g,b]=hex(h),M=Math.max(r,g,b),m=Math.min(r,g,b),d=M-m,l=(M+m)/2;let H=0;if(d){H=M==r?((g-b)/d+6)%6:M==g?(b-r)/d+2:(r-g)/d+4}return[H*60,d?d/(1-Math.abs(2*l-1)):0,l]};
const hsl=(H,S,Lh)=>{H=((H%360)+360)%360;S=Math.max(0,Math.min(1,S));const c=(1-Math.abs(2*Lh-1))*S,x=c*(1-Math.abs(H/60%2-1)),o=Lh-c/2,q=[[c,x,0],[x,c,0],[0,c,x],[0,x,c],[x,0,c],[c,0,x]][Math.floor(H/60)%6];return '#'+q.map(v=>Math.round((v+o)*255).toString(16).padStart(2,'0')).join('')};
const src=fs.readFileSync(process.env.THEMES||require('path').join(__dirname,'../../../web/src/themes.ts'),'utf8');
const THEMES=[...src.matchAll(/\n\s+id: '([\w-]+)',\s*\n\s+name: '([^']+)'[\s\S]*?\n\s+accent: '(#\w{6})'[\s\S]*?\n\s+bg: '(#\w{6})'/g)].map(m=>({id:m[1],name:m[2],accent:m[3],bg:m[4]}));
function pal(t){const[H,S0,L0]=toHsl(t.accent);const S=Math.max(.35,Math.min(.95,S0*1.12+.08));
  // second colour: the warm or cool neighbour that stands out most from the theme's own
  const c2=(H>20&&H<75)?H+175:(H>=75&&H<170)?H-75:(H>=170&&H<260)?H-165:(H>=260&&H<330)?H+110:H+165;
  const a=(d,l,s=S)=>hsl(H+d,s,l),b=(l,d=0)=>hsl(c2+d,Math.min(.92,S+.1),l);
  const wings=[a(0,.55),b(.55),a(-22,.62),a(18,.45),b(.68,14),a(0,.72),a(-12,.38),a(26,.6)];
  return {H,S,c2,a,b,
   A:{wing:wings,chest:[b(.62),a(0,.68),a(-22,.55),b(.74,12)],body:a(-10,.33),head:a(0,.42),face:a(-6,.24),book:b(.48)},
   ring:[a(0,.52),a(22,.44),b(.55),a(-22,.5),a(0,.66),b(.44,-14),a(12,.36),a(-14,.62)],
   deep:a(-8,.15),pet:[a(0,.44),a(-26,.4),b(.48),a(24,.38),a(0,.6),a(-14,.32)],dot:['#ffc62b',b(.66)],
   B:{wing:[a(0,.52),a(4,.7),a(-4,.4),a(6,.8)],chest:[a(0,.88),a(0,.7),a(0,.55)],body:a(-4,.3),head:a(0,.48),face:a(-6,.23),book:a(0,.4)},
   wA:[[a(-34,.52),a(-30,.64),a(-38,.42)],[a(-16,.52),a(-12,.66),a(-20,.42)],[b(.55),b(.68,12),b(.45)],[a(0,.52),a(0,.67),a(-6,.4)],[a(16,.5),a(18,.64),a(10,.4)],[b(.62,14),b(.52),b(.72)],[a(4,.55),a(0,.7),a(4,.42)],[a(30,.52),a(26,.66),a(34,.42)]],
   wB:[[a(0,.62),a(3,.76),a(-3,.46)],[a(-2,.52),a(4,.7),'#ffc62b'],[a(0,.48),a(0,.66),a(3,.84)]]}}
const RAINP={A:PAL.rain,ring:RAIN,deep:'#16206b',pet:['#2368e0','#d42f98','#35b557','#6b35d9','#e8263b','#12a5b8'],dot:['#ffc62b','#ff7a1f'],wA:RB};
const markA=(p,glow)=>em(round(`<circle r="238" fill="${p.deep}"/>`+ring(200,238,24,p.ring)+petals(60,198,12,p.pet)+dots(184,12,13,p.dot,Math.PI/12),p.A,glow));
const markB=(p,glow)=>em(round(ring(200,238,32,[p.a(-6,.34),'#ffc62b',p.a(0,.52),p.a(-6,.34)])+`<circle r="200" fill="${p.a(-6,.16)}"/>`+petals(50,196,16,[p.a(-4,.38),p.a(2,.54)])+dots(180,16,9,['#ffc62b'],Math.PI/16),p.B,glow));
// header size: one pane or two per letter, brighter glass, thinner lead, a dark edge instead of the double gold line
const lift=h=>{const[H,S,l]=toHsl(h);return hsl(H,Math.min(1,S*1.1),Math.min(.82,Math.max(.56,l+.06)))};
function small(cols,font,txt,size,y,W=760){const pts=[...Array(20)].map((_,i)=>[(i+.5)*(W+20)/20+R(12,-12),i%2?R(80,40):R(165,125)]);const v=Delaunay.from(pts).voronoi([0,0,W+20,200]);
 const T=a=>`<text x="10" y="${y}" font-family="${font}" font-size="${size}" textLength="${W}" lengthAdjust="spacingAndGlyphs" stroke-linejoin="round" ${a}>${txt}</text>`;
 return `<clipPath id="wc">${T('')}</clipPath>${T('fill="#0a0612" stroke="#0a0612" stroke-width="24"')}${T('fill="#f3c659" stroke="#f3c659" stroke-width="15"')}${T('fill="#0a0612" stroke="#0a0612" stroke-width="6"')}<g clip-path="url(#wc)"><g ${L(4)}>${pts.map((p,i)=>`<path d="${v.renderCell(i)}" fill="${lift(cols[Math.min(cols.length-1,Math.floor(p[0]/(W+20)*cols.length))][i%2])}"/>`).join('')}</g></g>`}
const smallA=c=>em(`<g transform="translate(20 14)">${small(c,'Unc','Athenaeum',186,142)}</g>`,WW,WH);
const smallB=c=>em(`<g transform="translate(20 18)">${small(c,'CinD','AthenaeuM',140,126)}</g>`,WW,WH);
const WW=820,WH=200;
const wordA=c=>em(`<g transform="translate(20 14)">${word(c,'Unc','Athenaeum',186,142)}</g>`,WW,WH);
const wordB=c=>em(`<g transform="translate(9 18)">${word(c,'CinD','AthenaeuM',140,126)}</g>`,WW,WH);

// ======================================================= program icon: the stained-glass owl
// 48 px and more: the rainbow window. Smaller: the same owl seen from close up, or nothing could be read.
const icoBig=markA(RAINP,'#a85cff').replace('viewBox="0 0 520 520"','viewBox="7 7 506 506"');
const icoSmall=em(`<clipPath id="cs"><circle r="232"/></clipPath><g transform="translate(260 260)"><circle r="240" fill="${lead}"/><g clip-path="url(#cs)"><g ${L(5)}>${ring(0,240,16,['#2368e0','#12a5b8','#35b557','#d42f98'])}</g><g transform="translate(0 128) scale(2.5)">${gowl(PAL.rain)}</g></g><circle r="234" fill="none" stroke="${lead}" stroke-width="30"/><circle r="240" fill="none" stroke="#f3c659" stroke-width="26"/></g>`);
const icoTile=k=>`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><defs><radialGradient id="tl"><stop offset="0" stop-color="#4b2392"/><stop offset="1" stop-color="#150a2b"/></radialGradient></defs><rect width="512" height="512" fill="url(#tl)"/><g transform="translate(256 256) scale(${k}) translate(-260 -260)">${uniq(markA(RAINP,'#a85cff'),'z').replace(/^<svg [^>]*>/,'').replace(/<\/svg>$/,'')}</g></svg>`;
module.exports={css,THEMES,pal,RAINP,markA,markB,wordA,wordB,smallA,smallB,WW,WH,M,pose,icoBig,icoSmall,icoTile,uniq,em,both,L,lead,gowl,PAL};

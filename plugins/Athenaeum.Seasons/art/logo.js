// The icon of the plugin, in the frame that the plugins of Athenaeum share:
//   node logo.js <file.png>      (from deploy/tools/logo, like scenes.js)
const {chromium}=require('playwright');
const T='../../../deploy/tools/logo/';
const {em,L,lead,gowl,PAL}=require(T+'lib.js');
const {HAT}=require('./scenes.js');
let seed=11;const rnd=()=>(seed=(seed*16807)%2147483647)/2147483647;
const at=(r,a)=>[320+r*Math.cos(a),310+r*Math.sin(a)*.98];
const N=11,rings=[70,215,470].map((r,k)=>[...Array(N)].map((_,i)=>at(r*(.94+rnd()*.12),(i+(k===2?.12:0)+rnd()*.18)*2*Math.PI/N)));
const C=['#2f7fd0','#1d5fb0','#4fb0e8','#1a4a94','#3f98dc','#16407f','#66c2ee','#2468ba'],R=['#1b4f9e','#2f88d4','#153c7c','#3fa4e0'];
const p=a=>a.map(q=>q.map(v=>v.toFixed(1)).join(',')).join(' L');
let glass=`<path d="M${p(rings[0])}Z" fill="#12305f"/>`;
for(let k=0;k<2;k++)for(let i=0;i<N;i++){const j=(i+1)%N,c=k?C:R;glass+=`<path d="M${p([rings[k][i],rings[k+1][i],rings[k+1][j],rings[k][j]])}Z" fill="${c[Math.floor(rnd()*c.length)]}"/>`}
const flake=(x,y,s,o=1)=>`<g transform="translate(${x} ${y}) scale(${s})" stroke="#fff" stroke-width="2.6" stroke-linecap="round" fill="none" opacity="${o}">${[0,60,120,180,240,300].map(a=>`<path transform="rotate(${a})" d="M0,0V-11 M-3.6,-9.6L0,-6.4L3.6,-9.6"/>`).join('')}</g>`;
const svg=em(`<defs><linearGradient id="gold" x2="1" y2="1"><stop offset="0" stop-color="#ffe9a6"/><stop offset=".35" stop-color="#e0ab3f"/><stop offset=".62" stop-color="#a8691a"/><stop offset="1" stop-color="#f3cf70"/></linearGradient>
<radialGradient id="dim" cy=".48"><stop offset=".35" stop-color="#060d22" stop-opacity=".0"/><stop offset="1" stop-color="#060d22" stop-opacity=".5"/></radialGradient><radialGradient id="back"><stop offset=".3" stop-color="#071531" stop-opacity=".75"/><stop offset="1" stop-color="#071531" stop-opacity="0"/></radialGradient>
<clipPath id="win"><rect x="34" y="34" width="572" height="572" rx="84"/></clipPath></defs>
<rect x="2" y="2" width="636" height="636" rx="122" fill="${lead}"/><rect x="8" y="8" width="624" height="624" rx="116" fill="url(#gold)"/><rect x="29" y="29" width="582" height="582" rx="90" fill="${lead}"/>
<g clip-path="url(#win)"><g filter="url(#glass)"><g ${L(8)}>${glass}</g></g><rect width="640" height="640" fill="url(#dim)"/><circle cx="320" cy="320" r="230" fill="url(#back)"/>
${flake(112,150,1.7,.9)}${flake(520,118,2.1,.95)}${flake(118,440,1.4,.8)}${flake(548,330,1.5,.85)}${flake(430,72,1.1,.75)}${flake(196,84,1.2,.8)}
<path d="M20,540 C90,496 150,520 220,530 C300,512 360,540 420,528 C500,506 560,520 620,500 V640 H20Z" fill="#f6fbff" ${L(8)}/><path d="M20,590 C120,560 240,590 340,574 C440,560 520,580 620,560 V640 H20Z" fill="#cfe2f4"/>
<g transform="translate(320 330) scale(1.22)" filter="url(#glass)">${gowl(PAL.rain,{mood:'happy'})}<g transform="translate(0 -26) scale(.72)">${HAT.santa}</g></g></g>
<circle cx="490" cy="490" r="91" fill="${lead}"/><circle cx="490" cy="490" r="86" fill="url(#gold)"/><circle cx="490" cy="490" r="66" fill="#c9282f" stroke="${lead}" stroke-width="4"/>${flake(490,490,3.3)}`,640,640);
(async()=>{const b=await chromium.launch(),q=await b.newPage({viewport:{width:640,height:640}});await q.setContent(`<body style="margin:0;background:transparent">${svg.replace('<svg ','<svg width="640" height="640" style="display:block" ')}`);await q.screenshot({path:process.argv[2],omitBackground:true});await b.close()})();

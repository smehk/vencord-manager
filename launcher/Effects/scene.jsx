import React from 'react';
import { createRoot } from 'react-dom/client';
import NeonGlyphs from './NeonGlyphs/NeonGlyphs';
import HoloMosaic from './HoloMosaic/HoloMosaic';
import CrystalizedBall from './CrystalizedBall/CrystalizedBall';
import MicroSlats from './MicroSlats/MicroSlats';
import TechText from './TechText/TechText';

import ParticleText from './ParticleText/ParticleText';
import ASCIIText from './ASCIIText/ASCIIText';
import Shuffle from './Shuffle/Shuffle';
import GlitchText from './GlitchText/GlitchText';
import ElasticMesh from './ElasticMesh/ElasticMesh';
import ShapeWaves from './ShapeWaves/ShapeWaves';
import CRTWarp from './CRTWarp/CRTWarp';
import PlasmaWave from './PlasmaWave/PlasmaWave';

function Title({preset,text,size,color,reduced}) {
  const style = {fontFamily:'Segoe UI, sans-serif',fontWeight:600,fontSize:size,color};
  let content;
  if(reduced) content = text;
  else switch(preset) {
    case 1: content = <ASCIIText text={text} fontFamily="Segoe UI" textColor={color} colors={[color,color,color]} theme="dark" asciiFontSize={3} textScale={size/18} hueShift={0}/>; break;
    case 2: content = <Shuffle key={text} text={text} rootMargin="0px" style={{...style,margin:0}}/>; break;
    case 3: content = <GlitchText className="title-glitch" offset={2}>{text}</GlitchText>; break;
    case 4: content = <TechText key={text} text={text} fontFamily="Segoe UI" fontWeight={600} fontSize={size} color={color} reveal="area" dashLength={3} dashGap={2} specks={0} intro="type" introDuration={1.2} clickKick guides={false} reach={Math.max(48, size * 3)} softness={.75} lineStyle="solid" strokeWidth={1} bounce={.55} selection={false} labels={false} draggable={false} style={{position:"absolute",inset:0}}/>; break;
    case 5: content = <ElasticMesh key={text} text={text} fontFamily="Segoe UI" fontWeight={800} color={color} material="balloon" theme="dark" style={{position:"absolute",inset:0}}/>; break;
    default: content = <ParticleText text={text} fontFamily="Segoe UI" fontSize={size+'px'} density={1} particleSize={1} color={color} highlightColor={color} glow={false} scatter={24} style={{minHeight:0}}/>;
  }
  return <div style={{...style,position:'absolute',inset:0,display:'grid',placeItems:'center',overflow:'hidden'}}><style>{'.title-glitch{font-size:inherit}'}</style>{content}</div>;
}
// Host pointer events are synthetic: capturing them throws, so capture becomes a no-op.
for (const name of ['setPointerCapture', 'releasePointerCapture']) {
  const original = Element.prototype[name];
  Element.prototype[name] = function (id) { try { return original.call(this, id); } catch { return undefined; } };
}
const failed = () => window.chrome.webview.postMessage('effect-error');
const hue = (hex, turn) => {
  const n = parseInt(hex.slice(1), 16), r = (n >> 16) / 255, g = (n >> 8 & 255) / 255, b = (n & 255) / 255;
  const max = Math.max(r, g, b), min = Math.min(r, g, b), l = (max + min) / 2, d = max - min;
  let h = 0, s = 0;
  if (d) { s = d / (1 - Math.abs(2 * l - 1)); h = max === r ? ((g - b) / d) % 6 : max === g ? (b - r) / d + 2 : (r - g) / d + 4; }
  h = ((h * 60 + turn) % 360 + 360) % 360;
  const c = (1 - Math.abs(2 * l - 1)) * s, x = c * (1 - Math.abs((h / 60) % 2 - 1)), m = l - c / 2;
  const [R, G, B] = h < 60 ? [c, x, 0] : h < 120 ? [x, c, 0] : h < 180 ? [0, c, x] : h < 240 ? [0, x, c] : h < 300 ? [x, 0, c] : [c, 0, x];
  return '#' + [R, G, B].map(v => Math.round((v + m) * 255).toString(16).padStart(2, '0')).join('');
};
// Share one frame budget between all passes of the selected component.
const pending = new Map();
let id = 0, timer = 0, deadline = 0, lastFrame = 0;
function schedule() {
  if (timer || !pending.size || performance.now() > deadline || document.hidden) return;
  timer = setTimeout(() => {
    timer = 0;
    lastFrame = performance.now();
    const batch = [...pending.values()];
    pending.clear();
    batch.forEach(callback => callback(lastFrame));
    schedule();
  }, Math.max(0, 1000 / 24 - (performance.now() - lastFrame)));
}
function wake(milliseconds) {
  deadline = Math.max(deadline, performance.now() + milliseconds);
  schedule();
}
window.requestAnimationFrame = callback => { pending.set(++id, callback); schedule(); return id; };
window.cancelAnimationFrame = key => pending.delete(key);
window.addEventListener('resize', () => wake(2500));
const root = createRoot(document.getElementById('root'));
function render({effect, preset, color, text, size}) {
  const base = '#0b0b0e';
  const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const common = {paused: reduced, intro: !reduced};
  document.body.style.background = effect === 5 || effect === 6 ? 'transparent' : base;
  switch (effect) {
    case 1: return <NeonGlyphs {...common} colors={[color]} density={[.1,.2,.12][preset]} depth={[12,12,18][preset]} dpr={1}/>;
    case 2: return <HoloMosaic {...common} color={base} metalColor={color} tileSize={[1,.65,1][preset]} flipOnClick={preset===2} dpr={1}/>;
    case 3: return <CrystalizedBall {...common} preset={['plasma','nebula','frost'][preset]} color={color} theme="dark" particleCount={10000}/>;
    case 4: return <MicroSlats {...common} preset={['swell','tide','storm'][preset]} color={color} backgroundColor={base}/>;
    case 6: return <Title {...{preset,text,size,color,reduced}}/>;
    case 7: return <ShapeWaves key={preset} shapes={['mixed','circles','triangles'][preset]} color={color} hoverColor="#ffffff" backgroundColor={base} intro={!reduced} paused={reduced} onError={failed}/>;
    case 8: return <CRTWarp color={color} backgroundColor={base} mask={['aperture','shadow','slot'][preset]} intro={!reduced} paused={reduced} dpr={1}/>;
    case 9: return <PlasmaWave colors={[color, hue(color, 70)]} thickness={[.3,.24,.5][preset]} glow={[.8,1.4,1][preset]} core={[.5,.8,.6][preset]} intro={!reduced} paused={reduced} dpr={1}/>;
    case 5: return <TechText text="Vencord manager" fontFamily="Segoe UI" fontWeight={600} fontSize={150} color={color} reveal="area" dashLength={4} dashGap={2} specks={0} intro={reduced?'none':'type'} introDuration={1.4} clickKick guides={false} reach={240} softness={.75} lineStyle="solid" strokeWidth={1} bounce={.55} selection={false} labels={false} draggable={false}/>;
    default: return null;
  }
}
window.chrome.webview.addEventListener('message', ({data}) => {
  if (typeof data.brightness === 'number') {
    document.getElementById('root').style.filter = data.brightness === 100 ? 'none' : 'brightness(' + data.brightness + '%)';
    return;
  }
  if (typeof data.effect === 'number') {
    wake(7000);
    root.render(render(data));
  } else {
    wake(2400);
    const target = document.elementFromPoint(data.x, data.y) || document.querySelector('#root > div') || document.body;
    const init = {bubbles:true, clientX:data.x, clientY:data.y, pointerId:1, pointerType:'mouse', button:0};
    target.dispatchEvent(new PointerEvent(data.type, init));
    if (data.type === 'pointerleave') {
      window.dispatchEvent(new PointerEvent('pointerout', init));
      window.dispatchEvent(new Event('blur'));
    }
  }
});
window.chrome.webview.postMessage('ready');

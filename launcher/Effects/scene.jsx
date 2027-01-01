import React from 'react';
import { createRoot } from 'react-dom/client';
import NeonGlyphs from './NeonGlyphs/NeonGlyphs';
import HoloMosaic from './HoloMosaic/HoloMosaic';
import CrystalizedBall from './CrystalizedBall/CrystalizedBall';
import MicroSlats from './MicroSlats/MicroSlats';

import ParticleText from './ParticleText/ParticleText';
import ASCIIText from './ASCIIText/ASCIIText';
import GlitchText from './GlitchText/GlitchText';
import ElasticMesh from './ElasticMesh/ElasticMesh';
import TitleCanvas, { useFittedSize } from './Titles/TitleCanvas';
import magnetLetters from './Titles/magnetLetters';
import liquidRipple from './Titles/liquidRipple';
import ShapeWaves from './ShapeWaves/ShapeWaves';
import CRTWarp from './CRTWarp/CRTWarp';
import PlasmaWave from './PlasmaWave/PlasmaWave';

function Title({preset,text,size,color,reduced,pad}) {
  const style = {fontFamily:'Segoe UI, sans-serif',fontWeight:600,fontSize:size,color};
  const fitted = useFittedSize(text, size, pad);
  let content;
  if(reduced) content = text;
  else switch(preset) {
    case 1: content = <ASCIIText text={text} fontFamily="Segoe UI" fontWeight={700} textColor={color} colors={[color,color,color]} theme="dark" asciiFontSize={Math.max(5, fitted/4.2)} textSize={fitted} inset={pad} waves={.3} chroma={.8} blocks={.7} scramble={.8} hueShift={0} restful/>; break;
    case 2: content = <TitleCanvas create={magnetLetters} {...{text,size,color,pad}}/>; break;
    case 3: content = <GlitchText className="title-glitch" fontSize={fitted} offset={Math.max(2, fitted*.11)} speed={.8} skew={5} intensity={.45} burstDuration={.7} restful>{text}</GlitchText>; break;
    case 4: content = <TitleCanvas create={liquidRipple} {...{text,size,color,pad}}/>; break;
    case 5: content = <ElasticMesh key={text} text={text} fontFamily="Segoe UI" fontWeight={800} color={color} material="balloon" theme="dark" inset={pad} style={{position:"absolute",inset:0}}/>; break;
    default: content = <ParticleText text={text} fontFamily="Segoe UI" fontSize={fitted+'px'} spacing={1.25} particleSize={1} maxCount={4500} color={color} highlightColor={accentOf(color)} heatRange={size*.5} heatStart={.6} glow={false} scatter={size*1.4} gatherDuration={1100} stagger={300} pointerRepel={size*.5} repelRadius={size*1.1} burstStrength={size/70} idleDrift={.5} restful style={{minHeight:0}}/>;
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
// Moving particles take a neighboring hue. White and gray have none, so they only get darker.
const accentOf = hex => {
  const n = parseInt(hex.slice(1), 16), c = [n >> 16, n >> 8 & 255, n & 255];
  return Math.max(...c) - Math.min(...c) < 24 ? '#8b8b98' : hue(hex, 40);
};
// Share one frame budget between all passes of the selected component.
const pending = new Map();
let id = 0, timer = 0, deadline = 0, lastFrame = 0, smooth = false;
const displayFrame = window.requestAnimationFrame.bind(window);
function runFrame() {
  timer = 0;
  lastFrame = performance.now();
  const batch = [...pending.values()];
  pending.clear();
  batch.forEach(callback => callback(lastFrame));
  schedule();
}
function schedule() {
  // Titles stop by themselves at rest: cutting them off would freeze their letters on the way back.
  if (timer || !pending.size || (!smooth && performance.now() > deadline) || document.hidden) return;
  if (smooth) {
    // Titles follow the pointer: aligned with the display, about 60 frames per second at most.
    timer = -1;
    const tick = () => { if (performance.now() - lastFrame < 14) displayFrame(tick); else runFrame(); };
    displayFrame(tick);
    return;
  }
  timer = setTimeout(runFrame, Math.max(0, 1000 / 24 - (performance.now() - lastFrame)));
}
function wake(milliseconds) {
  deadline = Math.max(deadline, performance.now() + milliseconds);
  schedule();
}
window.requestAnimationFrame = callback => { pending.set(++id, callback); schedule(); return id; };
window.cancelAnimationFrame = key => pending.delete(key);
window.addEventListener('resize', () => wake(2500));
document.addEventListener('visibilitychange', schedule);
const root = createRoot(document.getElementById('root'));
function render({effect, preset, color, text, size, pad = 0}, reduced) {
  const base = '#0b0b0e';
  const common = {paused: reduced, intro: !reduced};
  document.body.style.background = effect === 6 ? 'transparent' : base;
  switch (effect) {
    case 1: return <NeonGlyphs {...common} colors={[color]} density={[.1,.2,.12][preset]} depth={[12,12,18][preset]} dpr={1}/>;
    case 2: return <HoloMosaic {...common} color={base} metalColor={color} tileSize={[1,.65,1][preset]} flipOnClick={preset===2} dpr={1}/>;
    case 3: return <CrystalizedBall {...common} preset={['plasma','nebula','frost'][preset]} color={color} theme="dark" particleCount={10000}/>;
    case 4: return <MicroSlats {...common} preset={['swell','tide','storm'][preset]} color={color} backgroundColor={base}/>;
    case 6: return <Title {...{preset,text,size,color,reduced,pad}}/>;
    case 7: return <ShapeWaves key={preset} shapes={['mixed','circles','triangles'][preset]} color={color} hoverColor="#ffffff" backgroundColor={base} intro={!reduced} paused={reduced} onError={failed}/>;
    case 8: return <CRTWarp color={color} backgroundColor={base} mask={['aperture','shadow','slot'][preset]} intro={!reduced} paused={reduced} dpr={1}/>;
    case 9: return <PlasmaWave colors={[color, hue(color, 70)]} thickness={[.3,.24,.5][preset]} glow={[.8,1.4,1][preset]} core={[.5,.8,.6][preset]} intro={!reduced} paused={reduced} dpr={1}/>;
    default: return null;
  }
}
const backgrounds = [1, 2, 3, 4, 7, 8, 9];
const pointerEvents = ['pointermove', 'pointerdown', 'pointerup', 'pointerleave'];
const integerBetween = (value, min, max) => Number.isInteger(value) && value >= min && value <= max;
const coordinate = value => Number.isFinite(value) && Math.abs(value) <= 32768;
let reducedMotion = matchMedia('(prefers-reduced-motion: reduce)').matches;
let configuration;

function refreshScene() {
  document.getElementById('root').dataset.reducedMotion = String(reducedMotion);
  if (!configuration) return;
  smooth = configuration.effect === 6;
  wake(7000);
  root.render(<React.Fragment key={String(reducedMotion)}>{render(configuration, reducedMotion)}</React.Fragment>);
}

window.chrome.webview.addEventListener('message', ({data}) => {
  if (data === null || typeof data !== 'object' || Array.isArray(data)) return;
  const fields = Object.keys(data).length;
  if (fields === 1 && typeof data.reducedMotion === 'boolean') {
    if (data.reducedMotion !== reducedMotion) {
      reducedMotion = data.reducedMotion;
      refreshScene();
    }
    return;
  }
  if (fields === 1 && integerBetween(data.brightness, 20, 180)) {
    document.getElementById('root').style.filter = data.brightness === 100 ? 'none' : 'brightness(' + data.brightness + '%)';
    return;
  }
  const title = data.effect === 6;
  if ((title || backgrounds.includes(data.effect)) &&
      integerBetween(data.preset, 0, title ? 5 : 2) &&
      typeof data.color === 'string' && data.color.length === 7 && /^#[0-9a-f]{6}$/i.test(data.color) &&
      (title ? fields === 6 && typeof data.text === 'string' && data.text.length <= 256 &&
        integerBetween(data.size, 14, 36) && integerBetween(data.pad, 0, 20) : fields === 3)) {
    configuration = data;
    refreshScene();
  } else if (!reducedMotion && fields === 3 && pointerEvents.includes(data.type) && coordinate(data.x) && coordinate(data.y)) {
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

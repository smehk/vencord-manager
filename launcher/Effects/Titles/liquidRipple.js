import { fitText } from './TitleCanvas';

const STEP = 1 / 240;

// Bilinear sample: without it the water looks like pixels.
const blend = (grid, k, stride, tx, ty) =>
  (grid[k] * (1 - tx) + grid[k + 1] * tx) * (1 - ty) + (grid[k + stride] * (1 - tx) + grid[k + stride + 1] * tx) * ty;

// The title seen through a sheet of water: the pointer leaves a wake and a click drops a stone.
export default function liquidRipple({ text, size, paint, pad, width, height, ratio }) {
  const cols = Math.max(8, Math.ceil(width));
  const rows = Math.max(8, Math.ceil(height));
  let water = new Float32Array(cols * rows);
  let before = new Float32Array(cols * rows);
  const slopesX = new Float32Array(cols * rows);
  const slopesY = new Float32Array(cols * rows);

  const outW = Math.round(width * ratio);
  const outH = Math.round(height * ratio);
  const source = document.createElement('canvas');
  source.width = outW;
  source.height = outH;
  const pen = source.getContext('2d', { willReadFrequently: true });
  pen.scale(ratio, ratio);
  const fit = fitText(pen, { text, size, pad, width });
  const box = pen.measureText('Hg');
  pen.fillStyle = '#fff';
  pen.fillText(text, fit.left, height / 2 + (box.actualBoundingBoxAscent - box.actualBoundingBoxDescent) / 2);
  const pixels = pen.getImageData(0, 0, outW, outH).data;
  const ink = new Uint8Array(outW * outH);
  for (let i = 0; i < ink.length; i++) ink[i] = pixels[i * 4 + 3];

  const image = pen.createImageData(outW, outH);
  const bend = fit.size * 0.5 * ratio;
  const limit = fit.size * 0.32 * ratio;

  const drop = (x, y, radius, depth) => {
    const left = Math.max(1, Math.floor(x - radius));
    const right = Math.min(cols - 2, Math.ceil(x + radius));
    const top = Math.max(1, Math.floor(y - radius));
    const bottom = Math.min(rows - 2, Math.ceil(y + radius));
    for (let j = top; j <= bottom; j++) {
      for (let i = left; i <= right; i++) {
        const distance = Math.hypot(i - x, j - y) / radius;
        if (distance < 1) water[j * cols + i] -= depth * (0.5 + 0.5 * Math.cos(distance * Math.PI));
      }
    }
  };

  // A first drop shows what the title is made of.
  drop(fit.left + fit.size * 0.4, height / 2, fit.size * 0.5, 1.5);
  let spare = 0;
  let drip = 0;
  let calm = false;

  const ripple = () => {
    let peak = 0;
    for (let j = 1; j < rows - 1; j++) {
      for (let k = j * cols + 1, end = (j + 1) * cols - 1; k < end; k++) {
        const level = water[k];
        const pull = water[k - 1] + water[k + 1] + water[k - cols] + water[k + cols] - 4 * level;
        // The wave loses both speed and height, so the text always comes back to rest.
        const next = (level + (level - before[k]) * 0.986 + pull * 0.24) * 0.994;
        before[k] = next;
        if (next > peak) peak = next;
        else if (-next > peak) peak = -next;
      }
    }
    [water, before] = [before, water];
    return peak;
  };

  return {
    press(pointer) {
      drop(pointer.x, pointer.y, fit.size * 0.55, 2);
      drip = 0;
    },
    move(pointer) {
      const dx = pointer.x - pointer.lastX;
      const dy = pointer.y - pointer.lastY;
      const distance = Math.hypot(dx, dy);
      const count = Math.min(12, Math.ceil(distance / 3));
      const depth = Math.min(0.3, 0.1 + distance * 0.02);
      for (let i = 1; i <= count; i++)
        drop(pointer.lastX + (dx * i) / count, pointer.lastY + (dy * i) / count, fit.size * 0.38, depth);
    },
    step(dt, pointer) {
      if (pointer.down && (drip += dt) > 0.22) {
        drip = 0;
        drop(pointer.x, pointer.y, fit.size * 0.5, 1.4);
      }
      let peak = 1;
      spare += dt;
      while (spare >= STEP) {
        peak = ripple();
        spare -= STEP;
      }
      calm = peak < 0.004 && !pointer.down;
      if (calm) {
        water.fill(0);
        before.fill(0);
      }
      return !calm;
    },
    draw(ctx) {
      const out = image.data;
      const tint = [1, 3, 5].map(at => parseInt(paint.color.slice(at, at + 2), 16));
      for (let j = 1; j < rows - 1; j++) {
        for (let k = j * cols + 1, end = (j + 1) * cols - 1; k < end; k++) {
          slopesX[k] = water[k + 1] - water[k - 1];
          slopesY[k] = water[k + cols] - water[k - cols];
        }
      }
      for (let y = 0; y < outH; y++) {
        const gy = Math.min(rows - 1.001, Math.max(0, (y + 0.5) / ratio - 0.5));
        const j = Math.floor(gy);
        const ty = gy - j;
        for (let x = 0; x < outW; x++) {
          const gx = Math.min(cols - 1.001, Math.max(0, (x + 0.5) / ratio - 0.5));
          const i = Math.floor(gx);
          const tx = gx - i;
          const k = j * cols + i;
          const slopeX = blend(slopesX, k, cols, tx, ty);
          const slopeY = blend(slopesY, k, cols, tx, ty);
          const at = (y * outW + x) * 4;
          const sx = x + Math.max(-limit, Math.min(limit, slopeX * bend));
          const sy = y + Math.max(-limit, Math.min(limit, slopeY * bend));
          let alpha = 0;
          if (sx >= 0 && sy >= 0 && sx < outW - 1 && sy < outH - 1) {
            const left = Math.floor(sx);
            const top = Math.floor(sy);
            alpha = blend(ink, top * outW + left, outW, sx - left, sy - top);
          }
          out[at + 3] = alpha;
          if (!alpha) continue;
          // Slopes facing the top left catch the light, the others fall in shadow.
          const light = Math.max(-0.45, Math.min(0.75, (slopeX + slopeY) * 1.5));
          for (let c = 0; c < 3; c++)
            out[at + c] = light > 0 ? tint[c] + (255 - tint[c]) * light : tint[c] * (1 + light);
        }
      }
      ctx.putImageData(image, 0, 0);
    }
  };
}

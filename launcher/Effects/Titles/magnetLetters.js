import { SEPARATE } from '../ElasticMesh/ElasticMesh';
import { fitText } from './TitleCanvas';

const STEP = 1 / 240;

// Letters dodge the pointer. Holding the button makes them orbit it, releasing throws them before they fly home.
export default function magnetLetters({ text, size, paint, pad, width, height, ratio }) {
  const ruler = document.createElement('canvas').getContext('2d');
  const fit = fitText(ruler, { text, size, pad, width });
  const font = ruler.font;
  const box = ruler.measureText('Hg');
  const baseline = (box.actualBoundingBoxAscent - box.actualBoundingBoxDescent) / 2;
  const reach = fit.size * 1.5;

  // Letters of a joined script, such as Arabic, stay together.
  const pieces = SEPARATE.test(text) ? Array.from(new Intl.Segmenter().segment(text), part => part.segment) : [text];
  const letters = [];
  let prefix = '';
  for (const piece of pieces) {
    const start = ruler.measureText(prefix).width;
    prefix += piece;
    if (!piece.trim()) continue;
    const advance = ruler.measureText(prefix).width - start;
    const homeX = fit.left + start + advance / 2;
    const side = letters.length % 2 ? 1 : -1;
    letters.push({
      piece,
      half: Math.min(advance, fit.size) / 2,
      homeX,
      homeY: height / 2,
      x: homeX + side * 6,
      y: height / 2 + side * Math.min(height * 0.3, fit.size),
      vx: 0,
      vy: 0,
      angle: side * 0.6,
      spin: 0,
      still: false
    });
  }

  let loose = 0;
  let clock = 0;
  let spare = 0;

  const advance = (dt, pointer) => {
    clock += dt;
    loose = Math.max(0, loose - dt);
    const home = loose > 0 ? 8 : 95;
    const drag = loose > 0 ? 1.2 : 9;
    letters.forEach((letter, index) => {
      let ax, ay;
      let free = !pointer.down && loose <= 0;
      let turn = -110 * letter.angle - (loose > 0 ? 1 : 9) * letter.spin;
      if (pointer.down) {
        const phase = clock * 5 + (index * 2 * Math.PI) / letters.length;
        const radius = fit.size * (letters.length > 8 ? 0.95 : 0.75);
        ax = 320 * (pointer.x + Math.cos(phase) * radius - letter.x) - 22 * letter.vx;
        ay = 320 * (pointer.y + Math.sin(phase) * radius * 0.7 - letter.y) - 22 * letter.vy;
        turn = 110 * (Math.sin(phase) * 0.7 - letter.angle) - 9 * letter.spin;
      } else {
        ax = home * (letter.homeX - letter.x) - drag * letter.vx;
        ay = home * (letter.homeY - letter.y) - drag * letter.vy;
        if (pointer.inside && loose <= 0) {
          const dx = letter.x - pointer.x;
          const dy = letter.y - pointer.y;
          const distance = Math.hypot(dx, dy);
          if (distance < reach) {
            free = false;
            const push = (1 - distance / reach) ** 2 * fit.size * 170;
            // Right under the pointer there is no direction to flee: alternate up and down.
            const ny = distance > 1 ? dy / distance : index % 2 ? 1 : -1;
            ax += push * (distance > 1 ? dx / distance : 0);
            ay += push * ny;
            turn += (dx < 0 ? -1 : 1) * (1 - distance / reach) * 70;
          }
        }
      }
      letter.vx += ax * dt;
      letter.vy += ay * dt;
      letter.spin += turn * dt;
      letter.x += letter.vx * dt;
      letter.y += letter.vy * dt;
      letter.angle += letter.spin * dt;

      // Lands exactly: a tiny leftover angle or offset would blur the text at rest.
      if (
        free &&
        Math.hypot(letter.x - letter.homeX, letter.y - letter.homeY) < 0.12 &&
        Math.hypot(letter.vx, letter.vy) < 1.5 &&
        Math.abs(letter.angle) < 0.01 &&
        Math.abs(letter.spin) < 0.12
      ) {
        letter.x = letter.homeX;
        letter.y = letter.homeY;
        letter.vx = letter.vy = letter.angle = letter.spin = 0;
        letter.still = true;
        return;
      }

      // A swinging letter has no speed where it turns back: it only rests when nothing pulls it either.
      letter.still =
        Math.hypot(ax, ay) < 3 && Math.abs(turn) < 0.3 && Math.hypot(letter.vx, letter.vy) < 0.4 && Math.abs(letter.spin) < 0.02;

      const edgeY = fit.size * 0.35;
      if (letter.x < letter.half || letter.x > width - letter.half) {
        letter.x = Math.min(width - letter.half, Math.max(letter.half, letter.x));
        letter.vx *= -0.65;
      }
      if (letter.y < edgeY || letter.y > height - edgeY) {
        letter.y = Math.min(height - edgeY, Math.max(edgeY, letter.y));
        letter.vy *= -0.65;
      }
    });
  };

  return {
    release(pointer) {
      loose = 0.45;
      letters.forEach((letter, index) => {
        const angle = Math.atan2(letter.y - pointer.y, letter.x - pointer.x) + (Math.random() - 0.5) * 0.6;
        const speed = fit.size * (12 + Math.random() * 10);
        letter.vx = Math.cos(angle) * speed;
        letter.vy = Math.sin(angle) * speed;
        letter.spin = (index % 2 ? 1 : -1) * (6 + Math.random() * 8);
      });
    },
    step(dt, pointer) {
      spare += dt;
      while (spare >= STEP) {
        advance(STEP, pointer);
        spare -= STEP;
      }
      return pointer.down || loose > 0 || letters.some(letter => !letter.still);
    },
    draw(ctx) {
      ctx.font = font;
      ctx.fillStyle = paint.color;
      ctx.textAlign = 'center';
      ctx.textBaseline = 'alphabetic';
      for (const letter of letters) {
        const cos = Math.cos(letter.angle) * ratio;
        const sin = Math.sin(letter.angle) * ratio;
        ctx.setTransform(cos, sin, -sin, cos, letter.x * ratio, letter.y * ratio);
        ctx.fillText(letter.piece, 0, baseline);
      }
    }
  };
}

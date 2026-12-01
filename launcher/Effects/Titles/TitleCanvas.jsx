import { useEffect, useRef, useState } from 'react';

// Shared frame for the Manager's own titles: canvas size, host pointer events and an animation that stops at rest.
// create(stage) returns { step(dt, pointer) -> still moving?, draw(ctx), press?(pointer), release?(pointer), move?(pointer) }.
export default function TitleCanvas({ create, text, size, color, pad = 0 }) {
  const canvasRef = useRef(null);
  const wakeRef = useRef(null);
  // Read while drawing: picking a color must not restart the animation at every step.
  const paint = useRef({ color });
  paint.current.color = color;

  useEffect(() => {
    const canvas = canvasRef.current;
    const ctx = canvas.getContext('2d');
    const pointer = { x: 0, y: 0, lastX: 0, lastY: 0, inside: false, down: false };
    let scene = null;
    let raf = 0;
    let last = 0;

    const frame = now => {
      raf = 0;
      const dt = last ? Math.min(0.05, (now - last) / 1000) : 1 / 60;
      last = now;
      const moving = scene.step(dt, pointer);
      ctx.setTransform(1, 0, 0, 1, 0, 0);
      ctx.clearRect(0, 0, canvas.width, canvas.height);
      scene.draw(ctx);
      if (moving) wake();
      else last = 0;
    };
    const wake = () => {
      if (!raf && scene) raf = requestAnimationFrame(frame);
    };
    const build = () => {
      const width = canvas.clientWidth;
      const height = canvas.clientHeight;
      if (!width || !height) return;
      const ratio = Math.min(window.devicePixelRatio || 1, 2);
      canvas.width = Math.round(width * ratio);
      canvas.height = Math.round(height * ratio);
      pointer.down = false;
      scene = create({ text, size, paint: paint.current, pad, width, height, ratio });
      last = 0;
      wake();
    };

    const locate = event => {
      const box = canvas.getBoundingClientRect();
      pointer.lastX = pointer.inside ? pointer.x : event.clientX - box.left;
      pointer.lastY = pointer.inside ? pointer.y : event.clientY - box.top;
      pointer.x = event.clientX - box.left;
      pointer.y = event.clientY - box.top;
      pointer.inside = true;
    };
    const move = event => {
      locate(event);
      scene?.move?.(pointer);
      wake();
    };
    const down = event => {
      locate(event);
      pointer.down = true;
      scene?.press?.(pointer);
      wake();
    };
    const up = event => {
      if (!pointer.down) return;
      locate(event);
      pointer.down = false;
      scene?.release?.(pointer);
      wake();
    };
    // The host reports that the pointer left its window as a blur.
    const leave = () => {
      pointer.inside = false;
      pointer.down = false;
      wake();
    };

    wakeRef.current = wake;
    const observer = new ResizeObserver(build);
    observer.observe(canvas);
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerdown', down);
    window.addEventListener('pointerup', up);
    window.addEventListener('blur', leave);
    return () => {
      scene = null;
      cancelAnimationFrame(raf);
      observer.disconnect();
      window.removeEventListener('pointermove', move);
      window.removeEventListener('pointerdown', down);
      window.removeEventListener('pointerup', up);
      window.removeEventListener('blur', leave);
    };
  }, [create, text, size, pad]);

  useEffect(() => wakeRef.current?.(), [color]);

  return (
    <canvas
      ref={canvasRef}
      role="img"
      aria-label={text}
      style={{ position: 'absolute', inset: 0, width: '100%', height: '100%' }}
    />
  );
}

const font = size => `700 ${size}px "Segoe UI", sans-serif`;

// Font size for the titles that only take a number: smaller than asked when the text would not fit.
export function useFittedSize(text, size, pad) {
  const [width, setWidth] = useState(window.innerWidth);
  useEffect(() => {
    const resize = () => setWidth(window.innerWidth);
    window.addEventListener('resize', resize);
    return () => window.removeEventListener('resize', resize);
  }, []);
  const ctx = document.createElement('canvas').getContext('2d');
  // Measured in the heaviest weight these titles use.
  ctx.font = `900 ${size}px "Segoe UI", sans-serif`;
  const room = Math.max(20, width - 2 * pad - 8);
  return Math.max(8, Math.min(size, (size * room) / Math.max(1, ctx.measureText(text).width)));
}

// Largest size that fits the title area, and the left edge that centers the text in it.
export function fitText(ctx, { text, size, pad, width }) {
  ctx.font = font(size);
  const room = Math.max(20, width - 2 * pad - 8);
  const fitted = Math.min(size, (size * room) / Math.max(1, ctx.measureText(text).width));
  ctx.font = font(fitted);
  return { size: fitted, left: (width - ctx.measureText(text).width) / 2 };
}

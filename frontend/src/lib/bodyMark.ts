import type { BodyMark, BodyView } from './api/types';

export const DEFAULT_MARK_SIZE = { width: 0.12, height: 0.08 };
export const MIN_MARK_SIZE = 0.01;

const clamp = (v: number, min: number, max: number) => Math.min(max, Math.max(min, v));
const round = (v: number) => Math.round(v * 10000) / 10000;

/** Converts a pointer position into normalized [0,1] coordinates relative to the diagram box. */
export function normalizePoint(
  clientX: number,
  clientY: number,
  box: { left: number; top: number; width: number; height: number },
): { x: number; y: number } {
  if (box.width <= 0 || box.height <= 0) return { x: 0.5, y: 0.5 };
  return { x: round(clamp((clientX - box.left) / box.width, 0, 1)), y: round(clamp((clientY - box.top) / box.height, 0, 1)) };
}

/** Clamps a mark into the backend's accepted range (x,y in [0,1]; width,height in [0.01,1]). */
export function clampMark(mark: BodyMark): BodyMark {
  return {
    view: mark.view,
    x: round(clamp(mark.x, 0, 1)),
    y: round(clamp(mark.y, 0, 1)),
    width: round(clamp(mark.width, MIN_MARK_SIZE, 1)),
    height: round(clamp(mark.height, MIN_MARK_SIZE, 1)),
  };
}

export function placeMark(view: BodyView, point: { x: number; y: number }, size = DEFAULT_MARK_SIZE): BodyMark {
  return clampMark({ view, ...point, ...size });
}

export function moveMark(mark: BodyMark, dx: number, dy: number): BodyMark {
  return clampMark({ ...mark, x: mark.x + dx, y: mark.y + dy });
}

export function resizeMark(mark: BodyMark, factor: number): BodyMark {
  return clampMark({ ...mark, width: mark.width * factor, height: mark.height * factor });
}

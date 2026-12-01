import { describe, expect, it } from 'vitest';
import { clampMark, moveMark, normalizePoint, placeMark, resizeMark } from './bodyMark';

describe('body mark normalization', () => {
  const box = { left: 100, top: 50, width: 200, height: 400 };

  it('normalizes pointer positions to 0–1 within the diagram box and clamps outside points', () => {
    expect(normalizePoint(200, 250, box)).toEqual({ x: 0.5, y: 0.5 });
    expect(normalizePoint(150, 150, box)).toEqual({ x: 0.25, y: 0.25 });
    expect(normalizePoint(0, 1000, box)).toEqual({ x: 0, y: 1 });
    expect(normalizePoint(10, 10, { left: 0, top: 0, width: 0, height: 0 })).toEqual({ x: 0.5, y: 0.5 });
  });

  it('keeps marks within the accepted ranges', () => {
    expect(placeMark('Back', { x: 0.3, y: 0.7 })).toEqual({ view: 'Back', x: 0.3, y: 0.7, width: 0.12, height: 0.08 });
    expect(clampMark({ view: 'Front', x: -1, y: 2, width: 0, height: 5 })).toEqual({ view: 'Front', x: 0, y: 1, width: 0.01, height: 1 });
    expect(moveMark(placeMark('Front', { x: 0.99, y: 0.5 }), 0.05, 0).x).toBe(1);
    expect(resizeMark(placeMark('Front', { x: 0.5, y: 0.5 }), 0.05)).toMatchObject({ width: 0.01, height: 0.01 });
  });
});

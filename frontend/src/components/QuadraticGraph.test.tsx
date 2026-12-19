import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { normalizeDeepTutorChart } from './chartNormalizer';
import { QuadraticGraph } from './QuadraticGraph';

function parsePath(d: string): Array<{ sx: number; sy: number }> {
  return Array.from(d.matchAll(/[ML]\s*(-?\d+(?:\.\d+)?)[,\s]+(-?\d+(?:\.\d+)?)/g)).map((m) => ({
    sx: Number(m[1]),
    sy: Number(m[2])
  }));
}

describe('QuadraticGraph geometry & accessibility', () => {
  it('plots y = x² with true curvature at intermediate points x = -1.5, -1, 0.5, 1, 1.5', () => {
    const res = normalizeDeepTutorChart(JSON.stringify({
      type: 'line',
      data: { datasets: [{ label: 'y = x²', data: [{ x: -2, y: 4 }, { x: 0, y: 0 }, { x: 2, y: 4 }] }] }
    }));
    expect(res.outcome).toBe('VALID_SUPPORTED');
    const { container } = render(<QuadraticGraph chart={res.chart!} />);

    const svg = container.querySelector('svg[role="img"]');
    expect(svg).toHaveAttribute('aria-label', 'Đồ thị hàm số bậc hai y = x²');
    expect(container.querySelector('desc')?.textContent).toContain('I(0; 0)');

    const samples = Array.from(container.querySelectorAll('circle[data-chart-role="sample-point"]'));
    const sx0 = Number(samples[1].getAttribute('cx'));
    const sy0 = Number(samples[1].getAttribute('cy'));
    const sx2 = Number(samples[2].getAttribute('cx'));
    const sy4 = Number(samples[2].getAttribute('cy'));

    const coords = parsePath(container.querySelector('path[data-chart-role="quadratic-curve"]')!.getAttribute('d')!);
    for (const xVal of [-1.5, -1, 0.5, 1, 1.5]) {
      const targetSx = sx0 + (xVal / 2) * (sx2 - sx0);
      const nearest = coords.reduce((best, p) => (Math.abs(p.sx - targetSx) < Math.abs(best.sx - targetSx) ? p : best));
      const inferredY = 4 * ((sy0 - nearest.sy) / (sy0 - sy4));
      expect(inferredY).toBeCloseTo(xVal * xVal, 1);
    }
  });

  it('plots y = 0.5x² alongside separate reference points M(2,2) and N(2,3) without distortion', () => {
    const res = normalizeDeepTutorChart(JSON.stringify({
      type: 'line',
      data: {
        datasets: [
          {
            label: 'y = 0.5x²',
            data: [{ x: -2, y: 2 }, { x: -1, y: 0.5 }, { x: 0, y: 0 }, { x: 1, y: 0.5 }, { x: 2, y: 2 }]
          },
          {
            label: 'Điểm M(2, 2) và N(2, 3)',
            data: [{ x: 2, y: 2 }, { x: 2, y: 3 }],
            showLine: false
          }
        ]
      }
    }));
    expect(res.outcome).toBe('VALID_SUPPORTED');
    const { container } = render(<QuadraticGraph chart={res.chart!} />);

    const circles = Array.from(container.querySelectorAll('circle[data-chart-role="sample-point"]'));
    expect(circles).toHaveLength(7);
    const ptM = circles[5]; // (2, 2)
    const ptN = circles[6]; // (2, 3)
    const curveEnd = circles[4]; // (2, 2) on parabola

    expect(Number(ptM.getAttribute('cy'))).toBeCloseTo(Number(curveEnd.getAttribute('cy')), 2);
    expect(Number(ptN.getAttribute('cy'))).toBeLessThan(Number(curveEnd.getAttribute('cy')) - 20);
  });

  it('plots shifted parabola y = 2x² - 4x + 1 with explicit vertex marker at I(1; -1)', () => {
    const res = normalizeDeepTutorChart(JSON.stringify({
      type: 'line',
      data: {
        datasets: [
          { label: 'y = 2x² - 4x + 1', data: [{ x: -1, y: 7 }, { x: 0, y: 1 }, { x: 1, y: -1 }, { x: 2, y: 1 }, { x: 3, y: 7 }] }
        ]
      }
    }));
    const { container } = render(<QuadraticGraph chart={res.chart!} />);
    const vertexMarker = container.querySelector('circle[data-chart-role="vertex-marker"]');
    expect(vertexMarker).toBeTruthy();
    expect(vertexMarker?.querySelector('title')?.textContent).toContain('Đỉnh I(1; -1)');
    expect(container.querySelector('figcaption')?.textContent).toContain('mở lên trên');
  });
});

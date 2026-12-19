import { describe, expect, it } from 'vitest';
import {
  evaluateQuadratic,
  extractQuadraticClaims,
  formatQuadratic,
  isPointOnQuadratic,
  normalizeDeepTutorChart,
  sampleQuadraticCurve
} from './chartNormalizer';

describe('chartNormalizer unit tests', () => {
  it('parses standard, Vietnamese decimal, fractional, negative, and shifted quadratic equations', () => {
    expect(extractQuadraticClaims('y = x²')[0]).toMatchObject({ a: 1, b: 0, c: 0 });
    expect(extractQuadraticClaims('y = 0,5x²')[0]).toMatchObject({ a: 0.5, b: 0, c: 0 });
    expect(extractQuadraticClaims('y = (1/2)x^2')[0]).toMatchObject({ a: 0.5, b: 0, c: 0 });
    expect(extractQuadraticClaims('Đồ thị hàm số y = -x² + 2')[0]).toMatchObject({ a: -1, b: 0, c: 2 });
    expect(extractQuadraticClaims('f(x) = 2x² - 4x + 1')[0]).toMatchObject({ a: 2, b: -4, c: 1 });
    expect(extractQuadraticClaims('y = 2 - x²')[0]).toMatchObject({ a: -1, b: 0, c: 2 });
    expect(extractQuadraticClaims('y = \\frac{1}{2}x^{2}')[0]).toMatchObject({ a: 0.5, b: 0, c: 0 });
  });

  it('rejects or ignores non-quadratic equations and flags a = 0', () => {
    expect(extractQuadraticClaims('y = 2x + 1')).toHaveLength(0);
    expect(extractQuadraticClaims('y = x³ + x²')).toHaveLength(0);
    expect(extractQuadraticClaims('y = sin(x) + x²')).toHaveLength(0);
    expect(extractQuadraticClaims('Nhiệt độ trung bình (°C)')).toHaveLength(0);
    expect(extractQuadraticClaims('y = 0x² + 2x + 1')[0]?.invalidZeroA).toBe(true);
  });

  it('evaluates point membership for y = 0.5x² accurately (M(2,2) on curve, N(2,3) off curve)', () => {
    const spec = { a: 0.5, b: 0, c: 0 };
    expect(evaluateQuadratic(0.5, 0, 0, 1)).toBeCloseTo(0.5, 10);
    expect(evaluateQuadratic(0.5, 0, 0, 2)).toBeCloseTo(2.0, 10);
    expect(isPointOnQuadratic(spec, { x: 2, y: 2 }).onCurve).toBe(true);
    expect(isPointOnQuadratic(spec, { x: 2, y: 3 }).onCurve).toBe(false);
    expect(isPointOnQuadratic(spec, { x: -1, y: 0.5 }).onCurve).toBe(true);
    expect(formatQuadratic(0.5, 0, 0)).toBe('y = 0.5x²');
  });

  it('samples quadratic curve deterministically including exact vertex and all sample X coordinates', () => {
    const spec = {
      a: 2, b: -4, c: 1, domainMin: -1, domainMax: 3,
      vertexX: 1, vertexY: -1, opensUp: true,
      canonicalExpression: 'y = 2x² - 4x + 1', source: 'dataset_label' as const
    };
    const samples = [{ x: -1, y: 7 }, { x: 0, y: 1 }, { x: 2, y: 1 }, { x: 3, y: 7 }];
    const curve = sampleQuadraticCurve(spec, samples, 120);
    expect(curve.length).toBeGreaterThanOrEqual(121);
    const vertexPoint = curve.find((p) => Math.abs(p.x - 1) < 1e-9);
    expect(vertexPoint?.y).toBeCloseTo(-1, 9);
    for (const pt of samples) {
      const match = curve.find((p) => Math.abs(p.x - pt.x) < 1e-9);
      expect(match?.y).toBeCloseTo(pt.y, 9);
    }
  });

  it('rejects duplicate JSON keys, axis clipping, and oversized payloads cleanly', () => {
    const dup = normalizeDeepTutorChart('{"type":"line","type":"bar","data":{"labels":[1],"datasets":[{"data":[1]}]}}');
    expect(dup.outcome).toBe('MALFORMED_OR_UNSAFE');
    expect(dup.errorCode).toBe('CHART_DUPLICATE_KEY');

    const clipped = normalizeDeepTutorChart(JSON.stringify({
      type: 'line',
      data: { datasets: [{ label: 'S', data: [{ x: -2, y: 4 }, { x: 2, y: 4 }] }] },
      options: { scales: { x: { min: 0, max: 2 } } }
    }));
    expect(clipped.outcome).toBe('SEMANTICALLY_INCONSISTENT');
    expect(clipped.errorCode).toBe('CHART_AXIS_CLIPS_DATA');

    const huge = normalizeDeepTutorChart('{"type":"line","data":{"labels":["' + 'a'.repeat(130000) + '"],"datasets":[{"data":[1]}]}}');
    expect(huge.outcome).toBe('MALFORMED_OR_UNSAFE');
    expect(huge.errorCode).toBe('CHART_LIMIT_EXCEEDED');
  });

  it('supports quadratic curve paired with a separate unlinked reference scatter dataset for M(2,2) and N(2,3)', () => {
    const res = normalizeDeepTutorChart(JSON.stringify({
      type: 'line',
      data: {
        datasets: [
          {
            label: 'y = 0.5x²',
            data: [{ x: -2, y: 2 }, { x: -1, y: 0.5 }, { x: 0, y: 0 }, { x: 1, y: 0.5 }, { x: 2, y: 2 }],
            borderColor: '#0369a1'
          },
          {
            label: 'Điểm kiểm tra M và N',
            data: [{ x: 2, y: 2 }, { x: 2, y: 3 }],
            showLine: false,
            borderColor: '#be123c'
          }
        ]
      }
    }));
    expect(res.outcome).toBe('VALID_SUPPORTED');
    expect(res.chart?.semanticMode).toBe('QUADRATIC_FUNCTION');
    expect(res.chart?.series[0].quadratic?.a).toBe(0.5);
    expect(res.chart?.series[1].quadratic).toBeNull();
  });
});

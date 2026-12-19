import fs from 'node:fs';
import path from 'node:path';
import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { LessonPreview } from './LessonPreview';

interface ParityFixture {
  id: string;
  name: string;
  category: string;
  provenance: string;
  expectedOutcome: 'VALID_SUPPORTED' | 'VALID_UNSUPPORTED' | 'MALFORMED_OR_UNSAFE' | 'SEMANTICALLY_INCONSISTENT';
  expectedQualityCode: string;
  expectedRenderLimitation: boolean;
  expectedSemanticMode: 'DATA_VISUALIZATION' | 'QUADRATIC_FUNCTION' | null;
  expectedXAxisMode: 'category' | 'numeric' | 'xy' | null;
  expectedQuadratic: {
    a: number;
    b: number;
    c: number;
    vertex: [number, number];
    opensUp: boolean;
    checkPoints: Array<{ x: number; y: number }>;
  } | null;
  rawJson: string;
}

const fixturesPath = path.resolve(__dirname, '../../../docs/testing/fixtures/deeptutor-charts/parity-fixtures.json');
const manifest = JSON.parse(fs.readFileSync(fixturesPath, 'utf8')) as { fixtures: ParityFixture[] };

function renderChartFigure(rawJson: string) {
  return render(
    <LessonPreview
      body="raw fallback must stay hidden"
      blocks={[
        {
          id: 'fig-1',
          type: 'figure',
          status: 'ready',
          payload: { render_type: 'chartjs', code: { content: rawJson } }
        }
      ]}
    />
  ).container;
}

function parseSvgPathCoords(d: string): Array<{ sx: number; sy: number }> {
  const matches = Array.from(d.matchAll(/[ML]\s*(-?\d+(?:\.\d+)?)[,\s]+(-?\d+(?:\.\d+)?)/g));
  return matches.map((m) => ({ sx: Number(m[1]), sy: Number(m[2]) }));
}

describe('DeepTutor Chart.js P1 contract parity & quadratic geometry', () => {
  it.each(manifest.fixtures.map((f) => [f.id, f] as const))(
    'fixture %s matches backend/frontend contract classification safely',
    (_id, fixture) => {
      const view = renderChartFigure(fixture.rawJson);

      // Security invariant: never inject executable or external elements
      expect(view.querySelector('script, iframe, [onload], [onclick], a[href], img[src]')).toBeNull();
      expect(view).not.toHaveTextContent('raw fallback must stay hidden');

      if (fixture.expectedOutcome === 'VALID_SUPPORTED') {
        const svg = view.querySelector('svg[role="img"]');
        expect(svg, `Fixture ${fixture.id} (${fixture.name}) should render an SVG chart`).toBeTruthy();
        expect(view.querySelector('table')).toBeTruthy();

        if (fixture.expectedSemanticMode === 'QUADRATIC_FUNCTION') {
          expect(
            view.querySelector('path[data-chart-role="quadratic-curve"]'),
            `Fixture ${fixture.id} must render a sampled quadratic curve path`
          ).toBeTruthy();
          expect(view.querySelectorAll('circle[data-chart-role="sample-point"]').length).toBeGreaterThan(0);
        } else {
          expect(
            view.querySelector('path[data-chart-role="quadratic-curve"]'),
            `Fixture ${fixture.id} (${fixture.name}) must NOT invent a quadratic curve`
          ).toBeNull();
        }
      } else if (fixture.expectedOutcome === 'SEMANTICALLY_INCONSISTENT') {
        expect(view.querySelector('path[data-chart-role="quadratic-curve"]')).toBeNull();
        const alert = view.querySelector('[role="alert"]');
        expect(alert, `Fixture ${fixture.id} must render a visible Vietnamese academic warning`).toBeTruthy();
        expect(alert?.textContent ?? '').toMatch(/mâu thuẫn|không khớp|không hợp lệ|cần/i);
        expect(view.querySelector('table')).toBeTruthy();
      } else {
        expect(view.querySelector('svg[role="img"]')).toBeNull();
        expect(view.querySelector('[role="status"], [role="alert"]')).toBeTruthy();
      }
    }
  );

  it('Case 1: y = x² renders a true U-shaped parabola (at x=1, y=1 rather than linear y=2) and keeps sparse points', () => {
    const fixture = manifest.fixtures.find((f) => f.id === 'DT-CHART-009')!;
    const view = renderChartFigure(fixture.rawJson);

    const curve = view.querySelector('path[data-chart-role="quadratic-curve"]');
    expect(curve).toBeTruthy();
    expect(view.querySelector('polyline')).toBeNull();

    const samples = Array.from(view.querySelectorAll('circle[data-chart-role="sample-point"]'));
    expect(samples).toHaveLength(3);

    const sxNeg2 = Number(samples[0].getAttribute('cx'));
    const syNeg2 = Number(samples[0].getAttribute('cy')); // y = 4
    const sxZero = Number(samples[1].getAttribute('cx'));
    const syZero = Number(samples[1].getAttribute('cy')); // y = 0
    const sxPos2 = Number(samples[2].getAttribute('cx'));
    const syPos2 = Number(samples[2].getAttribute('cy')); // y = 4

    expect(syNeg2).toBeLessThan(syZero);
    expect(syPos2).toBeCloseTo(syNeg2, 3);

    // At x = 1, sx1 is halfway between x=0 and x=2.
    const sxAt1 = (sxZero + sxPos2) / 2;
    const coords = parseSvgPathCoords(curve!.getAttribute('d') ?? '');
    expect(coords.length).toBeGreaterThanOrEqual(40);
    const nearestTo1 = coords.reduce((best, p) => (Math.abs(p.sx - sxAt1) < Math.abs(best.sx - sxAt1) ? p : best));

    // Convert SVG y back to mathematical y using verified anchors y=0 (syZero) and y=4 (syPos2).
    const mathYAt1 = 4 * ((syZero - nearestTo1.sy) / (syZero - syPos2));
    expect(mathYAt1).toBeCloseTo(1.0, 1);
    expect(Math.abs(mathYAt1 - 2.0)).toBeGreaterThan(0.8);
  });

  it('Case 2: y = 0.5x² with upstream options plots 0.5x² accurately and renders title/axes', () => {
    const fixture = manifest.fixtures.find((f) => f.id === 'DT-CHART-010')!;
    const view = renderChartFigure(fixture.rawJson);

    const curve = view.querySelector('path[data-chart-role="quadratic-curve"]');
    expect(curve).toBeTruthy();
    expect(view).toHaveTextContent('Đồ thị hàm số y = 0.5x²');

    const samples = Array.from(view.querySelectorAll('circle[data-chart-role="sample-point"]'));
    expect(samples).toHaveLength(5);
    const sxZero = Number(samples[2].getAttribute('cx'));
    const syZero = Number(samples[2].getAttribute('cy')); // y = 0
    const sxOne = Number(samples[3].getAttribute('cx'));
    const syOne = Number(samples[3].getAttribute('cy')); // y = 0.5
    const sxTwo = Number(samples[4].getAttribute('cx'));
    const syTwo = Number(samples[4].getAttribute('cy')); // y = 2

    // Verify y(1) / y(2) = 0.5 / 2 = 0.25 (NOT 0.5 linear and NOT y=x² substitution).
    const ratio = (syZero - syOne) / (syZero - syTwo);
    expect(ratio).toBeCloseTo(0.25, 2);

    const coords = parseSvgPathCoords(curve!.getAttribute('d') ?? '');
    const nearestToOne = coords.reduce((best, p) => (Math.abs(p.sx - sxOne) < Math.abs(best.sx - sxOne) ? p : best));
    expect(nearestToOne.sy).toBeCloseTo(syOne, 1);
    expect(sxTwo).toBeGreaterThan(sxZero);
  });

  it('Case 3: y = -x² + 2 opens downward with vertex (0,2) above endpoints (-2,-2) and (2,-2)', () => {
    const fixture = manifest.fixtures.find((f) => f.id === 'DT-CHART-011')!;
    const view = renderChartFigure(fixture.rawJson);

    const curve = view.querySelector('path[data-chart-role="quadratic-curve"]');
    expect(curve).toBeTruthy();
    const samples = Array.from(view.querySelectorAll('circle[data-chart-role="sample-point"]'));
    const syEndLeft = Number(samples[0].getAttribute('cy')); // (-2, -2)
    const syVertex = Number(samples[2].getAttribute('cy')); // (0, 2)
    const syEndRight = Number(samples[4].getAttribute('cy')); // (2, -2)

    expect(syVertex).toBeLessThan(syEndLeft);
    expect(syVertex).toBeLessThan(syEndRight);
    expect(syEndLeft).toBeCloseTo(syEndRight, 2);
  });

  it('Case 4: y = 2x² - 4x + 1 places vertex (1,-1) at the minimum of the rendered curve', () => {
    const fixture = manifest.fixtures.find((f) => f.id === 'DT-CHART-012')!;
    const view = renderChartFigure(fixture.rawJson);

    const curve = view.querySelector('path[data-chart-role="quadratic-curve"]');
    expect(curve).toBeTruthy();
    const samples = Array.from(view.querySelectorAll('circle[data-chart-role="sample-point"]'));
    const sxVertex = Number(samples[2].getAttribute('cx')); // (1, -1)
    const syVertex = Number(samples[2].getAttribute('cy'));

    const coords = parseSvgPathCoords(curve!.getAttribute('d') ?? '');
    const lowestOnScreen = coords.reduce((best, p) => (p.sy > best.sy ? p : best));
    expect(lowestOnScreen.sx).toBeCloseTo(sxVertex, 1);
    expect(lowestOnScreen.sy).toBeCloseTo(syVertex, 1);
  });

  it('Case 5 & non-math line charts: never invent parabolas without an explicit validated equation', () => {
    const noEq = manifest.fixtures.find((f) => f.id === 'DT-CHART-014')!;
    const viewNoEq = renderChartFigure(noEq.rawJson);
    expect(viewNoEq.querySelector('path[data-chart-role="quadratic-curve"]')).toBeNull();
    expect(viewNoEq.querySelector('polyline')).toBeTruthy();

    const biz = manifest.fixtures.find((f) => f.id === 'DT-CHART-015')!;
    const viewBiz = renderChartFigure(biz.rawJson);
    expect(viewBiz.querySelector('path[data-chart-role="quadratic-curve"]')).toBeNull();
    expect(viewBiz.querySelector('polyline')).toBeTruthy();
  });
});

import React, { useMemo, useState } from 'react';
import type { InteractiveRendererProps } from '../../../lib/interactiveTypes';
import { Button, FormField, InlineAlert, Select, TextInput } from '../../ui/primitives';

interface RangeSpec { min: number; max: number; step: number }

interface QuadraticConfig {
  aRange: RangeSpec;
  bRange: RangeSpec;
  cRange: RangeSpec;
  initial: { a: number; b: number; c: number };
  xDomain: { min: number; max: number };
  yDomain: { min: number; max: number };
  targetPrompt?: string;
  predictionTask?: { targetA: number; targetB: number; targetC: number; sampleX: number; question: string };
}

function fmt(n: number): string {
  return Number.isInteger(n) ? String(n) : n.toFixed(2).replace(/\.?0+$/, '');
}

function formatFormula(a: number, b: number, c: number): string {
  const aPart = `${fmt(a)}x²`;
  const bPart = b === 0 ? '' : b > 0 ? ` + ${fmt(b)}x` : ` - ${fmt(Math.abs(b))}x`;
  const cPart = c === 0 ? '' : c > 0 ? ` + ${fmt(c)}` : ` - ${fmt(Math.abs(c))}`;
  return `y = ${aPart}${bPart}${cPart}`;
}

export default function QuadraticExplorerRenderer({ spec, busy, onSubmitPayload }: InteractiveRendererProps) {
  const cfg = spec.configuration as unknown as QuadraticConfig;
  const [a, setA] = useState<number>(cfg.initial?.a ?? 1);
  const [b, setB] = useState<number>(cfg.initial?.b ?? 0);
  const [c, setC] = useState<number>(cfg.initial?.c ?? 0);

  const sampleX = cfg.predictionTask?.sampleX ?? 2;
  const [predVx, setPredVx] = useState('');
  const [predVy, setPredVy] = useState('');
  const [predOpensUp, setPredOpensUp] = useState<'up' | 'down'>('up');
  const [predSampleY, setPredSampleY] = useState('');
  const [formError, setFormError] = useState<string | null>(null);

  const safeA = Math.abs(a) < 1e-6 ? 0.5 : a;
  const vx = -b / (2 * safeA);
  const vy = safeA * vx * vx + b * vx + c;
  const sampleYVal = safeA * sampleX * sampleX + b * sampleX + c;

  const xMin = cfg.xDomain?.min ?? -5;
  const xMax = cfg.xDomain?.max ?? 5;
  const yMin = cfg.yDomain?.min ?? -6;
  const yMax = cfg.yDomain?.max ?? 8;
  const vertexCropped = vx < xMin || vx > xMax || vy < yMin || vy > yMax;

  const plotLeft = 52;
  const plotRight = 560;
  const plotTop = 24;
  const plotBottom = 250;
  const mapX = (x: number) => plotLeft + ((x - xMin) / (xMax - xMin || 1)) * (plotRight - plotLeft);
  const mapY = (y: number) => plotBottom - ((y - yMin) / (yMax - yMin || 1)) * (plotBottom - plotTop);

  const curvePath = useMemo(() => {
    const pts: string[] = [];
    const steps = 120;
    for (let i = 0; i <= steps; i++) {
      const x = xMin + ((xMax - xMin) * i) / steps;
      const y = safeA * x * x + b * x + c;
      if (y >= yMin - 2 && y <= yMax + 2) {
        const clampedY = Math.max(yMin, Math.min(yMax, y));
        pts.push(`${pts.length === 0 ? 'M' : 'L'}${mapX(x).toFixed(1)},${mapY(clampedY).toFixed(1)}`);
      }
    }
    return pts.join(' ');
  }, [safeA, b, c, xMin, xMax, yMin, yMax]);

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    const nvx = Number(predVx);
    const nvy = Number(predVy);
    const nsy = Number(predSampleY);
    if (!Number.isFinite(nvx) || !Number.isFinite(nvy) || !Number.isFinite(nsy) || predVx.trim() === '' || predVy.trim() === '' || predSampleY.trim() === '') {
      setFormError('Vui lòng nhập đầy đủ giá trị số hợp lệ cho hoành độ đỉnh, tung độ đỉnh và giá trị mẫu.');
      return;
    }
    setFormError(null);
    onSubmitPayload({
      a: safeA,
      b,
      c,
      vertexX: nvx,
      vertexY: nvy,
      opensUp: predOpensUp === 'up',
      sampleY: nsy
    });
  };

  return (
    <div className="space-y-4">
      {cfg.targetPrompt && <p className="text-sm font-medium text-slate-800">{cfg.targetPrompt}</p>}

      <div className="grid gap-4 lg:grid-cols-[1.2fr_.8fr]">
        <div className="rounded-xl border border-slate-200 bg-slate-50/60 p-3">
          <div className="mb-2 flex flex-wrap items-center justify-between gap-2 text-xs">
            <span data-testid="quadratic-formula" className="font-mono text-sm font-bold text-brand-800">
              {formatFormula(safeA, b, c)}
            </span>
            <span className="text-slate-600">
              Đỉnh hiện tại: <strong>I({fmt(vx)}; {fmt(vy)})</strong> · {safeA > 0 ? 'Mở lên trên' : 'Mở xuống dưới'}
            </span>
          </div>

          <svg viewBox="0 0 600 280" role="img" aria-label={`Đồ thị tương tác ${formatFormula(safeA, b, c)}`} className="w-full rounded-lg bg-white">
            {/* Axes */}
            {yMin <= 0 && yMax >= 0 && (
              <line x1={plotLeft} y1={mapY(0)} x2={plotRight} y2={mapY(0)} stroke="#475569" strokeWidth="1.2" />
            )}
            {xMin <= 0 && xMax >= 0 && (
              <line x1={mapX(0)} y1={plotTop} x2={mapX(0)} y2={plotBottom} stroke="#475569" strokeWidth="1.2" />
            )}
            {/* Axis of symmetry */}
            {vx >= xMin && vx <= xMax && (
              <line x1={mapX(vx)} y1={plotTop} x2={mapX(vx)} y2={plotBottom} stroke="#94a3b8" strokeDasharray="4 4" strokeWidth="1" />
            )}
            {/* Parabola curve */}
            {curvePath && <path d={curvePath} fill="none" stroke="#114499" strokeWidth="2.5" />}
            {/* Vertex marker */}
            {!vertexCropped && (
              <circle cx={mapX(vx)} cy={mapY(vy)} r="5" fill="#ffffff" stroke="#dc2626" strokeWidth="2.5">
                <title>{`Đỉnh I(${fmt(vx)}; ${fmt(vy)})`}</title>
              </circle>
            )}
            {/* Sample point marker */}
            {sampleX >= xMin && sampleX <= xMax && sampleYVal >= yMin && sampleYVal <= yMax && (
              <circle cx={mapX(sampleX)} cy={mapY(sampleYVal)} r="4.5" fill="#059669">
                <title>{`Điểm (${fmt(sampleX)}; ${fmt(sampleYVal)})`}</title>
              </circle>
            )}
            <text x={plotRight} y={plotBottom + 18} textAnchor="end" fontSize="11" fill="#475569">x ∈ [{xMin}, {xMax}]</text>
            <text x={plotLeft - 6} y={plotTop + 10} textAnchor="end" fontSize="11" fill="#475569">y ∈ [{yMin}, {yMax}]</text>
          </svg>

          {vertexCropped && (
            <div className="mt-2">
              <InlineAlert tone="warning" title="Đỉnh nằm ngoài khung đồ thị">
                Đỉnh I({fmt(vx)}; {fmt(vy)}) đang nằm ngoài miền hiển thị hiện tại. Điều chỉnh lại hệ số để quan sát đầy đủ đỉnh parabol.
              </InlineAlert>
            </div>
          )}
        </div>

        <div className="space-y-4">
          <div className="space-y-3 rounded-xl border border-slate-200 p-4">
            <h3 className="text-sm font-semibold text-slate-900">1. Điều chỉnh hệ số (bàn phím hoặc kéo)</h3>
            <label className="block text-xs font-medium text-slate-700">
              Hệ số a ({fmt(safeA)}, khác 0)
              <input
                aria-label="Hệ số a"
                type="range"
                min={cfg.aRange?.min ?? -3}
                max={cfg.aRange?.max ?? 3}
                step={cfg.aRange?.step ?? 0.5}
                value={safeA}
                onChange={(e) => {
                  const val = Number(e.target.value);
                  setA(Math.abs(val) < 1e-6 ? 0.5 : val);
                }}
                className="mt-1 w-full accent-brand-700"
              />
            </label>
            <label className="block text-xs font-medium text-slate-700">
              Hệ số b ({fmt(b)})
              <input
                aria-label="Hệ số b"
                type="range"
                min={cfg.bRange?.min ?? -6}
                max={cfg.bRange?.max ?? 6}
                step={cfg.bRange?.step ?? 1}
                value={b}
                onChange={(e) => setB(Number(e.target.value))}
                className="mt-1 w-full accent-brand-700"
              />
            </label>
            <label className="block text-xs font-medium text-slate-700">
              Hệ số c ({fmt(c)})
              <input
                aria-label="Hệ số c"
                type="range"
                min={cfg.cRange?.min ?? -6}
                max={cfg.cRange?.max ?? 6}
                step={cfg.cRange?.step ?? 1}
                value={c}
                onChange={(e) => setC(Number(e.target.value))}
                className="mt-1 w-full accent-brand-700"
              />
            </label>
          </div>

          <form onSubmit={handleSubmit} className="space-y-3 rounded-xl border border-slate-200 p-4">
            <h3 className="text-sm font-semibold text-slate-900">2. Dự đoán & Kiểm chứng</h3>
            {cfg.predictionTask?.question && <p className="text-xs text-slate-600">{cfg.predictionTask.question}</p>}
            <div className="grid gap-3 sm:grid-cols-2">
              <FormField id="quad-vx" label="Hoành độ đỉnh x_I" required>
                <TextInput id="quad-vx" type="number" step="any" value={predVx} onChange={(e) => setPredVx(e.target.value)} />
              </FormField>
              <FormField id="quad-vy" label="Tung độ đỉnh y_I" required>
                <TextInput id="quad-vy" type="number" step="any" value={predVy} onChange={(e) => setPredVy(e.target.value)} />
              </FormField>
            </div>
            <div className="grid gap-3 sm:grid-cols-2">
              <FormField id="quad-dir" label="Chiều bề lõm" required>
                <Select id="quad-dir" value={predOpensUp} onChange={(e) => setPredOpensUp(e.target.value as 'up' | 'down')}>
                  <option value="up">Mở lên trên (a &gt; 0)</option>
                  <option value="down">Mở xuống dưới (a &lt; 0)</option>
                </Select>
              </FormField>
              <FormField id="quad-sy" label={`Giá trị f(${fmt(sampleX)})`} required>
                <TextInput id="quad-sy" type="number" step="any" value={predSampleY} onChange={(e) => setPredSampleY(e.target.value)} />
              </FormField>
            </div>
            {formError && <p role="alert" className="text-xs text-red-700">{formError}</p>}
            <Button type="submit" loading={busy} className="w-full">Nộp bài & kiểm tra</Button>
          </form>
        </div>
      </div>
    </div>
  );
}

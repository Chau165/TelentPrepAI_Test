import React, { useState } from 'react';
import type { InteractiveRendererProps } from '../../../lib/interactiveTypes';
import { Button, FormField, TextInput } from '../../ui/primitives';

interface RangeInit { min: number; max: number; step: number; initial: number }

interface MotionConfig {
  scenario: string;
  massRangeKg: RangeInit;
  forceRangeN: RangeInit;
  timeRangeS: RangeInit;
  initialVelocityMs: number;
  units: { mass: string; force: string; time: string; acceleration: string; velocity: string; distance: string };
  predictionPrompt: string;
}

export default function MotionExplorerRenderer({ spec, busy, onSubmitPayload }: InteractiveRendererProps) {
  const cfg = spec.configuration as unknown as MotionConfig;
  const [massKg, setMassKg] = useState(cfg.massRangeKg?.initial ?? 4);
  const [forceN, setForceN] = useState(cfg.forceRangeN?.initial ?? 12);
  const [timeS, setTimeS] = useState(cfg.timeRangeS?.initial ?? 5);

  const [predA, setPredA] = useState('');
  const [predV, setPredV] = useState('');
  const [predS, setPredS] = useState('');
  const [error, setError] = useState<string | null>(null);

  const v0 = cfg.initialVelocityMs ?? 0;
  const a = forceN / Math.max(0.1, massKg);
  const v = v0 + a * timeS;
  const s = v0 * timeS + 0.5 * a * timeS * timeS;

  const maxV = Math.max(20, Math.abs(v) * 1.2);
  const maxT = Math.max(1, cfg.timeRangeS?.max ?? 10);
  const plotLeft = 48;
  const plotRight = 540;
  const plotTop = 22;
  const plotBottom = 180;
  const xAt = (t: number) => plotLeft + (t / maxT) * (plotRight - plotLeft);
  const yAt = (vel: number) => plotBottom - (Math.max(0, vel) / maxV) * (plotBottom - plotTop);

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    const na = Number(predA);
    const nv = Number(predV);
    const ns = Number(predS);
    if (!Number.isFinite(na) || !Number.isFinite(nv) || !Number.isFinite(ns) || predA.trim() === '' || predV.trim() === '' || predS.trim() === '') {
      setError('Vui lòng nhập đầy đủ giá trị số hợp lệ cho gia tốc, vận tốc cuối và quãng đường.');
      return;
    }
    setError(null);
    onSubmitPayload({ massKg, forceN, timeS, acceleration: na, finalVelocity: nv, distance: ns });
  };

  return (
    <div className="space-y-4">
      <p className="text-sm text-slate-800">{cfg.scenario}</p>

      <div className="grid gap-4 lg:grid-cols-[1.15fr_.85fr]">
        <div className="space-y-3 rounded-xl border border-slate-200 bg-slate-50/70 p-4">
          <div data-testid="physics-live-readout" className="grid grid-cols-3 gap-2 text-center">
            <div className="rounded-lg bg-white p-2.5 shadow-sm">
              <p className="text-[11px] text-slate-500">Gia tốc a = F/m</p>
              <p className="mt-0.5 text-sm font-bold text-brand-800">{a.toFixed(2)} m/s²</p>
            </div>
            <div className="rounded-lg bg-white p-2.5 shadow-sm">
              <p className="text-[11px] text-slate-500">Vận tốc cuối v</p>
              <p className="mt-0.5 text-sm font-bold text-emerald-700">{v.toFixed(2)} m/s</p>
            </div>
            <div className="rounded-lg bg-white p-2.5 shadow-sm">
              <p className="text-[11px] text-slate-500">Quãng đường s</p>
              <p className="mt-0.5 text-sm font-bold text-indigo-700">{s.toFixed(2)} m</p>
            </div>
          </div>

          <svg viewBox="0 0 580 210" role="img" aria-label="Đồ thị vận tốc theo thời gian v(t)" className="w-full rounded-lg bg-white">
            <line x1={plotLeft} y1={plotTop} x2={plotLeft} y2={plotBottom} stroke="#475569" strokeWidth="1.2" />
            <line x1={plotLeft} y1={plotBottom} x2={plotRight} y2={plotBottom} stroke="#475569" strokeWidth="1.2" />
            <polygon
              points={`${xAt(0)},${plotBottom} ${xAt(0)},${yAt(v0)} ${xAt(timeS)},${yAt(v)} ${xAt(timeS)},${plotBottom}`}
              fill="#dbeafe"
            />
            <line x1={xAt(0)} y1={yAt(v0)} x2={xAt(timeS)} y2={yAt(v)} stroke="#114499" strokeWidth="2.5" />
            <circle cx={xAt(timeS)} cy={yAt(v)} r="5" fill="#dc2626" />
            <text x={plotRight} y={plotBottom + 20} textAnchor="end" fontSize="11" fill="#475569">t (s)</text>
            <text x={plotLeft - 6} y={plotTop + 10} textAnchor="end" fontSize="11" fill="#475569">v (m/s)</text>
            <text x={xAt(timeS)} y={Math.max(18, yAt(v) - 8)} textAnchor="middle" fontSize="11" fontWeight="700" fill="#1e3a8a">
              ({timeS}s; {v.toFixed(1)} m/s)
            </text>
          </svg>

          <div className="space-y-2.5 rounded-lg bg-white p-3">
            <label className="block text-xs font-medium text-slate-700">
              Khối lượng m: <strong>{massKg} {cfg.units?.mass ?? 'kg'}</strong>
              <input aria-label="Khối lượng m (kg)" type="range" min={cfg.massRangeKg?.min ?? 1} max={cfg.massRangeKg?.max ?? 20} step={cfg.massRangeKg?.step ?? 1} value={massKg} onChange={(e) => setMassKg(Number(e.target.value))} className="mt-1 w-full accent-brand-700" />
            </label>
            <label className="block text-xs font-medium text-slate-700">
              Lực kéo F: <strong>{forceN} {cfg.units?.force ?? 'N'}</strong>
              <input aria-label="Lực kéo F (N)" type="range" min={cfg.forceRangeN?.min ?? 0} max={cfg.forceRangeN?.max ?? 40} step={cfg.forceRangeN?.step ?? 2} value={forceN} onChange={(e) => setForceN(Number(e.target.value))} className="mt-1 w-full accent-brand-700" />
            </label>
            <label className="block text-xs font-medium text-slate-700">
              Thời gian t: <strong>{timeS} {cfg.units?.time ?? 's'}</strong>
              <input aria-label="Thời gian t (s)" type="range" min={cfg.timeRangeS?.min ?? 1} max={cfg.timeRangeS?.max ?? 10} step={cfg.timeRangeS?.step ?? 1} value={timeS} onChange={(e) => setTimeS(Number(e.target.value))} className="mt-1 w-full accent-brand-700" />
            </label>
          </div>
        </div>

        <form onSubmit={handleSubmit} className="space-y-3 rounded-xl border border-slate-200 p-4">
          <h3 className="text-sm font-semibold text-slate-900">Kiểm chứng công thức định luật II Newton</h3>
          <p className="text-xs text-slate-600">{cfg.predictionPrompt}</p>
          <FormField id="phys-a" label="Dự đoán gia tốc a (m/s²)" required>
            <TextInput id="phys-a" type="number" step="any" value={predA} onChange={(e) => setPredA(e.target.value)} />
          </FormField>
          <FormField id="phys-v" label="Dự đoán vận tốc cuối v (m/s)" required>
            <TextInput id="phys-v" type="number" step="any" value={predV} onChange={(e) => setPredV(e.target.value)} />
          </FormField>
          <FormField id="phys-s" label="Dự đoán quãng đường s (m)" required>
            <TextInput id="phys-s" type="number" step="any" value={predS} onChange={(e) => setPredS(e.target.value)} />
          </FormField>
          {error && <p role="alert" className="text-xs text-red-700">{error}</p>}
          <Button type="submit" loading={busy} className="w-full">Nộp bài & kiểm tra đơn vị SI</Button>
        </form>
      </div>
    </div>
  );
}

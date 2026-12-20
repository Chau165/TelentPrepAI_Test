import React, { useState } from 'react';
import type { InteractiveRendererProps } from '../../../lib/interactiveTypes';
import { Button, Select } from '../../ui/primitives';

interface AnatomyHotspot { id: string; labelNumber: number; x: number; y: number; hint?: string }
interface AnatomyLabel { id: string; name: string; functionSummary?: string }
interface AnatomyConfig {
  diagramKind: string;
  diagramTitle: string;
  hotspots: AnatomyHotspot[];
  labelBank: AnatomyLabel[];
}

export default function AnatomyLabelerRenderer({ spec, busy, onSubmitPayload }: InteractiveRendererProps) {
  const cfg = spec.configuration as unknown as AnatomyConfig;
  const hotspots = cfg.hotspots ?? [];
  const labelBank = cfg.labelBank ?? [];

  const [mapping, setMapping] = useState<Record<string, string>>({});
  const [activeHotspot, setActiveHotspot] = useState<string>(hotspots[0]?.id ?? '');
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    const missing = hotspots.filter((h) => !mapping[h.id]);
    if (missing.length > 0) {
      setError(`Vui lòng gán nhãn cho đủ ${hotspots.length} vị trí trên sơ đồ trước khi nộp bài.`);
      return;
    }
    setError(null);
    onSubmitPayload({ mapping });
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <div className="grid gap-4 lg:grid-cols-[1.05fr_.95fr]">
        <div className="rounded-xl border border-emerald-200 bg-emerald-50/40 p-4">
          <h3 className="text-sm font-semibold text-slate-900">{cfg.diagramTitle}</h3>
          <svg viewBox="0 0 100 100" role="img" aria-label={cfg.diagramTitle} className="mt-2 w-full max-h-72 rounded-lg bg-white p-1">
            {/* Cell Wall (outer polygon) */}
            <rect x="6" y="10" width="88" height="80" rx="14" fill="#ecfdf5" stroke="#047857" strokeWidth="3.5" />
            {/* Plasma membrane */}
            <rect x="11" y="15" width="78" height="70" rx="10" fill="#f0fdf4" stroke="#10b981" strokeWidth="1.2" strokeDasharray="2 1" />
            {/* Central Vacuole */}
            <ellipse cx="70" cy="54" rx="14" ry="20" fill="#dbeafe" stroke="#2563eb" strokeWidth="1.5" />
            {/* Nucleus */}
            <circle cx="50" cy="48" r="11" fill="#ede9fe" stroke="#6d28d9" strokeWidth="1.8" />
            <circle cx="50" cy="48" r="4" fill="#7c3aed" />
            {/* Chloroplasts */}
            <ellipse cx="25" cy="32" rx="7" ry="4" fill="#bbf7d0" stroke="#15803d" strokeWidth="1.4" />
            <ellipse cx="32" cy="70" rx="7" ry="4" fill="#bbf7d0" stroke="#15803d" strokeWidth="1.4" />

            {/* Interactive hotspots */}
            {hotspots.map((h) => {
              const selected = activeHotspot === h.id;
              const filled = !!mapping[h.id];
              return (
                <g key={h.id} onClick={() => setActiveHotspot(h.id)} style={{ cursor: 'pointer' }}>
                  <circle
                    cx={h.x}
                    cy={h.y}
                    r={selected ? 5.6 : 4.6}
                    fill={filled ? '#114499' : '#d97706'}
                    stroke="#ffffff"
                    strokeWidth="1.4"
                  />
                  <text x={h.x} y={h.y + 1.6} textAnchor="middle" fontSize="4.6" fontWeight="700" fill="#ffffff">
                    {h.labelNumber}
                  </text>
                </g>
              );
            })}
          </svg>
        </div>

        <div className="space-y-3 rounded-xl border border-slate-200 p-4">
          <h3 className="text-sm font-semibold text-slate-900">Gán nhãn từng vị trí (hỗ trợ bàn phím đầy đủ)</h3>
          {hotspots.map((h) => (
            <div
              key={h.id}
              className={`rounded-lg border p-3 transition-colors ${activeHotspot === h.id ? 'border-brand-300 bg-brand-50/40' : 'border-slate-200'}`}
            >
              <label className="block text-xs font-semibold text-slate-800">
                Vị trí số {h.labelNumber}
                <Select
                  aria-label={`Vị trí số ${h.labelNumber}`}
                  className="mt-1.5"
                  value={mapping[h.id] ?? ''}
                  onFocus={() => setActiveHotspot(h.id)}
                  onChange={(e) => setMapping((prev) => ({ ...prev, [h.id]: e.target.value }))}
                >
                  <option value="">— Chọn bào quan / cấu trúc —</option>
                  {labelBank.map((lbl) => (
                    <option key={lbl.id} value={lbl.id}>{lbl.name}</option>
                  ))}
                </Select>
              </label>
              {h.hint && <p className="mt-1.5 text-[11px] text-slate-500">Gợi ý: {h.hint}</p>}
            </div>
          ))}
          {error && <p role="alert" className="text-xs text-red-700">{error}</p>}
          <Button type="submit" loading={busy} className="w-full">Nộp bài & kiểm tra cấu trúc</Button>
        </div>
      </div>
    </form>
  );
}

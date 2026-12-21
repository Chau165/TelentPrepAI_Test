import React, { useState } from 'react';
import type { InteractiveRendererProps } from '../../../lib/interactiveTypes';
import { Button, FormField, Select } from '../../ui/primitives';

interface GeoRegion {
  id: string;
  name: string;
  avgTempC: number;
  annualRainfallMm: number;
  tempAmplitudeC: number;
  summary: string;
}

interface ClimateStation {
  regionId: string;
  station: string;
  janTempC: number;
  julTempC: number;
  annualRainMm: number;
}

interface MapConfig {
  mapId: string;
  tileLicense: string;
  regions: GeoRegion[];
  climateSeries: ClimateStation[];
  comparisonPrompt: string;
}

const REGION_COLORS: Record<string, string> = {
  north: '#0284c7',
  central: '#0d9488',
  south: '#d97706'
};

export default function MapRegionExplorerRenderer({ spec, busy, onSubmitPayload }: InteractiveRendererProps) {
  const cfg = spec.configuration as unknown as MapConfig;
  const regions = cfg.regions ?? [];
  const stations = cfg.climateSeries ?? [];

  const [selectedRegionId, setSelectedRegionId] = useState(regions[0]?.id ?? '');
  const [largestAmp, setLargestAmp] = useState('');
  const [highestRain, setHighestRain] = useState('');
  const [error, setError] = useState<string | null>(null);

  const selectedRegion = regions.find((r) => r.id === selectedRegionId) ?? regions[0];
  const maxRain = Math.max(1000, ...stations.map((s) => s.annualRainMm));

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    if (!largestAmp || !highestRain) {
      setError('Vui lòng chọn cả hai miền trả lời câu hỏi so sánh khí hậu.');
      return;
    }
    setError(null);
    onSubmitPayload({ largestAmplitudeRegionId: largestAmp, highestRainfallRegionId: highestRain });
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <div className="grid gap-4 lg:grid-cols-[.95fr_1.05fr]">
        <div className="rounded-xl border border-slate-200 bg-slate-50/60 p-4">
          <div className="flex items-center justify-between gap-2">
            <h3 className="text-sm font-semibold text-slate-900">Bản đồ vector các miền khí hậu</h3>
            <span className="text-[10px] text-slate-500">Giấy phép: {cfg.tileLicense}</span>
          </div>
          <svg viewBox="0 0 220 300" role="img" aria-label="Bản đồ vector 3 miền khí hậu Việt Nam" className="mx-auto mt-2 max-h-64 w-full rounded-lg bg-sky-50/50">
            {/* Stylized licensed CC0 vector regions of Vietnam */}
            <path
              d="M72 18 L134 24 L152 62 L126 95 L82 92 L60 58 Z"
              fill={selectedRegionId === 'north' ? '#0369a1' : '#7dd3fc'}
              stroke="#0c4a6e"
              strokeWidth="1.5"
              onClick={() => setSelectedRegionId('north')}
              style={{ cursor: 'pointer' }}
            />
            <text x="106" y="60" textAnchor="middle" fontSize="11" fontWeight="700" fill={selectedRegionId === 'north' ? '#fff' : '#0f172a'}>Miền Bắc</text>

            <path
              d="M84 96 L128 98 L156 156 L148 202 L118 200 L110 152 Z"
              fill={selectedRegionId === 'central' ? '#0f766e' : '#5eead4'}
              stroke="#134e4a"
              strokeWidth="1.5"
              onClick={() => setSelectedRegionId('central')}
              style={{ cursor: 'pointer' }}
            />
            <text x="130" y="152" textAnchor="middle" fontSize="11" fontWeight="700" fill={selectedRegionId === 'central' ? '#fff' : '#0f172a'}>Miền Trung</text>

            <path
              d="M114 205 L154 206 L146 258 L98 282 L80 248 L100 222 Z"
              fill={selectedRegionId === 'south' ? '#b45309' : '#fcd34d'}
              stroke="#78350f"
              strokeWidth="1.5"
              onClick={() => setSelectedRegionId('south')}
              style={{ cursor: 'pointer' }}
            />
            <text x="120" y="246" textAnchor="middle" fontSize="11" fontWeight="700" fill={selectedRegionId === 'south' ? '#fff' : '#0f172a'}>Miền Nam</text>
          </svg>

          <div className="mt-3 flex flex-wrap gap-2" role="group" aria-label="Chọn vùng bằng bàn phím">
            {regions.map((r) => (
              <button
                key={r.id}
                type="button"
                aria-label={`Xem vùng ${r.name}`}
                aria-pressed={selectedRegionId === r.id}
                onClick={() => setSelectedRegionId(r.id)}
                className={`rounded-md border px-2.5 py-1.5 text-xs font-semibold transition-colors ${selectedRegionId === r.id ? 'border-brand-600 bg-brand-600 text-white' : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-100'}`}
              >
                {r.name}
              </button>
            ))}
          </div>

          {selectedRegion && (
            <div data-testid="geo-region-summary" className="mt-3 rounded-lg border border-slate-200 bg-white p-3 text-xs">
              <p className="font-bold text-slate-900">{selectedRegion.name}</p>
              <p className="mt-1 text-slate-600">{selectedRegion.summary}</p>
              <p className="mt-1.5 font-medium text-slate-800">
                TB năm: {selectedRegion.avgTempC}°C · Biên độ nhiệt: {selectedRegion.tempAmplitudeC}°C · Mưa năm: {selectedRegion.annualRainfallMm} mm
              </p>
            </div>
          )}
        </div>

        <div className="space-y-4">
          <div className="rounded-xl border border-slate-200 p-4">
            <h3 className="text-sm font-semibold text-slate-900">Biểu đồ đối chiếu các trạm khí hậu</h3>
            <div className="mt-3 space-y-2.5">
              {stations.map((st) => {
                const rainPct = Math.round((st.annualRainMm / maxRain) * 100);
                const amp = (st.julTempC - st.janTempC).toFixed(1);
                return (
                  <div key={st.station} className="rounded-lg bg-slate-50 p-2.5 text-xs">
                    <div className="flex items-center justify-between font-semibold text-slate-800">
                      <span>{st.station}</span>
                      <span>T1: {st.janTempC}°C · T7: {st.julTempC}°C (ΔT = {amp}°C)</span>
                    </div>
                    <div className="mt-1.5 flex items-center gap-2">
                      <div className="h-2.5 flex-1 overflow-hidden rounded-full bg-slate-200">
                        <div
                          className="h-full rounded-full"
                          style={{ width: `${rainPct}%`, backgroundColor: REGION_COLORS[st.regionId] ?? '#114499' }}
                        />
                      </div>
                      <span className="w-20 text-right font-mono text-[11px] font-semibold text-slate-700">{st.annualRainMm} mm</span>
                    </div>
                  </div>
                );
              })}
            </div>
          </div>

          <div className="space-y-3 rounded-xl border border-slate-200 p-4">
            <p className="text-xs font-medium text-slate-700">{cfg.comparisonPrompt}</p>
            <FormField id="geo-amp" label="Biên độ nhiệt năm lớn nhất" required>
              <Select id="geo-amp" value={largestAmp} onChange={(e) => setLargestAmp(e.target.value)}>
                <option value="">— Chọn miền khí hậu —</option>
                {regions.map((r) => <option key={r.id} value={r.id}>{r.name}</option>)}
              </Select>
            </FormField>
            <FormField id="geo-rain" label="Lượng mưa trung bình năm cao nhất" required>
              <Select id="geo-rain" value={highestRain} onChange={(e) => setHighestRain(e.target.value)}>
                <option value="">— Chọn miền khí hậu —</option>
                {regions.map((r) => <option key={r.id} value={r.id}>{r.name}</option>)}
              </Select>
            </FormField>
            {error && <p role="alert" className="text-xs text-red-700">{error}</p>}
            <Button type="submit" loading={busy} className="w-full">Nộp bài & đối chiếu số liệu địa lý</Button>
          </div>
        </div>
      </div>
    </form>
  );
}

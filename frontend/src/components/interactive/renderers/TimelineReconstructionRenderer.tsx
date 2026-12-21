import React, { useMemo, useState } from 'react';
import { ArrowDown, ArrowUp } from 'lucide-react';
import type { InteractiveRendererProps } from '../../../lib/interactiveTypes';
import { Button } from '../../ui/primitives';

interface HistoryEvent {
  id: string;
  year: number;
  displayDate?: string;
  title: string;
  summary: string;
  citation: string;
}

interface TimelineConfig {
  eraTitle: string;
  events: HistoryEvent[];
  initialShuffledIds?: string[];
  causalPrompt: string;
  causalOptions: Array<{ id: string; label: string }>;
}

export default function TimelineReconstructionRenderer({ spec, busy, onSubmitPayload }: InteractiveRendererProps) {
  const cfg = spec.configuration as unknown as TimelineConfig;
  const eventsById = useMemo(() => new Map((cfg.events ?? []).map((e) => [e.id, e])), [cfg.events]);
  const [order, setOrder] = useState<string[]>(() => {
    if (cfg.initialShuffledIds?.length) return cfg.initialShuffledIds.slice();
    return (cfg.events ?? []).map((e) => e.id).reverse();
  });
  const [causalOptionId, setCausalOptionId] = useState('');
  const [error, setError] = useState<string | null>(null);

  const move = (index: number, delta: -1 | 1) => {
    const target = index + delta;
    if (target < 0 || target >= order.length) return;
    setOrder((prev) => {
      const next = prev.slice();
      [next[index], next[target]] = [next[target], next[index]];
      return next;
    });
  };

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    if (!causalOptionId) {
      setError('Vui lòng chọn một nhận định cho câu hỏi quan hệ nhân – quả lịch sử.');
      return;
    }
    setError(null);
    onSubmitPayload({ orderedEventIds: order, causalOptionId });
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <div className="rounded-xl border border-slate-200 p-4">
        <h3 className="text-sm font-semibold text-slate-900">1. Sắp xếp dòng thời gian: {cfg.eraTitle}</h3>
        <p className="mt-1 text-xs text-slate-500">Sắp xếp từ sự kiện diễn ra sớm nhất (trên cùng) đến muộn nhất (dưới cùng) bằng nút Lên / Xuống.</p>
        <ol className="mt-3 space-y-2">
          {order.map((id, idx) => {
            const ev = eventsById.get(id);
            if (!ev) return null;
            return (
              <li key={id} className="flex items-start justify-between gap-3 rounded-lg border border-slate-200 bg-slate-50/70 p-3">
                <div className="min-w-0 flex-1">
                  <div className="flex items-center gap-2">
                    <span className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-brand-700 text-xs font-bold text-white">
                      {idx + 1}
                    </span>
                    <p className="text-sm font-semibold text-slate-900">{ev.title}</p>
                  </div>
                  <p className="mt-1 text-xs leading-relaxed text-slate-700">{ev.summary}</p>
                  <p className="mt-1 text-[11px] text-slate-500">Nguồn trích dẫn: {ev.citation}</p>
                </div>
                <div className="flex shrink-0 flex-col gap-1">
                  <button
                    type="button"
                    aria-label={`Đưa lên sự kiện ${ev.title}`}
                    disabled={idx === 0}
                    onClick={() => move(idx, -1)}
                    className="inline-flex h-8 w-8 items-center justify-center rounded-md border border-slate-300 bg-white text-slate-700 hover:bg-slate-100 disabled:opacity-35"
                  >
                    <ArrowUp aria-hidden className="h-4 w-4" />
                  </button>
                  <button
                    type="button"
                    aria-label={`Đưa xuống sự kiện ${ev.title}`}
                    disabled={idx === order.length - 1}
                    onClick={() => move(idx, 1)}
                    className="inline-flex h-8 w-8 items-center justify-center rounded-md border border-slate-300 bg-white text-slate-700 hover:bg-slate-100 disabled:opacity-35"
                  >
                    <ArrowDown aria-hidden className="h-4 w-4" />
                  </button>
                </div>
              </li>
            );
          })}
        </ol>
      </div>

      <fieldset className="rounded-xl border border-slate-200 p-4">
        <legend className="px-1 text-sm font-semibold text-slate-900">2. Phân tích nhân – quả lịch sử</legend>
        <p className="mt-1 text-xs text-slate-700">{cfg.causalPrompt}</p>
        <div className="mt-3 space-y-2">
          {(cfg.causalOptions ?? []).map((opt) => (
            <label key={opt.id} className={`flex cursor-pointer items-start gap-2.5 rounded-lg border p-3 text-sm ${causalOptionId === opt.id ? 'border-brand-300 bg-brand-50/50' : 'border-slate-200 hover:bg-slate-50'}`}>
              <input
                type="radio"
                name="history-causal"
                value={opt.id}
                checked={causalOptionId === opt.id}
                onChange={() => { setCausalOptionId(opt.id); setError(null); }}
                className="mt-1"
              />
              <span className="text-slate-800">{opt.label}</span>
            </label>
          ))}
        </div>
      </fieldset>

      {error && <p role="alert" className="text-xs text-red-700">{error}</p>}
      <Button type="submit" loading={busy}>Nộp bài & đối chiếu niên đại</Button>
    </form>
  );
}

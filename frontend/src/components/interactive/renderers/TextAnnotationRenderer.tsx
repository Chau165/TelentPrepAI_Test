import React, { useState } from 'react';
import type { InteractiveRendererProps } from '../../../lib/interactiveTypes';
import { Button, FormField, InlineAlert, Select, Textarea } from '../../ui/primitives';

interface LiteratureConfig {
  passageTitle: string;
  author?: string;
  sourceCitation?: string;
  segments: Array<{ id: string; text: string }>;
  literaryDevices: Array<{ id: string; label: string }>;
  rubricCriteria: string[];
  allowOpenReflection?: boolean;
}

export default function TextAnnotationRenderer({ spec, busy, onSubmitPayload }: InteractiveRendererProps) {
  const cfg = spec.configuration as unknown as LiteratureConfig;
  const [selectedDevices, setSelectedDevices] = useState<Record<string, string>>({});
  const [reflection, setReflection] = useState('');
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    const annotations = Object.entries(selectedDevices)
      .filter(([, deviceId]) => !!deviceId)
      .map(([segmentId, deviceId]) => ({ segmentId, deviceId }));
    if (annotations.length === 0) {
      setError('Vui lòng chọn biện pháp tu từ cho ít nhất một câu/đoạn dẫn chứng trong ngữ liệu.');
      return;
    }
    setError(null);
    onSubmitPayload({ annotations, reflection: reflection.trim() });
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <article className="rounded-xl border border-amber-200/80 bg-amber-50/40 p-4">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h3 className="text-base font-bold text-slate-900">{cfg.passageTitle}</h3>
          {cfg.author && <span className="text-xs italic text-slate-600">{cfg.author}</span>}
        </div>
        {cfg.sourceCitation && <p className="mt-1 text-[11px] text-slate-500">Nguồn trích: {cfg.sourceCitation}</p>}

        <ol className="mt-3 space-y-2.5">
          {(cfg.segments ?? []).map((seg, idx) => (
            <li key={seg.id} className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-slate-200 bg-white p-3">
              <p className="min-w-0 flex-1 text-sm leading-relaxed text-slate-900">
                <span className="mr-2 inline-flex h-5 w-5 items-center justify-center rounded-full bg-slate-100 text-[11px] font-bold text-slate-700">
                  {idx + 1}
                </span>
                {seg.text}
              </p>
              <div className="w-full sm:w-56">
                <Select
                  aria-label={`Biện pháp cho đoạn ${idx + 1}`}
                  value={selectedDevices[seg.id] ?? ''}
                  onChange={(e) => setSelectedDevices((prev) => ({ ...prev, [seg.id]: e.target.value }))}
                >
                  <option value="">— Không gắn biện pháp —</option>
                  {(cfg.literaryDevices ?? []).map((dev) => (
                    <option key={dev.id} value={dev.id}>{dev.label}</option>
                  ))}
                </Select>
              </div>
            </li>
          ))}
        </ol>
      </article>

      {cfg.allowOpenReflection !== false && (
        <FormField
          id="lit-reflection"
          label="Nhận xét nghệ thuật (1–2 câu nêu tác dụng của biện pháp đã chọn)"
          hint="Phần nhận xét mở dùng để đối chiếu theo rubric sư phạm; hệ thống không chấm điểm tuyệt đối bằng một khẳng định AI duy nhất."
        >
          <Textarea
            id="lit-reflection"
            rows={3}
            value={reflection}
            onChange={(e) => setReflection(e.target.value)}
            placeholder="Ví dụ: Hình ảnh so sánh 'như hòn lửa' và nhân hóa 'sóng cài then' gợi nên vẻ đẹp kỳ vĩ, ấm áp của biển đêm…"
          />
        </FormField>
      )}

      {(cfg.rubricCriteria?.length ?? 0) > 0 && (
        <InlineAlert tone="info" title="Tiêu chí tự đối chiếu (Rubric Ngữ văn)">
          <ul className="list-disc space-y-1 pl-5">
            {cfg.rubricCriteria.map((criterion, idx) => <li key={idx}>{criterion}</li>)}
          </ul>
        </InlineAlert>
      )}

      {error && <p role="alert" className="text-xs text-red-700">{error}</p>}
      <Button type="submit" loading={busy}>Nộp bài & đối chiếu rubric</Button>
    </form>
  );
}

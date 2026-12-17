import React from 'react';
import { MathText } from '../MathText';

function isPrimitive(value: unknown): value is string | number | boolean | null {
  return value === null || ['string', 'number', 'boolean'].includes(typeof value);
}

function PrimitiveValue({ value }: { value: string | number | boolean | null }) {
  if (value === null) return <span className="text-slate-400">—</span>;
  if (typeof value === 'boolean') return <span className={value ? 'font-medium text-emerald-700' : 'font-medium text-red-700'}>{value ? 'Có' : 'Không'}</span>;
  if (typeof value === 'number') return <span className="font-mono text-slate-800">{value}</span>;
  return <MathText text={value} />;
}

export const StructuredValue: React.FC<{ value: unknown; depth?: number }> = ({ value, depth = 0 }) => {
  if (isPrimitive(value)) return <PrimitiveValue value={value} />;

  if (Array.isArray(value)) {
    if (value.length === 0) return <span className="text-slate-500">Không có mục nào</span>;
    if (value.every(isPrimitive)) {
      return (
        <ul className="list-disc space-y-1 pl-5">
          {value.map((item, index) => (
            <li key={index}><PrimitiveValue value={item} /></li>
          ))}
        </ul>
      );
    }
    return (
      <ol className="space-y-2">
        {value.map((item, index) => (
          <li key={index} className="rounded-lg border border-slate-200 bg-slate-50/70 p-3">
            <p className="mb-1.5 text-xs font-semibold text-slate-500">Mục {index + 1}</p>
            <StructuredValue value={item} depth={depth + 1} />
          </li>
        ))}
      </ol>
    );
  }

  if (typeof value === 'object') {
    const entries = Object.entries(value as Record<string, unknown>);
    if (entries.length === 0) return <span className="text-slate-500">Không có dữ liệu</span>;
    return (
      <dl className="grid gap-x-4 gap-y-2 sm:grid-cols-[minmax(8rem,auto)_1fr]">
        {entries.map(([key, child]) => (
          <React.Fragment key={key}>
            <dt className="break-words text-xs font-semibold uppercase tracking-wide text-slate-500">{key}</dt>
            <dd className="min-w-0 text-sm text-slate-800"><StructuredValue value={child} depth={depth + 1} /></dd>
          </React.Fragment>
        ))}
      </dl>
    );
  }

  return <span className="text-slate-600">{String(value)}</span>;
};

export const JsonValueView: React.FC<{ json: string | null | undefined; emptyLabel?: string; compact?: boolean }> = ({
  json, emptyLabel = 'Không có dữ liệu', compact = false
}) => {
  if (!json || !json.trim()) return <span className="text-sm text-slate-500">{emptyLabel}</span>;
  try {
    const parsed: unknown = JSON.parse(json);
    return (
      <div className={compact ? 'text-sm' : 'rounded-xl border border-slate-200 bg-slate-50/70 p-3'}>
        <StructuredValue value={parsed} />
      </div>
    );
  } catch {
    return (
      <div className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">
        <p className="font-medium">Dữ liệu JSON không hợp lệ.</p>
        <p className="mt-1 whitespace-pre-wrap break-words font-mono text-xs">{json}</p>
      </div>
    );
  }
};

export const MathPreview: React.FC<{ text: string; className?: string; emptyLabel?: string }> = ({
  text, className, emptyLabel = 'Chưa có nội dung.'
}) => {
  if (!text || !text.trim()) return <p className="text-sm text-slate-500">{emptyLabel}</p>;
  return (
    <div className={`whitespace-pre-wrap break-words text-sm leading-7 text-slate-800 ${className ?? ''}`}>
      <MathText text={text} />
    </div>
  );
};

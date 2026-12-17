import React from 'react';

/** Raw JSON is never shown in ordinary product flows; it is only available behind a deliberate disclosure. */
export const JsonDisclosure: React.FC<{ label?: string; value: unknown }> = ({
  label = 'Chi tiết kỹ thuật (dành cho chẩn đoán)',
  value
}) => (
  <details className="rounded-lg border border-slate-200 bg-slate-50/60 px-3 py-2 text-xs text-slate-600">
    <summary className="cursor-pointer rounded font-medium text-slate-600 hover:text-slate-900 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-500">
      {label}
    </summary>
    <pre className="mt-2 max-h-72 overflow-auto whitespace-pre-wrap break-words rounded-lg bg-white p-3 font-mono text-[11px] leading-relaxed text-slate-700">
      {JSON.stringify(value, null, 2)}
    </pre>
  </details>
);

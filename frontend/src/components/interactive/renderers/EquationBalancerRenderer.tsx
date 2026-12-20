import React, { useMemo, useState } from 'react';
import type { InteractiveRendererProps } from '../../../lib/interactiveTypes';
import { Button, StatusBadge } from '../../ui/primitives';

interface Species { formula: string; label: string }
interface ChemConfig {
  equationDisplay: string;
  reactants: Species[];
  products: Species[];
  maxCoefficient?: number;
}

function parseFormulaAtoms(formula: string): Record<string, number> {
  const stack: Array<Record<string, number>> = [{}];
  let i = 0;
  while (i < formula.length) {
    const ch = formula[i];
    if (ch === '(' || ch === '[') {
      stack.push({});
      i++;
    } else if (ch === ')' || ch === ']') {
      i++;
      let multStr = '';
      while (i < formula.length && /\d/.test(formula[i])) multStr += formula[i++];
      const mult = multStr ? Number(multStr) : 1;
      const group = stack.pop() ?? {};
      const parent = stack[stack.length - 1];
      for (const [el, count] of Object.entries(group)) {
        parent[el] = (parent[el] ?? 0) + count * mult;
      }
    } else if (/[A-Z]/.test(ch)) {
      let el = formula[i++];
      while (i < formula.length && /[a-z]/.test(formula[i])) el += formula[i++];
      let countStr = '';
      while (i < formula.length && /\d/.test(formula[i])) countStr += formula[i++];
      const count = countStr ? Number(countStr) : 1;
      const top = stack[stack.length - 1];
      top[el] = (top[el] ?? 0) + count;
    } else {
      i++;
    }
  }
  return stack[0] ?? {};
}

export default function EquationBalancerRenderer({ spec, busy, onSubmitPayload }: InteractiveRendererProps) {
  const cfg = spec.configuration as unknown as ChemConfig;
  const reactants = cfg.reactants ?? [];
  const products = cfg.products ?? [];
  const totalSpecies = reactants.length + products.length;
  const maxCoeff = cfg.maxCoefficient ?? 12;

  const [coeffs, setCoeffs] = useState<number[]>(() => Array(totalSpecies).fill(1));

  const updateCoeff = (index: number, next: number) => {
    const clamped = Math.max(1, Math.min(maxCoeff, Math.trunc(next || 1)));
    setCoeffs((prev) => prev.map((v, idx) => (idx === index ? clamped : v)));
  };

  const atomAudit = useMemo(() => {
    const left: Record<string, number> = {};
    const right: Record<string, number> = {};
    reactants.forEach((sp, i) => {
      const atoms = parseFormulaAtoms(sp.formula);
      for (const [el, count] of Object.entries(atoms)) left[el] = (left[el] ?? 0) + count * (coeffs[i] ?? 1);
    });
    products.forEach((sp, i) => {
      const atoms = parseFormulaAtoms(sp.formula);
      const c = coeffs[reactants.length + i] ?? 1;
      for (const [el, count] of Object.entries(atoms)) right[el] = (right[el] ?? 0) + count * c;
    });
    const elements = Array.from(new Set([...Object.keys(left), ...Object.keys(right)])).sort();
    const rows = elements.map((el) => ({ el, left: left[el] ?? 0, right: right[el] ?? 0, balanced: (left[el] ?? 0) === (right[el] ?? 0) }));
    return { rows, allBalanced: rows.length > 0 && rows.every((r) => r.balanced) };
  }, [reactants, products, coeffs]);

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    onSubmitPayload({ coefficients: coeffs });
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <div className="rounded-xl border border-slate-200 bg-slate-50/70 p-4">
        <p className="text-xs font-semibold uppercase tracking-wide text-slate-500">Phương trình phản ứng</p>
        <div className="mt-3 flex flex-wrap items-center gap-3">
          {reactants.map((sp, i) => (
            <React.Fragment key={`r-${sp.formula}-${i}`}>
              {i > 0 && <span className="text-lg font-bold text-slate-500">+</span>}
              <div className="flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-2.5 py-2">
                <input
                  aria-label={`Hệ số ${sp.formula}`}
                  type="number"
                  min={1}
                  max={maxCoeff}
                  step={1}
                  value={coeffs[i]}
                  onChange={(e) => updateCoeff(i, Number(e.target.value))}
                  className="w-14 rounded border border-slate-300 px-2 py-1 text-center font-mono text-sm font-bold text-brand-800"
                />
                <div>
                  <span className="block font-mono text-base font-bold text-slate-900">{sp.formula}</span>
                  <span className="block text-[11px] text-slate-500">{sp.label}</span>
                </div>
              </div>
            </React.Fragment>
          ))}
          <span className="px-1 text-xl font-bold text-brand-700" aria-label="tạo thành">→</span>
          {products.map((sp, i) => {
            const idx = reactants.length + i;
            return (
              <React.Fragment key={`p-${sp.formula}-${i}`}>
                {i > 0 && <span className="text-lg font-bold text-slate-500">+</span>}
                <div className="flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-2.5 py-2">
                  <input
                    aria-label={`Hệ số ${sp.formula}`}
                    type="number"
                    min={1}
                    max={maxCoeff}
                    step={1}
                    value={coeffs[idx]}
                    onChange={(e) => updateCoeff(idx, Number(e.target.value))}
                    className="w-14 rounded border border-slate-300 px-2 py-1 text-center font-mono text-sm font-bold text-brand-800"
                  />
                  <div>
                    <span className="block font-mono text-base font-bold text-slate-900">{sp.formula}</span>
                    <span className="block text-[11px] text-slate-500">{sp.label}</span>
                  </div>
                </div>
              </React.Fragment>
            );
          })}
        </div>
      </div>

      <div className="rounded-xl border border-slate-200 p-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 className="text-sm font-semibold text-slate-900">Bảng kiểm tra bảo toàn nguyên tử</h3>
          <span data-testid="chemistry-balance-status">
            <StatusBadge tone={atomAudit.allBalanced ? 'success' : 'warning'}>
              {atomAudit.allBalanced ? 'Số nguyên tử hai vế đã bảo toàn' : 'Chưa bảo toàn nguyên tử'}
            </StatusBadge>
          </span>
        </div>
        <table className="mt-3 w-full text-left text-xs">
          <thead>
            <tr className="border-b border-slate-200 text-slate-500">
              <th className="py-1.5">Nguyên tố</th>
              <th className="py-1.5">Vế trái (Chất tham gia)</th>
              <th className="py-1.5">Vế phải (Sản phẩm)</th>
              <th className="py-1.5">Trạng thái</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {atomAudit.rows.map((row) => (
              <tr key={row.el}>
                <td className="py-1.5 font-mono font-bold text-slate-900">{row.el}</td>
                <td className="py-1.5">{row.left}</td>
                <td className="py-1.5">{row.right}</td>
                <td className="py-1.5">
                  <span className={row.balanced ? 'font-semibold text-emerald-700' : 'font-semibold text-amber-700'}>
                    {row.balanced ? 'Bằng nhau' : 'Lệch'}
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <Button type="submit" loading={busy}>Nộp bài & kiểm tra hệ số tối giản</Button>
    </form>
  );
}

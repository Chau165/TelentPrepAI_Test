import React, { useMemo, useState } from 'react';
import { ArrowLeft, ArrowRight, X } from 'lucide-react';
import type { InteractiveRendererProps } from '../../../lib/interactiveTypes';
import { Button } from '../../ui/primitives';

interface TokenItem { id: string; text: string }

interface SentenceConfig {
  prompt: string;
  contextDialogue?: string;
  grammarFocus?: string;
  tokens: TokenItem[];
  distractorTokens?: TokenItem[];
}

export default function SentenceBuilderRenderer({ spec, busy, onSubmitPayload }: InteractiveRendererProps) {
  const cfg = spec.configuration as unknown as SentenceConfig;
  const allTokens = useMemo(() => {
    const combined = [...(cfg.tokens ?? []), ...(cfg.distractorTokens ?? [])];
    // Deterministic stable shuffle so word order is not trivially given away
    return combined.slice().sort((a, b) => a.text.localeCompare(b.text));
  }, [cfg.tokens, cfg.distractorTokens]);

  const tokenById = useMemo(() => new Map(allTokens.map((t) => [t.id, t])), [allTokens]);
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);

  const addToken = (id: string) => {
    if (!selectedIds.includes(id)) {
      setSelectedIds((prev) => [...prev, id]);
      setError(null);
    }
  };

  const removeToken = (id: string) => setSelectedIds((prev) => prev.filter((item) => item !== id));

  const moveToken = (index: number, delta: -1 | 1) => {
    const target = index + delta;
    if (target < 0 || target >= selectedIds.length) return;
    setSelectedIds((prev) => {
      const next = prev.slice();
      [next[index], next[target]] = [next[target], next[index]];
      return next;
    });
  };

  const assembledSentence = selectedIds.map((id) => tokenById.get(id)?.text ?? '').join(' ');

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    if (selectedIds.length === 0) {
      setError('Vui lòng chọn các thẻ từ để hoàn thiện câu trước khi nộp bài.');
      return;
    }
    setError(null);
    onSubmitPayload({ orderedTokenIds: selectedIds });
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <div className="rounded-lg border border-sky-200 bg-sky-50/60 p-3.5 text-sm text-sky-950">
        {cfg.contextDialogue && <p className="font-medium">{cfg.contextDialogue}</p>}
        <p className="mt-1 text-xs text-sky-900">{cfg.prompt}</p>
        {cfg.grammarFocus && <p className="mt-1 text-xs font-semibold text-brand-800">Trọng tâm ngữ pháp: {cfg.grammarFocus}</p>}
      </div>

      <div className="rounded-xl border border-slate-200 p-4">
        <p className="text-xs font-semibold uppercase tracking-wide text-slate-500">Câu bạn đang ghép</p>
        <p data-testid="sentence-preview" className="mt-1 min-h-7 text-base font-semibold text-slate-900">
          {assembledSentence || 'Chưa chọn từ nào…'}
        </p>

        {selectedIds.length > 0 && (
          <ul aria-label="Các từ đã chọn theo thứ tự" className="mt-3 flex flex-wrap gap-2">
            {selectedIds.map((id, idx) => {
              const token = tokenById.get(id);
              if (!token) return null;
              return (
                <li key={id} className="inline-flex items-center gap-1 rounded-lg border border-brand-300 bg-brand-50 px-2.5 py-1.5 text-sm font-medium text-brand-900">
                  <span>{token.text}</span>
                  <button type="button" aria-label={`Chuyển ${token.text} sang trái`} disabled={idx === 0} onClick={() => moveToken(idx, -1)} className="rounded p-0.5 hover:bg-brand-100 disabled:opacity-30">
                    <ArrowLeft aria-hidden className="h-3.5 w-3.5" />
                  </button>
                  <button type="button" aria-label={`Chuyển ${token.text} sang phải`} disabled={idx === selectedIds.length - 1} onClick={() => moveToken(idx, 1)} className="rounded p-0.5 hover:bg-brand-100 disabled:opacity-30">
                    <ArrowRight aria-hidden className="h-3.5 w-3.5" />
                  </button>
                  <button type="button" aria-label={`Bỏ từ ${token.text}`} onClick={() => removeToken(id)} className="rounded p-0.5 hover:bg-red-100 hover:text-red-700">
                    <X aria-hidden className="h-3.5 w-3.5" />
                  </button>
                </li>
              );
            })}
          </ul>
        )}
      </div>

      <div className="rounded-xl border border-slate-200 p-4">
        <p className="text-xs font-semibold uppercase tracking-wide text-slate-500">Ngân hàng thẻ từ (chọn bằng chuột hoặc phím Enter)</p>
        <div className="mt-2.5 flex flex-wrap gap-2">
          {allTokens.map((token) => {
            const used = selectedIds.includes(token.id);
            return (
              <button
                key={token.id}
                type="button"
                aria-label={`Thêm từ ${token.text}`}
                disabled={used}
                onClick={() => addToken(token.id)}
                className="min-h-9 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-800 hover:border-brand-400 hover:bg-brand-50 disabled:cursor-not-allowed disabled:opacity-40"
              >
                {token.text}
              </button>
            );
          })}
        </div>
      </div>

      {error && <p role="alert" className="text-xs text-red-700">{error}</p>}
      <Button type="submit" loading={busy}>Nộp bài & kiểm tra ngữ pháp</Button>
    </form>
  );
}

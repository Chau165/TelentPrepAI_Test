import React, { Suspense, useState } from 'react';
import { CheckCircle2, HelpCircle, RotateCcw, ShieldAlert, ShieldCheck, XCircle } from 'lucide-react';
import type { GradingResult, InteractiveRendererProps, PublicActivitySpec } from '../../lib/interactiveTypes';
import { Button, InlineAlert, StatusBadge } from '../ui/primitives';

// Static, reviewed, lazy-loaded ActivityRenderer Registry — NEVER evaluates AI-generated code or dynamic JSX.
const RENDERER_REGISTRY: Record<string, React.LazyExoticComponent<React.ComponentType<InteractiveRendererProps>>> = {
  quadratic_explorer: React.lazy(() => import('./renderers/QuadraticExplorerRenderer')),
  sentence_builder: React.lazy(() => import('./renderers/SentenceBuilderRenderer')),
  text_annotation: React.lazy(() => import('./renderers/TextAnnotationRenderer')),
  motion_explorer: React.lazy(() => import('./renderers/MotionExplorerRenderer')),
  equation_balancer: React.lazy(() => import('./renderers/EquationBalancerRenderer')),
  anatomy_labeler: React.lazy(() => import('./renderers/AnatomyLabelerRenderer')),
  timeline_reconstruction: React.lazy(() => import('./renderers/TimelineReconstructionRenderer')),
  map_region_explorer: React.lazy(() => import('./renderers/MapRegionExplorerRenderer'))
};

const SUPPORTED_SCHEMA_VERSION = '1.0';

export const SUBJECT_LABELS: Record<string, string> = {
  MATH: 'Toán học',
  ENGLISH: 'Tiếng Anh',
  LITERATURE: 'Ngữ văn',
  PHYSICS: 'Vật lý',
  CHEMISTRY: 'Hóa học',
  BIOLOGY: 'Sinh học',
  HISTORY: 'Lịch sử',
  GEOGRAPHY: 'Địa lý'
};

interface ActivityRendererRegistryProps {
  spec: PublicActivitySpec;
  mode: 'student' | 'academic-preview';
  onSubmit: (payload: Record<string, unknown>) => Promise<GradingResult>;
  initialResult?: GradingResult | null;
}

export const ActivityRendererRegistry: React.FC<ActivityRendererRegistryProps> = ({
  spec,
  mode,
  onSubmit,
  initialResult = null
}) => {
  const [busy, setBusy] = useState(false);
  const [showHints, setShowHints] = useState(false);
  const [result, setResult] = useState<GradingResult | null>(initialResult);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [attemptKey, setAttemptKey] = useState(0);

  if (spec.schemaVersion !== SUPPORTED_SCHEMA_VERSION) {
    return (
      <InlineAlert tone="danger" title="Phiên bản hợp đồng chưa được hỗ trợ">
        Phiên bản schema <strong>{spec.schemaVersion}</strong> chưa được hỗ trợ (hệ thống chỉ hỗ trợ v{SUPPORTED_SCHEMA_VERSION}).
      </InlineAlert>
    );
  }

  const Renderer = RENDERER_REGISTRY[spec.activityType];
  if (!Renderer) {
    return (
      <InlineAlert tone="danger" title="Loại hoạt động chưa được hỗ trợ">
        Loại hoạt động <strong>{spec.activityType}</strong> chưa nằm trong danh mục renderer tĩnh đã kiểm duyệt. Hệ thống không thực thi mã động.
      </InlineAlert>
    );
  }

  const handleSubmitPayload = async (payload: Record<string, unknown>) => {
    setBusy(true);
    setSubmitError(null);
    try {
      const graded = await onSubmit(payload);
      setResult(graded);
    } catch (cause) {
      setSubmitError(cause instanceof Error ? cause.message : 'Không thể chấm bài lúc này. Vui lòng thử lại.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <section
      aria-label={spec.accessibility?.ariaLabel || spec.instructions.title}
      className="space-y-4 rounded-xl border border-slate-200 bg-white p-5 shadow-sm"
    >
      <header className="flex flex-wrap items-start justify-between gap-3 border-b border-slate-100 pb-4">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            <StatusBadge tone="brand">{SUBJECT_LABELS[spec.subjectCode] ?? spec.subjectCode}</StatusBadge>
            <StatusBadge tone="neutral">Lớp {spec.grade}</StatusBadge>
            {mode === 'academic-preview' && (
              <StatusBadge tone="warning">
                <ShieldAlert aria-hidden className="mr-1 inline h-3 w-3" />
                Xem trước học thuật (Dry-Run · Không lưu điểm học sinh)
              </StatusBadge>
            )}
          </div>
          <h2 className="mt-2 text-lg font-bold text-slate-900">{spec.instructions.title}</h2>
          <p className="mt-1 text-sm text-slate-600">{spec.instructions.goal}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {spec.instructions.hints.length > 0 && (
            <Button
              type="button"
              size="sm"
              variant="secondary"
              aria-expanded={showHints}
              onClick={() => setShowHints((v) => !v)}
              leftIcon={<HelpCircle aria-hidden className="h-4 w-4" />}
            >
              {showHints ? 'Ẩn gợi ý' : 'Xem gợi ý'}
            </Button>
          )}
          <Button
            type="button"
            size="sm"
            variant="ghost"
            onClick={() => {
              setResult(null);
              setSubmitError(null);
              setAttemptKey((k) => k + 1);
            }}
            leftIcon={<RotateCcw aria-hidden className="h-4 w-4" />}
          >
            Làm lại
          </Button>
        </div>
      </header>

      <div className="rounded-lg bg-slate-50 px-4 py-3 text-xs text-slate-700">
        <p className="font-semibold text-slate-800">Hướng dẫn thao tác</p>
        <ol className="mt-1.5 list-decimal space-y-1 pl-5">
          {spec.instructions.steps.map((step, i) => <li key={i}>{step}</li>)}
        </ol>
        {spec.accessibility?.keyboardMode && (
          <p className="mt-2 text-[11px] text-slate-500">Hỗ trợ bàn phím: {spec.accessibility.keyboardMode}</p>
        )}
      </div>

      {showHints && spec.instructions.hints.length > 0 && (
        <InlineAlert tone="info" title="Gợi ý sư phạm">
          <ul className="list-disc space-y-1 pl-5">
            {spec.instructions.hints.map((hint, idx) => <li key={idx}>{hint}</li>)}
          </ul>
        </InlineAlert>
      )}

      <Suspense fallback={<p role="status" className="py-6 text-sm text-slate-500">Đang tải hoạt động tương tác…</p>}>
        <Renderer key={attemptKey} spec={spec} busy={busy} onSubmitPayload={(payload) => void handleSubmitPayload(payload)} />
      </Suspense>

      {submitError && <InlineAlert tone="danger" title="Không thể chấm bài">{submitError}</InlineAlert>}

      {result && (
        <div
          role="status"
          aria-live="polite"
          className={`rounded-xl border p-4 ${result.isPassed ? 'border-emerald-200 bg-emerald-50/70' : 'border-amber-200 bg-amber-50/70'}`}
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="flex items-center gap-2">
              {result.isPassed ? (
                <CheckCircle2 aria-hidden className="h-5 w-5 text-emerald-700" />
              ) : (
                <XCircle aria-hidden className="h-5 w-5 text-amber-700" />
              )}
              <p className="text-sm font-bold text-slate-900">
                {result.isPassed ? 'Hoàn thành đạt yêu cầu' : 'Chưa đạt — hãy xem phản hồi và thử lại'}
              </p>
            </div>
            <div className="flex items-center gap-2">
              <StatusBadge tone={result.isPassed ? 'success' : 'warning'}>
                {result.score} / {result.maxScore} điểm
              </StatusBadge>
              {result.gradingMode === 'RUBRIC_GUIDED' && (
                <StatusBadge tone="info">
                  <ShieldCheck aria-hidden className="mr-1 inline h-3 w-3" />
                  Hướng dẫn theo Rubric
                </StatusBadge>
              )}
            </div>
          </div>
          <p className="mt-2 text-sm text-slate-800">{result.summary}</p>
          {result.feedbackItems.length > 0 && (
            <ul className="mt-3 space-y-1.5 text-xs">
              {result.feedbackItems.map((item, idx) => (
                <li key={`${item.code}-${idx}`} className="flex items-start gap-2">
                  <span aria-hidden className={item.passed ? 'text-emerald-700 font-bold' : 'text-amber-700 font-bold'}>
                    {item.passed ? '✓' : '•'}
                  </span>
                  <span className="text-slate-700">{item.message}</span>
                </li>
              ))}
            </ul>
          )}
          {result.rubricGuidance.length > 0 && (
            <div className="mt-3 border-t border-slate-200/70 pt-2.5 text-xs text-slate-700">
              <p className="font-semibold text-slate-800">Tiêu chí đối chiếu (Rubric)</p>
              <ul className="mt-1 list-disc space-y-0.5 pl-5">
                {result.rubricGuidance.map((note, idx) => <li key={idx}>{note}</li>)}
              </ul>
            </div>
          )}
        </div>
      )}

      {spec.claimsAndCitations.length > 0 && (
        <footer className="border-t border-slate-100 pt-3 text-[11px] text-slate-500">
          <span className="font-semibold text-slate-600">Nguồn học liệu đối chiếu: </span>
          {spec.claimsAndCitations.map((c) => c.text).join(' · ')}
        </footer>
      )}
    </section>
  );
};

import React, { useMemo, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ArrowRight, CircleHelp, Clock3, ExternalLink, RefreshCw, WandSparkles } from 'lucide-react';
import { academicApi } from '../../lib/academicApi';
import type { GenerationJob, LessonDraft } from '../../lib/types';
import { formatDateTime, formatElapsed, isTerminalJob, jobStageLabel, jobStatusLabel, jobStatusTone, parseLessonContent, toUserMessage } from '../../lib/format';
import { useCurricula, useDeepReadiness, useJob, useJobLessonDrafts, useJobs, useReadiness, useSources } from '../../query/academicHooks';
import { queryKeys } from '../../query/keys';
import { Button, EmptyState, ErrorState, FormField, InlineAlert, LoadingState, PageHeader, SectionCard, Select, StatusBadge, Stepper, Textarea, TextInput } from '../../components/ui/primitives';
import { MathPreview } from '../../components/ui/StructuredValue';
import { JsonDisclosure } from '../../components/ui/JsonDisclosure';
import { Modal } from '../../components/ui/Modal';
import { useToast } from '../../components/ui/Toast';

const STEPS = [
  { id: 'target', title: 'Chương trình', description: 'Chọn đích DRAFT' },
  { id: 'sources', title: 'Nguồn học liệu', description: 'Chọn nguồn INDEXED' },
  { id: 'preflight', title: 'Kiểm tra sẵn sàng', description: 'DeepTutor và 9Router' },
  { id: 'generate', title: 'Tạo bản nháp', description: 'Theo dõi tác vụ lưu bền' },
  { id: 'review', title: 'Rà soát', description: 'Sửa nội dung, xuất bản có chủ đích' }
];

export const ACTIVE_JOB_KEY = 'tpai-academic-active-generation-job';
const ACTIVE_IDEMPOTENCY_KEY = 'tpai-academic-generation-idempotency';

export const AiStudioPage: React.FC = () => {
  const curricula = useCurricula();
  const sources = useSources();
  const jobs = useJobs();
  const readiness = useDeepReadiness();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const toast = useToast();
  const [curriculumId, setCurriculumId] = useState('');
  const [sourceIds, setSourceIds] = useState<string[]>([]);
  const [intent, setIntent] = useState('');
  const [language, setLanguage] = useState('vi');
  const [preflightRan, setPreflightRan] = useState(false);
  const [startError, setStartError] = useState<string | null>(null);
  const [runningJob, setRunningJob] = useState<GenerationJob | null>(null);
  const [restoreJob, setRestoreJob] = useState<GenerationJob | null>(null);

  const activeJobId = runningJob?.id ?? sessionStorage.getItem(ACTIVE_JOB_KEY);
  const jobQuery = useJob(activeJobId);
  const activeJob = jobQuery.data ?? runningJob;
  const selectedCurriculum = curricula.data?.find((item) => item.id === curriculumId);
  const indexedSources = useMemo(() => (sources.data ?? []).filter((source) => source.status === 'INDEXED' && !!source.learningMaterialId), [sources.data]);
  const blockedSources = useMemo(() => (sources.data ?? []).filter((source) => source.status !== 'INDEXED' || !source.learningMaterialId), [sources.data]);
  const incomplete = [curricula, sources, jobs].some((query) => query.isPending);
  const loadError = [curricula, sources, jobs].find((query) => query.isError);
  const currentStep = activeJob ? 4 : preflightRan ? 3 : sourceIds.length ? 2 : curriculumId ? 1 : 0;

  React.useEffect(() => {
    if (!activeJobId || jobs.isPending || !jobs.data) return;
    const found = jobs.data.find((job) => job.id === activeJobId);
    if (found) {
      setRunningJob(found);
      return;
    }
    if (!runningJob) sessionStorage.removeItem(ACTIVE_JOB_KEY);
  }, [activeJobId, jobs.data, jobs.isPending, runningJob]);

  React.useEffect(() => {
    const idempotencyKey = sessionStorage.getItem(ACTIVE_IDEMPOTENCY_KEY);
    if (!idempotencyKey || jobs.isPending || !jobs.data) return;
    const persisted = jobs.data.find((job) => job.idempotencyKey === idempotencyKey);
    if (!persisted) return;
    sessionStorage.setItem(ACTIVE_JOB_KEY, persisted.id);
    setRunningJob(persisted);
    navigate(`/academic/ai-studio/jobs/${persisted.id}`, { replace: true });
  }, [jobs.data, jobs.isPending, navigate]);

  React.useEffect(() => {
    if (activeJob && isTerminalJob(activeJob)) {
      setRunningJob(activeJob);
      if (activeJob.status === 'COMPLETED') {
        void queryClient.invalidateQueries({ queryKey: queryKeys.jobLessonDrafts(activeJob.id) });
        void queryClient.invalidateQueries({ queryKey: queryKeys.lessonDrafts(activeJob.curriculumVersionId) });
        void queryClient.invalidateQueries({ queryKey: queryKeys.curricula });
      }
    }
  }, [activeJob, queryClient]);

  const runPreflight = useMutation({
    mutationFn: async () => {
      const result = await academicApi.readiness(true);
      queryClient.setQueryData(queryKeys.readiness(true), result);
      return result;
    },
    onSuccess: (result) => {
      setPreflightRan(true);
      toast.notify(result.status === 'READY' ? 'Deep preflight hoàn tất: các probe được xác nhận sẵn sàng.' : 'Deep preflight hoàn tất; xem rõ các điều kiện đang bị chặn.', result.status === 'READY' ? 'success' : 'info');
    },
    onError: (error) => toast.notify(toUserMessage(error), 'error')
  });

  const start = useMutation({
    mutationFn: async () => {
      if (!selectedCurriculum || selectedCurriculum.status !== 'DRAFT') throw new Error('Chọn chương trình ở trạng thái DRAFT.');
      const selected = indexedSources.filter((source) => sourceIds.includes(source.id));
      if (!selected.length) throw new Error('Chọn ít nhất một nguồn đã liên kết và INDEXED.');
      const materialIds = selected.map((source) => source.learningMaterialId).filter((id): id is string => !!id);
      if (!materialIds.length) throw new Error('Không tìm thấy ID học liệu đã liên kết trong nguồn được chọn.');
      const idempotencyKey = `academic-ui-${crypto.randomUUID()}`;
      sessionStorage.setItem(ACTIVE_IDEMPOTENCY_KEY, idempotencyKey);
      const response = await academicApi.generateDraft(selectedCurriculum.id, {
        sourceMaterialIds: materialIds,
        userIntent: intent.trim() || undefined,
        language,
        idempotencyKey
      });
      return response;
    },
    onSuccess: async (job) => {
      sessionStorage.setItem(ACTIVE_JOB_KEY, job.id);
      sessionStorage.removeItem(ACTIVE_IDEMPOTENCY_KEY);
      setRunningJob(job);
      await queryClient.invalidateQueries({ queryKey: queryKeys.jobs });
      navigate(`/academic/ai-studio/jobs/${job.id}`);
    },
    onError: async (error) => {
      setStartError(toUserMessage(error));
      sessionStorage.removeItem(ACTIVE_IDEMPOTENCY_KEY);
      await queryClient.invalidateQueries({ queryKey: queryKeys.jobs });
    }
  });

  const handleRestore = (job: GenerationJob) => {
    sessionStorage.setItem(ACTIVE_JOB_KEY, job.id);
    setRunningJob(job);
    setRestoreJob(null);
    navigate(`/academic/ai-studio/jobs/${job.id}`);
  };

  const canStart = !!selectedCurriculum && selectedCurriculum.status === 'DRAFT' && sourceIds.some((id) => indexedSources.some((source) => source.id === id)) && preflightRan && readiness.data?.status === 'READY' && !start.isPending;

  return (
    <>
      <PageHeader title="AI Studio" description="Quy trình 5 bước: chọn chương trình DRAFT, chọn nguồn đã lập chỉ mục, kiểm tra kết nối, tạo tác vụ có thể phục hồi và biên tập nội dung DRAFT." />
      <Stepper steps={STEPS} currentIndex={currentStep} />
      <InlineAlert className="mt-4" tone="warning" title="AI chỉ tạo bản nháp; không có xuất bản tự động">Chỉ nguồn được xác nhận INDEXED mới được đưa vào yêu cầu. DeepTutor và 9Router được gọi qua backend; khóa và endpoint nội bộ không rời máy chủ.</InlineAlert>
      {incomplete ? <div className="mt-5"><LoadingState label="Đang tải chương trình, nguồn và tác vụ đã lưu…" rows={4} /></div> : loadError ? <div className="mt-5"><ErrorState message={toUserMessage(loadError.error)} onRetry={() => void Promise.all([curricula.refetch(), sources.refetch(), jobs.refetch()])} /></div> : <div className="mt-5 grid gap-5 xl:grid-cols-[1.1fr_.9fr]">
        <div className="space-y-5">
          <SectionCard title="1. Chọn chương trình đích" description="Chỉ chương trình DRAFT nhận được nội dung sinh mới.">
            <FormField id="ai-curriculum" label="Chương trình học" required><Select id="ai-curriculum" value={curriculumId} onChange={(event) => { setCurriculumId(event.target.value); setSourceIds([]); setPreflightRan(false); }}><option value="">Chọn chương trình DRAFT…</option>{curricula.data?.filter((item) => item.status === 'DRAFT').map((curriculum) => <option key={curriculum.id} value={curriculum.id}>{curriculum.code} · {curriculum.name} (v{curriculum.versionNo})</option>)}</Select></FormField>
            {!curricula.data?.some((item) => item.status === 'DRAFT') && <p className="mt-3 text-sm text-slate-600">Chưa có chương trình DRAFT. <Link to="/academic/curricula" className="font-semibold text-brand-700 hover:underline">Tạo chương trình</Link></p>}
            {selectedCurriculum && <div className="mt-3 rounded-lg bg-slate-50 p-3 text-xs text-slate-600">Đích: <strong>{selectedCurriculum.code}</strong> · v{selectedCurriculum.versionNo} · bản nháp chưa xuất bản.</div>}
          </SectionCard>

          <SectionCard title="2. Chọn tài liệu nguồn" description="Chỉ những tệp vừa liên kết với học liệu vừa được DeepTutor xác nhận INDEXED mới hợp lệ.">
            {!indexedSources.length ? <EmptyState title="Chưa có nguồn sẵn sàng" description="Tải tài liệu, liên kết với kỹ năng hoặc đơn vị chương trình, rồi lập chỉ mục trước khi tạo nội dung." action={<Link to="/academic/sources" className="button-link-primary">Mở kho nguồn</Link>} /> : <div className="space-y-2">{indexedSources.map((source) => <label key={source.id} className={`flex cursor-pointer items-start gap-3 rounded-lg border p-3 transition-colors ${sourceIds.includes(source.id) ? 'border-brand-300 bg-brand-50/50' : 'border-slate-200 hover:bg-slate-50'}`}><input type="checkbox" checked={sourceIds.includes(source.id)} onChange={(event) => { setSourceIds((current) => event.target.checked ? [...current, source.id] : current.filter((id) => id !== source.id)); setPreflightRan(false); }} className="mt-1 h-4 w-4 rounded border-slate-300 text-brand-700 focus:ring-brand-500" /><span className="min-w-0 flex-1"><span className="block break-words text-sm font-medium text-slate-900">{source.title || source.originalFileName}</span><span className="mt-1 block text-xs text-slate-500">{source.knowledgeBaseName} · {source.sizeBytes.toLocaleString('vi-VN')} byte</span><span className="mt-1 block font-mono text-[10px] text-slate-400">ID học liệu: {source.learningMaterialId}</span></span><StatusBadge tone="success">INDEXED</StatusBadge></label>)}</div>}
            {!!blockedSources.length && <details className="mt-4 rounded-lg border border-slate-200 px-3 py-2"><summary className="cursor-pointer text-xs font-semibold text-slate-600">Nguồn chưa đủ điều kiện ({blockedSources.length})</summary><ul className="mt-2 space-y-2">{blockedSources.map((source) => <li key={source.id} className="flex flex-wrap items-center justify-between gap-2 text-xs"><span className="min-w-0 truncate text-slate-600">{source.title || source.originalFileName}</span><StatusBadge tone={source.status === 'BLOCKED' || source.status === 'INDEX_FAILED' ? 'warning' : 'neutral'}>{source.status}</StatusBadge></li>)}</ul></details>}
          </SectionCard>

          <SectionCard title="3. Kiểm tra dịch vụ trước khi tạo" description="Deep preflight gọi các probe thật cho Knowledge, Books, embedding và 9Router; thao tác này không tự gửi nội dung tạo bài.">
            <div className="flex flex-wrap items-center gap-3"><Button variant="secondary" loading={runPreflight.isPending} onClick={() => { setPreflightRan(false); runPreflight.mutate(); }} leftIcon={<RefreshCw aria-hidden className="h-4 w-4" />}>Chạy deep preflight</Button>{preflightRan && readiness.data && <StatusBadge tone={readiness.data.status === 'READY' ? 'success' : 'warning'}>{readiness.data.status === 'READY' ? 'Đủ điều kiện' : readiness.data.status === 'CONNECTED' ? 'Kết nối một phần' : 'Bị chặn'}</StatusBadge>}</div>
            {readiness.data && <ReadinessSummary readiness={readiness.data} />}
            {readiness.isError && <div className="mt-3"><InlineAlert tone="danger" title="Không chạy được deep preflight">{toUserMessage(readiness.error)}</InlineAlert></div>}
            {preflightRan && readiness.data?.status !== 'READY' && <p className="mt-3 text-xs leading-relaxed text-amber-900">Hiện chưa thể khởi chạy tạo nội dung. Có thể tiếp tục quản lý nội dung thủ công, nhưng không thể bỏ qua kiểm tra thật.</p>}
          </SectionCard>

          <SectionCard title="4. Tạo nội dung nháp" description="Job ID được lưu phía backend và có thể theo dõi lại sau khi tải lại trang.">
            <div className="space-y-4"><FormField id="ai-intent" label="Yêu cầu biên soạn" hint="Mô tả mục tiêu, phạm vi, phong cách giải thích hoặc ví dụ mong muốn."><Textarea id="ai-intent" rows={4} value={intent} onChange={(event) => setIntent(event.target.value)} placeholder="Ví dụ: Soạn bài giảng từng bước, giải thích khái niệm và thêm ví dụ có lời giải…" /></FormField><FormField id="ai-language" label="Ngôn ngữ nội dung"><Select id="ai-language" value={language} onChange={(event) => setLanguage(event.target.value)}><option value="vi">Tiếng Việt</option><option value="en">English</option></Select></FormField><Button disabled={!canStart} loading={start.isPending} onClick={() => { setStartError(null); start.mutate(); }} leftIcon={<WandSparkles aria-hidden className="h-4 w-4" />}>Tạo bản nháp bằng AI</Button>{!preflightRan && <p className="text-xs text-slate-500">Chạy preflight ở bước 3 để mở thao tác này.</p>}{startError && <InlineAlert tone="danger" title="Tác vụ chưa khởi chạy">{startError}</InlineAlert>}</div>
          </SectionCard>
        </div>

        <div className="space-y-5">
          <SectionCard title="Tác vụ đã lưu" description="Khôi phục job đang chạy hoặc mở kết quả đã hoàn tất.">
            {!jobs.data?.length ? <EmptyState title="Chưa có tác vụ tạo bài" description="Tác vụ mới sẽ xuất hiện sau khi khởi chạy bằng API thật." /> : <div className="space-y-2">{jobs.data.slice(0, 8).map((job) => <JobRow key={job.id} job={job} onOpen={() => handleRestore(job)} />)}</div>}
          </SectionCard>
          <SectionCard title="5. Rà soát nội dung" description="Bản nháp sinh bởi AI cần được đọc, sửa và quyết định riêng trước khi xuất bản.">
            {activeJob ? <ActiveJobPanel job={activeJob} onOpen={() => navigate(`/academic/ai-studio/jobs/${activeJob.id}`)} /> : <EmptyState icon={<CircleHelp aria-hidden className="h-5 w-5" />} title="Chưa chọn tác vụ" description="Sau khi bắt đầu, trạng thái, nguồn và nội dung DRAFT sẽ được hiển thị ở đây." />}
          </SectionCard>
        </div>
      </div>}

      <Modal open={!!restoreJob} onClose={() => setRestoreJob(null)} title="Tiếp tục theo dõi tác vụ?" description="Trạng thái được đọc lại từ manifest đã lưu phía backend." footer={<><Button variant="secondary" onClick={() => setRestoreJob(null)}>Đóng</Button><Button onClick={() => restoreJob && handleRestore(restoreJob)}>Mở tác vụ</Button></>}>
        {restoreJob && <div className="space-y-2 text-sm text-slate-700"><p>Job <code className="font-mono text-xs">{restoreJob.id}</code></p><p>{jobStatusLabel(restoreJob)}</p><p>Khởi tạo lúc {formatDateTime(restoreJob.createdAt)}</p></div>}
      </Modal>
    </>
  );
};

const ReadinessSummary: React.FC<{ readiness: NonNullable<ReturnType<typeof useReadiness>['data']> }> = ({ readiness }) => {
  const checks = [
    { label: 'Phiên xác thực DeepTutor', ok: readiness.authValid },
    { label: 'Knowledge Base', ok: readiness.knowledgeReady },
    { label: 'Books', ok: readiness.booksReady },
    { label: 'Embedding', ok: readiness.embeddingReady === true },
    { label: '9Router / model', ok: readiness.llmReady === true }
  ];
  return <div className="mt-4 grid gap-2 sm:grid-cols-2">{checks.map((check) => <div key={check.label} className="flex items-center justify-between gap-2 rounded-lg border border-slate-200 px-3 py-2 text-xs"><span className="text-slate-700">{check.label}</span><StatusBadge tone={check.ok ? 'success' : 'warning'}>{readiness.status === 'READY' && check.ok ? 'Sẵn sàng' : check.ok ? 'Đã xác nhận' : 'Chưa xác nhận'}</StatusBadge></div>)}{!!readiness.blockedReasons?.length && <div className="sm:col-span-2"><InlineAlert tone="warning" title="Lý do chặn"><ul className="list-disc space-y-1 pl-5">{readiness.blockedReasons.map((reason, index) => <li key={index}>{reason}</li>)}</ul></InlineAlert></div>}<div className="sm:col-span-2"><JsonDisclosure label="Bằng chứng chi tiết từ preflight" value={{ status: readiness.status, probes: readiness.probes, nineRouter: readiness.nineRouter, blockedReasons: readiness.blockedReasons }} /></div></div>;
};

const JobRow: React.FC<{ job: GenerationJob; onOpen: () => void }> = ({ job, onOpen }) => (
  <button type="button" onClick={onOpen} className="flex w-full items-start justify-between gap-3 rounded-lg border border-slate-200 p-3 text-left transition-colors hover:bg-slate-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-500"><span className="min-w-0"><span className="block truncate text-sm font-semibold text-slate-900">{job.targetName || job.curriculumVersionId.slice(0, 8)} · {job.createdDraftUnits} bài nháp</span><span className="mt-1 block text-xs text-slate-500">{jobStatusLabel(job)} · {formatDateTime(job.updatedAt)}</span><span className="mt-1 block truncate font-mono text-[10px] text-slate-400">{job.id}</span></span><StatusBadge tone={jobStatusTone(job)}>{job.status}</StatusBadge></button>
);

const ActiveJobPanel: React.FC<{ job: GenerationJob; onOpen: () => void }> = ({ job, onOpen }) => (
  <div className="space-y-3">
    <div className="flex items-start justify-between gap-3"><div><p className="text-xs font-medium text-slate-500">Trạng thái tác vụ</p><p className="mt-1 text-sm font-semibold text-slate-900">{jobStatusLabel(job)}</p></div><StatusBadge tone={jobStatusTone(job)}>{job.status}</StatusBadge></div>
    <div className="rounded-lg bg-slate-50 p-3"><p className="text-xs font-medium text-slate-600">Giai đoạn</p><p className="mt-1 text-sm text-slate-800">{jobStageLabel(job.stage)}</p><p className="mt-2 text-xs text-slate-500">Cập nhật {formatDateTime(job.updatedAt)}</p></div>
    {!!job.lastError && <InlineAlert tone={job.status === 'BLOCKED' || job.status === 'FAILED' ? 'warning' : 'info'} title={job.status === 'BLOCKED' ? 'Điều kiện chưa sẵn sàng' : 'Thông tin tác vụ'}>{job.lastError}</InlineAlert>}
    {job.status === 'RUNNING' || job.status === 'QUEUED' ? <p className="flex items-center gap-2 text-xs text-sky-800"><Clock3 aria-hidden className="h-3.5 w-3.5" />Đang chạy {formatElapsed(job.createdAt)}. Tác vụ được thăm dò theo nhịp giới hạn.</p> : null}
    {job.status === 'COMPLETED' && <p className="text-xs leading-relaxed text-emerald-800">Đã lưu {job.createdDraftUnits} bài DRAFT. Nội dung chưa được phê duyệt hoặc xuất bản.</p>}
    <Button variant="secondary" size="sm" onClick={onOpen} leftIcon={<ArrowRight aria-hidden className="h-3.5 w-3.5" />}>Mở trang theo dõi</Button>
  </div>
);

export const GenerationJobPage: React.FC = () => {
  const { id = '' } = useParams();
  const job = useJob(id || null);
  const curricula = useCurricula();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const currentJobData = job.data;
  const isBlueprintJob = currentJobData?.targetKind === 'BLUEPRINT_FLOW' || !!currentJobData?.flowId || !!currentJobData?.isBlueprintManaged;
  const linkedCurriculumId = currentJobData?.linkedCurriculumVersionId ?? (isBlueprintJob ? null : currentJobData?.curriculumVersionId ?? null);
  const curriculum = linkedCurriculumId ? curricula.data?.find((item) => item.id === linkedCurriculumId) : undefined;
  const contentReadyQuery = currentJobData?.status === 'COMPLETED' || currentJobData?.status === 'PARTIAL';
  const lessonDrafts = useJobLessonDrafts(currentJobData?.id ?? null, contentReadyQuery);
  const [editingLesson, setEditingLesson] = useState<LessonDraft | null>(null);
  const [editTitle, setEditTitle] = useState('');
  const [editContent, setEditContent] = useState('');
  const [editError, setEditError] = useState<string | null>(null);
  const toast = useToast();

  React.useEffect(() => {
    if (job.data && !isTerminalJob(job.data)) sessionStorage.setItem(ACTIVE_JOB_KEY, job.data.id);
    if (job.data && isTerminalJob(job.data)) {
      if (sessionStorage.getItem(ACTIVE_JOB_KEY) === job.data.id) sessionStorage.removeItem(ACTIVE_JOB_KEY);
      sessionStorage.removeItem(ACTIVE_IDEMPOTENCY_KEY);
    }
  }, [job.data]);

  const patch = useMutation({
    mutationFn: () => {
      if (!editingLesson) throw new Error('Chưa chọn bài học.');
      if (isBlueprintJob) throw new Error('Bài học thuộc quy trình biên soạn học thuật; hãy chỉnh sửa trực tiếp trong hồ sơ biên soạn.');
      if (curriculum?.status !== 'DRAFT' || editingLesson.approvalStatus !== 'DRAFT') throw new Error('Chỉ có thể sửa bài học DRAFT trong chương trình DRAFT.');
      if (!editTitle.trim()) throw new Error('Nhập tiêu đề bài học.');
      let content: Record<string, unknown>;
      try { content = JSON.parse(editContent) as Record<string, unknown>; } catch { throw new Error('Nội dung phải là JSON hợp lệ.'); }
      if (!content || Array.isArray(content) || typeof content !== 'object' || typeof content.body !== 'string') throw new Error('Nội dung cần là đối tượng có trường body dạng văn bản.');
      return academicApi.patchLesson(editingLesson.lessonId, { title: editTitle.trim(), contentJson: JSON.stringify({ ...content, title: editTitle.trim() }) });
    },
    onSuccess: async () => {
      if (job.data) {
        await queryClient.invalidateQueries({ queryKey: queryKeys.jobLessonDrafts(job.data.id) });
        if (linkedCurriculumId) await queryClient.invalidateQueries({ queryKey: queryKeys.lessonDrafts(linkedCurriculumId) });
      }
      toast.notify('Đã lưu thay đổi bài học DRAFT.');
      setEditingLesson(null);
    },
    onError: (error) => setEditError(toUserMessage(error))
  });

  if (job.isPending) return <LoadingState label="Đang khôi phục tác vụ…" />;
  if (job.isError) return <><PageHeader title="Tác vụ tạo nội dung" breadcrumbs={[{ label: 'AI Studio', to: '/academic/ai-studio' }, { label: 'Theo dõi tác vụ' }]} /><ErrorState message={toUserMessage(job.error)} onRetry={() => void job.refetch()} /></>;
  if (!job.data) return <EmptyState title="Không tìm thấy tác vụ" description="Tác vụ có thể chưa được lưu hoặc không còn trong vùng staging." action={<Button variant="secondary" onClick={() => navigate('/academic/ai-studio')}>Về AI Studio</Button>} />;

  const currentJob = job.data;
  const jobIsActive = ['QUEUED', 'RUNNING'].includes(currentJob.status);
  const contentReady = currentJob.status === 'COMPLETED' || currentJob.status === 'PARTIAL';
  const targetLabel = currentJob.targetName ?? curriculum?.name ?? currentJob.curriculumVersionId;
  const blueprintStatusText = currentJob.flowPublished ? 'Đã xuất bản' : currentJob.flowApproved ? 'Đã duyệt' : 'Chờ duyệt';
  const blueprintFlowLink = currentJob.flowId ? `/academic?flowId=${encodeURIComponent(currentJob.flowId)}` : null;

  return (
    <>
      <PageHeader breadcrumbs={[{ label: 'AI Studio', to: '/academic/ai-studio' }, { label: 'Theo dõi tác vụ' }]} title="Theo dõi tác vụ tạo bài" description={`${targetLabel} · Job ${currentJob.id}`} primaryAction={<Button variant="secondary" onClick={() => { void job.refetch(); if (contentReady) void lessonDrafts.refetch(); }} loading={job.isFetching || lessonDrafts.isFetching} leftIcon={<RefreshCw aria-hidden className="h-4 w-4" />}>Làm mới</Button>} />
      <div className="grid gap-5 xl:grid-cols-[.8fr_1.2fr]">
        <div className="space-y-5">
          <SectionCard title="Tiến độ thật từ backend" description="Không có nút hủy giả. Trạng thái được đọc từ manifest bền vững.">
            <div className="flex items-center justify-between gap-3"><div><p className="text-xs text-slate-500">Trạng thái</p><p className="mt-1 text-base font-bold text-slate-900">{jobStatusLabel(currentJob)}</p></div><StatusBadge tone={jobStatusTone(currentJob)}>{currentJob.status}</StatusBadge></div>
            <div className="mt-4 grid gap-3 sm:grid-cols-2"><Info label="Giai đoạn" value={jobStageLabel(currentJob.stage)} /><Info label="Bắt đầu" value={formatDateTime(currentJob.createdAt)} /><Info label="Cập nhật gần nhất" value={formatDateTime(currentJob.updatedAt)} /><Info label="Thời gian đã chạy" value={formatElapsed(currentJob.createdAt)} /><Info label="Số trang nguồn" value={String(currentJob.pageCount)} /><Info label="Bài nháp đã lưu" value={String(currentJob.createdDraftUnits)} /><Info label="DeepTutor book" value={currentJob.externalBookId ?? 'Chưa có'} /><Info label="Knowledge Base" value={currentJob.knowledgeBaseName ?? 'Chưa có'} /></div>
            {jobIsActive && <p className="mt-4 flex items-center gap-2 rounded-lg bg-sky-50 p-3 text-xs leading-relaxed text-sky-900"><RefreshCw aria-hidden className="h-3.5 w-3.5 animate-spin" />Trang tự thăm dò tăng dần từ 2 đến 10 giây. Có thể đóng hoặc tải lại; backend giữ trạng thái job.</p>}
            {currentJob.lastError && <div className="mt-4"><InlineAlert tone={currentJob.status === 'FAILED' || currentJob.status === 'BLOCKED' ? 'warning' : 'info'} title={currentJob.status === 'BLOCKED' ? 'Tác vụ bị chặn' : currentJob.status === 'FAILED' ? 'Tác vụ thất bại' : 'Ghi chú'}>{currentJob.lastError}</InlineAlert></div>}
            {contentReady && <div className="mt-4"><InlineAlert tone="success" title="Bản nháp đã được lưu">{isBlueprintJob ? `Đã tạo ${currentJob.createdDraftUnits} bài học DRAFT trong hồ sơ biên soạn. Xem trước bên phải hoặc mở hồ sơ biên soạn để chỉnh sửa và phê duyệt.` : `Đã tạo ${currentJob.createdDraftUnits} bài học DRAFT. Mở từng bài để biên tập; xuất bản chương trình là thao tác riêng.`}</InlineAlert><div className="mt-3 flex flex-wrap gap-4">{blueprintFlowLink && <Link to={blueprintFlowLink} className="inline-flex items-center gap-1 text-sm font-semibold text-brand-700 hover:underline">Mở hồ sơ biên soạn <ExternalLink aria-hidden className="h-3.5 w-3.5" /></Link>}{linkedCurriculumId && <Link to={`/academic/curricula/${linkedCurriculumId}`} className="inline-flex items-center gap-1 text-sm font-semibold text-brand-700 hover:underline">Mở chương trình <ExternalLink aria-hidden className="h-3.5 w-3.5" /></Link>}</div></div>}
            <div className="mt-4"><JsonDisclosure label="Thông tin kỹ thuật tác vụ" value={currentJob} /></div>
          </SectionCard>
          <SectionCard title="Tóm tắt nguồn và đích">
            <dl className="grid gap-3"><Info label={isBlueprintJob ? 'Hồ sơ biên soạn' : 'Chương trình đích'} value={isBlueprintJob ? `${targetLabel} (${blueprintStatusText})` : curriculum ? `${curriculum.code} · ${curriculum.name} (${curriculum.status})` : currentJob.curriculumVersionId} /><Info label="Idempotency key" value={currentJob.idempotencyKey ?? '—'} /></dl>
          </SectionCard>
        </div>
        <SectionCard title="Rà soát nội dung DRAFT" description={isBlueprintJob ? 'Xem trước các bài học DeepTutor đã tạo trong hồ sơ biên soạn. Để chỉnh sửa, rà soát trích dẫn hoặc phê duyệt vào chương trình, hãy mở hồ sơ biên soạn.' : 'Nội dung được đưa vào chương trình sau khi backend xác nhận. Trạng thái từng bài học được hiển thị nguyên trạng.'}>
          {!contentReady && <EmptyState icon={<Clock3 aria-hidden className="h-5 w-5" />} title={jobIsActive ? 'Đang chờ nội dung được lưu' : 'Không có nội dung nháp để rà soát'} description={jobIsActive ? 'Tác vụ đang chạy; nội dung sẽ tải lại khi trạng thái thay đổi.' : 'Kiểm tra thông báo trạng thái hoặc thử lại sau khi nguồn và dịch vụ sẵn sàng.'} />}
          {contentReady && (lessonDrafts.isPending ? <LoadingState label="Đang tải bài học DRAFT…" rows={3} /> : lessonDrafts.isError ? <ErrorState message={toUserMessage(lessonDrafts.error)} onRetry={() => void lessonDrafts.refetch()} /> : !lessonDrafts.data?.length ? <EmptyState title="Không tìm thấy bài học trong chương trình" description="Tác vụ không tạo nội dung bài học có thể chỉnh sửa." /> : <div className="space-y-3">{lessonDrafts.data.map((lesson) => <JobLessonCard key={lesson.lessonId} lesson={lesson} editable={!isBlueprintJob && curriculum?.status === 'DRAFT'} blueprintFlowLink={blueprintFlowLink} onEdit={() => { const parsed = parseLessonContent(lesson.contentJson); setEditingLesson(lesson); setEditTitle(lesson.lessonTitle); setEditContent(JSON.stringify(parsed.data ?? { title: lesson.lessonTitle, body: parsed.body, citations: [] }, null, 2)); setEditError(parsed.error); }} />)}</div>)}
        </SectionCard>
      </div>
      <Modal open={!!editingLesson} onClose={() => setEditingLesson(null)} title="Biên tập bài học DRAFT" description="Sửa bài học DRAFT trong chương trình DRAFT. Không có nút duyệt hoặc xuất bản bài học." size="xl" footer={<><Button variant="secondary" onClick={() => setEditingLesson(null)}>Hủy</Button><Button loading={patch.isPending} onClick={() => patch.mutate()}>Lưu bản nháp</Button></>}>
        <div className="space-y-4"><FormField id="job-lesson-title" label="Tiêu đề" required><TextInput id="job-lesson-title" value={editTitle} onChange={(event) => setEditTitle(event.target.value)} /></FormField><FormField id="job-lesson-content" label="Nội dung JSON có trường body" required><Textarea id="job-lesson-content" rows={14} className="font-mono text-xs" value={editContent} onChange={(event) => setEditContent(event.target.value)} /></FormField>{editError && <p role="alert" className="text-sm text-red-700">{editError}</p>}</div>
      </Modal>
    </>
  );
};

const Info: React.FC<{ label: string; value: string }> = ({ label, value }) => <div className="min-w-0 rounded-lg border border-slate-100 bg-slate-50/70 px-3 py-2"><dt className="text-[10px] font-semibold uppercase tracking-wide text-slate-500">{label}</dt><dd className="mt-1 break-words text-xs text-slate-800">{value}</dd></div>;

const JobLessonCard: React.FC<{ lesson: LessonDraft; editable: boolean; blueprintFlowLink: string | null; onEdit: () => void }> = ({ lesson, editable, blueprintFlowLink, onEdit }) => {
  const [expanded, setExpanded] = useState(false);
  const parsed = parseLessonContent(lesson.contentJson);
  return <article className="rounded-xl border border-slate-200 p-4"><div className="flex flex-wrap items-start justify-between gap-3"><div className="min-w-0"><p className="text-xs text-slate-500">{lesson.unitTitle}</p><h3 className="mt-1 text-sm font-semibold text-slate-900">{lesson.lessonTitle}</h3></div><div className="flex items-center gap-2"><StatusBadge tone={lesson.approvalStatus === 'DRAFT' ? 'warning' : 'neutral'}>{lesson.approvalStatus}</StatusBadge>{parsed.data?.body && <Button size="sm" variant="ghost" onClick={() => setExpanded((current) => !current)}>{expanded ? 'Thu gọn' : 'Xem đầy đủ'}</Button>}{editable && lesson.approvalStatus === 'DRAFT' && <Button size="sm" variant="secondary" onClick={onEdit}>Biên tập</Button>}{!editable && blueprintFlowLink && <Link to={blueprintFlowLink} className="inline-flex items-center gap-1 rounded-lg border border-slate-200 px-2.5 py-1.5 text-xs font-semibold text-brand-700 hover:bg-slate-50">Biên tập trong hồ sơ <ExternalLink aria-hidden className="h-3 w-3" /></Link>}</div></div>{parsed.data?.body ? <div className={`mt-3 overflow-auto rounded-lg bg-slate-50 p-3 ${expanded ? 'max-h-[40rem]' : 'max-h-56'}`}><MathPreview text={parsed.data.body} /></div> : <p className="mt-3 text-sm text-slate-500">{parsed.error ?? 'Chưa có phần body hiển thị.'}</p>}{parsed.data?.citations?.length ? <div className="mt-3 rounded-lg border border-slate-100 p-3"><p className="text-xs font-semibold text-slate-700">Trích dẫn</p><ul className="mt-1 list-disc space-y-1 pl-5 text-xs text-slate-600">{parsed.data.citations.map((citation, index) => <li key={index}>{citation.value} · {citation.status === 'VERIFIED_SOURCE_MATCH' ? 'khớp nguồn' : 'chưa xác minh'}</li>)}</ul></div> : null}<div className="mt-3"><JsonDisclosure label="Nguồn gốc và provenance" value={parsed.data?.provenance ?? parsed.data ?? lesson.contentJson} /></div></article>;
};

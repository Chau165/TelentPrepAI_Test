import { useEffect, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { academicApi, request } from '../../lib/academicApi';
import { toUserMessage } from '../../lib/format';
import { Button } from '../../components/ui/primitives';
import { LessonPreview, ReviewPanel, type LessonReview } from '../../components/LessonPreview';
import { Setup } from './Setup';
import './blueprint.css';

const steps = ['Cấu hình', 'Tài liệu', 'Bản thiết kế AI', 'Rà soát bài học', 'Duyệt và xuất bản'];
const fields = {
  domain: 'Mạch kiến thức',
  topic: 'Chủ đề',
  skill: 'Kỹ năng',
  objective: 'Mục tiêu',
  chapter: 'Chương',
  title: 'Tên bài',
  body: 'Nội dung bài học'
};
type Field = keyof typeof fields;
type Lesson = Record<Field, string> & LessonReview & {
  id: string;
  locked: boolean;
  requires: string[];
  sourceId: string;
  file: string;
  page: string;
  citation: string;
  citationReviews?: CitationReview[];
  citationReviewRequired?: boolean;
  generationJobId?: string;
  kb?: string;
  skillProposals?: { name: string; objectives: string[] }[];
  skillPrerequisiteProposals?: SkillPrerequisiteProposal[];
  taxonomyStatus?: string;
  coverage?: CoverageItem[];
  claimEvidence?: ClaimEvidence[];
  originalTaxonomy?: { skillRelations?: { sourceSkill: string; targetSkill: string; relationType: string; evidence: string }[] };
  blocks?: { id: string; text?: string; editedText?: string | null; editedFigureContent?: string | null; payload?: Record<string, unknown> }[];
};
type CoverageItem = {
  pdfPage: number | null;
  label: string;
  excerpt: string;
  state: string;
  blocks: string[];
  textMatch?: string;
  sourceAlignment?: string;
  instructionalCoverage?: string;
  academicCorrectness?: string;
  reviewedBy?: string | null;
  reviewedAt?: string | null;
  reviewNote?: string | null;
};
type SkillPrerequisiteProposal = {
  skillName: string;
  prerequisiteLessonId: string;
  prerequisiteSkillName: string;
  evidence: string;
  status: string;
  relationType?: string;
  reviewedBy?: string | null;
  reviewedAt?: string | null;
  note?: string | null;
};
type CitationReview = {
  text: string;
  status: string;
  evidence: string | null;
  reviewedBy: string | null;
  reviewedAt: string | null;
  note: string | null;
};
type ClaimEvidence = {
  blockId: string;
  claimText: string;
  machineResult: string;
  reviewerDecision: string;
  sourceId: string;
  sourceReference: string | null;
  sourcePage: string | null;
  sourceExcerpt: string | null;
  reviewedBy: string | null;
  reviewedAt: string | null;
  note: string | null;
  origin?: string;
  verificationStatus?: string;
  providerName?: string;
  modelName?: string;
  providerVersion?: string;
  confidence?: number | null;
  evidencePointers?: { kind: string; reference: string; pdfPage?: number | null; blockId?: string | null }[];
  reviewHistory?: { reviewedAt: string; reviewer?: string | null; decision: string; note?: string | null; origin: string; verificationStatus: string }[];
};
type Summary = {
  id: string;
  school: string;
  exam: string;
  revision: number;
  approvedAt: string | null;
  publishedAt: string | null;
};
type Flow = Summary & {
  subject: string;
  grade: number;
  academicYear: number;
  sourceReference: string;
  schoolProvince?: string | null;
  scopeType?: string;
  provinceCode?: string | null;
  targetSchoolName?: string | null;
  blueprintSourceType?: string;
  blueprintSourceDecision?: string;
  blueprintSourceEvidence?: string | null;
  blueprintSourceReviewedBy?: string | null;
  blueprintSourceReviewedAt?: string | null;
  blueprintSourceReviewNote?: string | null;
  history: { note: string; lessons: Lesson[] }[];
};
const base = '/api/academic/flow/';
const skillsFor = (lesson: Lesson) => lesson.skillProposals?.length
  ? lesson.skillProposals
  : [{ name: lesson.skill, objectives: String(lesson.objective ?? '').split('\n').filter(Boolean) }];
const post = (path: string, body: object) =>
  request<{ id: string }>(base + path, { method: 'POST', body: JSON.stringify(body) });
const states: Record<string, string> = {
  INDEXED: 'Sẵn sàng',
  INDEXING: 'Đang lập chỉ mục',
  STAGED: 'Đã tải lên',
  INDEX_FAILED: 'Lập chỉ mục thất bại',
  BLOCKED: 'Dịch vụ bị chặn',
  FAILED: 'Lỗi'
};
const status = (s: Summary) =>
  s.publishedAt ? 'Đã xuất bản' : s.approvedAt ? 'Đã duyệt' : s.revision ? 'Chờ duyệt' : 'Nháp';
const citationStatus = (value: string) => ({
  VERIFIED: 'Đã xác minh bởi Quản lý học thuật',
  ACCEPTED_UNRESOLVED: 'Đã chấp nhận chưa xác minh',
  UNVERIFIED: 'Chưa xác minh'
}[value] ?? 'Chưa xác minh');
const citationsFor = (lesson: Lesson): CitationReview[] => lesson.citationReviews?.length
  ? lesson.citationReviews
  : (lesson.citation ?? '').split('•').map((text) => text.trim()).filter(Boolean)
      .map((text) => ({ text, status: 'UNVERIFIED', evidence: null, reviewedBy: null, reviewedAt: null, note: null }));
const claimsFor = (lesson: Lesson): ClaimEvidence[] => {
  if (lesson.claimEvidence?.length) return lesson.claimEvidence;
  const blockClaims = lesson.blocks?.filter((block) => (block.editedText ?? block.text)?.trim()).map((block) => ({
      blockId: block.id,
      claimText: (block.editedText ?? block.text ?? '').trim(),
      machineResult: 'NOT_RUN', reviewerDecision: 'UNREVIEWED', sourceId: lesson.sourceId,
      sourceReference: null, sourcePage: null, sourceExcerpt: null, reviewedBy: null, reviewedAt: null, note: null
    })) ?? [];
  return blockClaims.length ? blockClaims : [{
      blockId: '$lesson', claimText: lesson.body, machineResult: 'NOT_RUN', reviewerDecision: 'UNREVIEWED', sourceId: lesson.sourceId,
      sourceReference: null, sourcePage: null, sourceExcerpt: null, reviewedBy: null, reviewedAt: null, note: null
    }];
};

type RuleSourceDraft = { sourceType: string; decision: string; evidence: string; note: string };
type CitationDraft = { decision: string; evidence: string; note: string };
type ClaimDraft = { decision: string; humanException?: boolean; sourceReference: string; sourcePage: string; sourceExcerpt: string; note: string };
type GenerationRun = { startedAt: number; knowledgeBaseName?: string };
type UploadProgress = { current: number; total: number; fileName: string; phase: 'staging' | 'indexing' };
type GenerationJobSummary = Awaited<ReturnType<typeof academicApi.listJobs>>[number];

const generationMilestones = [
  { key: 'QUEUED', label: 'Khởi tạo' },
  { key: 'BOOK_CREATED', label: 'Tạo sách AI' },
  { key: 'PROPOSAL_CONFIRMED', label: 'Đề cương' },
  { key: 'SPINE_CONFIRMED', label: 'Khung chương' },
  { key: 'COMPILING_PAGES', label: 'Soạn bài học' }
] as const;

const formatElapsed = (seconds: number) => {
  const mins = Math.floor(seconds / 60);
  const secs = seconds % 60;
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`;
};

const generationProgressFor = (job?: GenerationJobSummary) => {
  switch (job?.stage) {
    case 'BOOK_CREATED':
      return { stepIndex: 1, percent: 25, detail: 'Bước 2/5: Đã tạo khung sách AI, đang xác nhận đề cương…' };
    case 'PROPOSAL_CONFIRMED':
      return { stepIndex: 2, percent: 42, detail: 'Bước 3/5: Đã xác nhận đề cương, đang dựng cấu trúc chương…' };
    case 'SPINE_CONFIRMED':
      return { stepIndex: 3, percent: 56, detail: 'Bước 4/5: Đã dựng cấu trúc chương, đang chuẩn bị danh sách trang…' };
    case 'COMPILING_PAGES': {
      const total = job.pageCount > 0 ? job.pageCount : 0;
      const done = total > 0 ? Math.min(job.createdDraftUnits, total) : job.createdDraftUnits;
      const percent = total > 0 ? Math.min(95, 58 + Math.round((done / total) * 37)) : 65;
      const detail = total > 0
        ? `Bước 5/5: Đang soạn chi tiết bài học (${done}/${total} trang)…`
        : 'Bước 5/5: Đang soạn chi tiết từng trang bài học…';
      return { stepIndex: 4, percent, detail };
    }
    case 'CONTENT_RETRIEVED':
    case 'PERSISTED':
    case 'COMPLETED':
      return { stepIndex: 5, percent: 100, detail: 'Đã soạn xong toàn bộ bài học, đang lưu phiên bản vào hồ sơ…' };
    default:
      return { stepIndex: 0, percent: 10, detail: 'Bước 1/5: Đang khởi tạo tác vụ và gửi tài liệu sang DeepTutor…' };
  }
};

export function BlueprintPage() {
  const cache = useQueryClient();
  const initialFlowId = useRef(
    typeof window !== 'undefined' ? (new URLSearchParams(window.location.search).get('flowId') ?? '') : ''
  );
  const initialStepApplied = useRef(!initialFlowId.current);
  const [id, setId] = useState(() => initialFlowId.current);
  const [step, setStep] = useState(0);
  function go(n: number) {
    setStep(n);
    document.querySelector('.bp')?.scrollIntoView?.({ block: 'start' });
  }
  const [busy, setBusy] = useState('');
  const [generationRun, setGenerationRun] = useState<GenerationRun | null>(null);
  const [uploadProgress, setUploadProgress] = useState<UploadProgress | null>(null);
  const [elapsedSec, setElapsedSec] = useState(0);
  const [error, fail] = useState('');
  const [edits, edit] = useState<Lesson[]>();
  const [feedback, say] = useState('');
  const [selected, pick] = useState(0);
  const [compare, setCompare] = useState(-1);
  const [score, setScore] = useState(10);
  const [ruleSourceDraft, setRuleSourceDraft] = useState<RuleSourceDraft>({ sourceType: 'UNSPECIFIED', decision: '', evidence: '', note: '' });
  const [citationDrafts, setCitationDrafts] = useState<Record<string, CitationDraft>>({});
  const [claimDrafts, setClaimDrafts] = useState<Record<string, ClaimDraft>>({});
  const [ruleSourceDirty, setRuleSourceDirty] = useState(false);
  const [citationDirty, setCitationDirty] = useState(false);
  const list = useQuery({ queryKey: ['flow-list'], queryFn: () => request<Summary[]>(base) });
  const detail = useQuery({
    queryKey: ['flow', id],
    enabled: !!id,
    queryFn: () => request<Flow>(base + id),
    refetchOnWindowFocus: false
  });
  const sources = useQuery({
    queryKey: ['flow-sources', id],
    enabled: !!id && step === 1,
    queryFn: () => request<Awaited<ReturnType<typeof academicApi.listSources>>>(base + id + '/sources'),
    refetchInterval: (q) => (q.state.data?.some((m) => m.status === 'INDEXING') ? 4000 : false)
  });
  const generationJobs = useQuery({
    queryKey: ['flow-generation-jobs', id],
    enabled: !!id && (step === 1 || !!generationRun),
    queryFn: () => academicApi.listJobs(),
    refetchInterval: (q) => {
      if (generationRun) return 2000;
      const running = q.state.data?.some(
        (job) => job.curriculumVersionId === id && (job.status === 'RUNNING' || job.status === 'QUEUED')
      );
      return running ? 2000 : false;
    },
    retry: false
  });
  const flowJobs = (generationJobs.data ?? []).filter((job) => job.curriculumVersionId === id);
  const latestFlowJob = flowJobs[0];
  const runningServerJob = flowJobs.find((job) => job.status === 'RUNNING' || job.status === 'QUEUED');
  const activeGenerationJob = generationRun
    ? flowJobs.find((job) => {
        if (
          generationRun.knowledgeBaseName &&
          job.knowledgeBaseName &&
          job.knowledgeBaseName !== generationRun.knowledgeBaseName
        ) {
          return false;
        }
        if (job.status === 'RUNNING' || job.status === 'QUEUED') return true;
        const updatedMs = Date.parse(job.updatedAt);
        return Number.isFinite(updatedMs) && updatedMs >= generationRun.startedAt - 5000;
      })
    : runningServerJob;
  const isTrackingGeneration = !!generationRun || !!runningServerJob;
  const generationProgress = isTrackingGeneration ? generationProgressFor(activeGenerationJob) : null;
  const stoppedFlowJob =
    !isTrackingGeneration &&
    !uploadProgress &&
    step === 1 &&
    latestFlowJob &&
    (latestFlowJob.status === 'FAILED' || latestFlowJob.status === 'BLOCKED')
      ? latestFlowJob
      : undefined;
  const stoppedProgress = stoppedFlowJob ? generationProgressFor(stoppedFlowJob) : null;
  const progressTitle = busy || (runningServerJob ? 'DeepTutor đang đọc tài liệu và soạn bài…' : '');
  const activeProgress = generationProgress
    ? {
        percent: generationProgress.percent,
        detail: generationProgress.detail,
        stepIndex: generationProgress.stepIndex,
        showMilestones: true
      }
    : uploadProgress
      ? {
          percent: Math.min(
            95,
            Math.round(
              ((uploadProgress.current - 1) / Math.max(uploadProgress.total, 1)) * 100 +
                (uploadProgress.phase === 'staging' ? 35 : 75) / Math.max(uploadProgress.total, 1)
            )
          ),
          detail:
            uploadProgress.phase === 'staging'
              ? `Đang tải tệp ${uploadProgress.current}/${uploadProgress.total}: ${uploadProgress.fileName}`
              : `Đang lập chỉ mục DeepTutor (${uploadProgress.current}/${uploadProgress.total}): ${uploadProgress.fileName}`,
          stepIndex: -1,
          showMilestones: false
        }
      : null;
  const flow = detail.data;
  const rows = edits ?? flow?.history[flow.revision - 1]?.lessons ?? [];
  const row = rows[selected];
  const old = flow?.history[compare < 0 ? flow.revision - 2 : compare]?.lessons.find((l) => l.id === row?.id);
  const approved = !!flow?.approvedAt;
  const reviewDirty = ruleSourceDirty || citationDirty;
  const sourceReviewed = !!flow?.blueprintSourceReviewedBy && !!flow.blueprintSourceReviewedAt &&
    !!flow.blueprintSourceReviewNote?.trim() && ['VERIFIED', 'ACCEPTED_UNRESOLVED'].includes(flow.blueprintSourceDecision ?? '');
  const reviewed = (lesson: Lesson) => {
    const citations = citationsFor(lesson);
    return citations.length > 0 && citations.every((citation) =>
      citation.status === 'VERIFIED' && !!citation.reviewedBy &&
      !!citation.reviewedAt && !!citation.note?.trim() &&
      !!citation.evidence?.trim());
  };
  const claimsReviewed = (lesson: Lesson) => claimsFor(lesson).length > 0 && claimsFor(lesson).every((claim) =>
    claim.reviewerDecision === 'SUPPORTED' && claim.verificationStatus === 'HUMAN_EXCEPTION' &&
    claim.machineResult === 'NOT_RUN' && !!claim.reviewedBy && !!claim.reviewedAt && !!claim.note?.trim() &&
    !!claim.sourceReference?.trim() && !!claim.sourcePage?.trim() && !!claim.sourceExcerpt?.trim());
  const needsCitationReview = rows.some(lesson =>
    (lesson.citationReviewRequired || lesson.blocks?.some(b => b.editedText != null || b.editedFigureContent != null)) && !reviewed(lesson));
  const needsClaimReview = rows.some(lesson => !claimsReviewed(lesson));
  const canPublish = sourceReviewed && rows.length > 0 && rows.every(reviewed) && rows.every(claimsReviewed);
  const max = flow?.revision ? 4 : id ? 1 : 0;

  useEffect(() => {
    if (!flow || initialStepApplied.current || flow.id !== initialFlowId.current) return;
    initialStepApplied.current = true;
    setStep(flow.approvedAt ? 4 : flow.revision ? 2 : 1);
  }, [flow]);

  useEffect(() => {
    if (!flow) return;
    setRuleSourceDraft({
      sourceType: flow.blueprintSourceType || 'UNSPECIFIED',
      decision: ['VERIFIED', 'ACCEPTED_UNRESOLVED'].includes(flow.blueprintSourceDecision ?? '') ? flow.blueprintSourceDecision! : '',
      evidence: flow.blueprintSourceEvidence ?? '',
      note: flow.blueprintSourceReviewNote ?? ''
    });
    setCitationDrafts({});
    setClaimDrafts({});
    setRuleSourceDirty(false);
    setCitationDirty(false);
  }, [flow?.id, flow?.revision]);

  const activeStartedMs = generationRun?.startedAt ?? (runningServerJob ? Date.parse(runningServerJob.createdAt) : 0);
  useEffect(() => {
    if (!isTrackingGeneration && !uploadProgress) {
      setElapsedSec(0);
      return;
    }
    const started = activeStartedMs && Number.isFinite(activeStartedMs) ? activeStartedMs : Date.now();
    const updateElapsed = () => setElapsedSec(Math.max(0, Math.floor((Date.now() - started) / 1000)));
    updateElapsed();
    const timer = window.setInterval(updateElapsed, 1000);
    return () => window.clearInterval(timer);
  }, [isTrackingGeneration, uploadProgress, activeStartedMs]);

  useEffect(() => {
    if (!edits && !reviewDirty) return;
    const warnBeforeUnload = (event: BeforeUnloadEvent) => {
      event.preventDefault();
      event.returnValue = '';
    };
    window.addEventListener('beforeunload', warnBeforeUnload);
    return () => window.removeEventListener('beforeunload', warnBeforeUnload);
  }, [edits, reviewDirty]);
  function open(key: string, n: number) {
    setId(key);
    go(n);
    edit(undefined);
    setCitationDrafts({});
    setClaimDrafts({});
    setRuleSourceDirty(false);
    setCitationDirty(false);
    pick(0);
    say('');
    fail('');
    setCompare(-1);
  }
  async function run(label: string, fn: () => Promise<void>) {
    setBusy(label);
    fail('');
    document.querySelector('.bp')?.scrollIntoView?.({ block: 'start' });
    try {
      await fn();
    } catch (e) {
      fail(toUserMessage(e));
    } finally {
      setBusy('');
    }
  }
  function mutate(action: string, body: object, n: number, label: string, knowledgeBaseName?: string) {
    const isAiGeneration =
      action.endsWith('/revisions') && ('sourceId' in body || 'target' in body);
    return run(label, async () => {
      if (isAiGeneration) setGenerationRun({ startedAt: Date.now(), knowledgeBaseName });
      try {
        const pending = post(action, { ...body, revision: flow?.revision });
        if (isAiGeneration) void cache.invalidateQueries({ queryKey: ['flow-generation-jobs', id] });
        const result = await pending;
        await Promise.all([
          cache.invalidateQueries({ queryKey: ['flow', result.id] }),
          cache.invalidateQueries({ queryKey: ['flow-list'] })
        ]);
        setId(result.id);
        go(n);
        edit(undefined);
        say('');
        setCompare(-1);
        if (!action) pick(0);
        if (action.endsWith('/approve') || action.endsWith('/publish')) await cache.invalidateQueries();
      } finally {
        if (isAiGeneration) {
          setGenerationRun(null);
          void cache.invalidateQueries({ queryKey: ['flow-generation-jobs', id] });
        }
      }
    });
  }
  function change(patch: Partial<Lesson>) {
    edit(rows.map((r, i) => (i === selected ? { ...r, ...patch } : r)));
  }
  function changeSkillProposal(index: number, patch: Partial<{ name: string; objectives: string[] }>) {
    if (!row) return;
    const proposals = skillsFor(row).map((proposal, i) => i === index ? { ...proposal, ...patch } : proposal);
    change({
      skillProposals: proposals,
      skill: proposals[0]?.name ?? '',
      objective: proposals.flatMap(proposal => proposal.objectives).join('\n')
    });
  }
  function changeSkillPrerequisite(index: number, patch: Partial<SkillPrerequisiteProposal>) {
    if (!row) return;
    const proposals = row.skillPrerequisiteProposals ?? [];
    change({ skillPrerequisiteProposals: proposals.map((proposal, i) => i === index ? { ...proposal, ...patch } : proposal) });
  }
  function applyObjectiveSuggestion(text: string) {
    if (!row || row.locked) return;
    const current = skillsFor(row);
    if (row.skillProposals?.length) {
      const proposals = current.map((skill, i) => i === 0 && !skill.objectives.includes(text)
        ? { ...skill, objectives: [...skill.objectives, text] } : skill);
      change({ skillProposals: proposals, skill: proposals[0]?.name ?? '', objective: proposals.flatMap(item => item.objectives).join('\n') });
      return;
    }
    const objectives = String(row.objective ?? '').split('\n').map(value => value.trim()).filter(Boolean);
    if (!objectives.includes(text)) objectives.push(text);
    change({ objective: objectives.join('\n') });
  }
  function updateCitation(lessonId: string, citation: CitationReview, patch: Partial<CitationDraft>) {
    const key = `${lessonId}::${citation.text}`;
    const saved = citationDrafts[key] ?? {
      decision: citation.status === 'VERIFIED' ? citation.status : '',
      evidence: citation.evidence ?? '',
      note: citation.note ?? ''
    };
    setCitationDrafts({ ...citationDrafts, [key]: { ...saved, ...patch } });
    setCitationDirty(true);
  }
  function citationDraftFor(lesson: Lesson, citation: CitationReview): CitationDraft {
    const key = `${lesson.id}::${citation.text}`;
    return citationDrafts[key] ?? {
      decision: citation.status === 'VERIFIED' ? citation.status : '',
      evidence: citation.evidence ?? '',
      note: citation.note ?? ''
    };
  }
  function updateClaim(lessonId: string, claim: ClaimEvidence, patch: Partial<ClaimDraft>) {
    const key = `${lessonId}::${claim.blockId}`;
    const saved = claimDrafts[key] ?? {
      decision: claim.reviewerDecision === 'UNREVIEWED' ? '' : claim.reviewerDecision,
      sourceReference: claim.sourceReference ?? '',
      sourcePage: claim.sourcePage ?? '',
      sourceExcerpt: claim.sourceExcerpt ?? '',
      note: claim.note ?? ''
    };
    setClaimDrafts({ ...claimDrafts, [key]: { ...saved, ...patch } });
    setCitationDirty(true);
  }
  function claimDraftFor(lesson: Lesson, claim: ClaimEvidence): ClaimDraft {
    const key = `${lesson.id}::${claim.blockId}`;
    return claimDrafts[key] ?? {
      decision: claim.reviewerDecision === 'UNREVIEWED' ? '' : claim.reviewerDecision,
      sourceReference: claim.sourceReference ?? '',
      sourcePage: claim.sourcePage ?? '',
      sourceExcerpt: claim.sourceExcerpt ?? '',
      note: claim.note ?? ''
    };
  }
  const citationReviewPayload = rows.flatMap((lesson) => citationsFor(lesson).map((citation) => ({
    lessonId: lesson.id,
    text: citation.text,
    ...citationDraftFor(lesson, citation)
  })));
  const claimReviewPayload = rows.flatMap((lesson) => claimsFor(lesson).map((claim) => ({
    lessonId: lesson.id,
    blockId: claim.blockId,
    ...claimDraftFor(lesson, claim)
  })));
  const canSaveRuleSource = !!ruleSourceDraft.decision && !!ruleSourceDraft.note.trim() &&
    (ruleSourceDraft.decision !== 'VERIFIED' ||
      ['OFFICIAL_DOCUMENT', 'OFFICIAL_URL'].includes(ruleSourceDraft.sourceType) && !!ruleSourceDraft.evidence.trim());
  const canSaveCitations = citationReviewPayload.length > 0 && citationReviewPayload.every((citation) =>
    citation.decision === 'VERIFIED' && !!citation.note.trim() && !!citation.evidence.trim());
  const canSaveClaims = claimReviewPayload.length > 0 && claimReviewPayload.every((claim) =>
    !!claim.decision && !!claim.note.trim() && (claim.decision !== 'SUPPORTED' ||
      !!claim.sourceReference.trim() && !!claim.sourcePage.trim() && !!claim.sourceExcerpt.trim()));

  function saveRuleSourceReview() {
    if (!flow) return;
    return run('Đang lưu rà soát nguồn quy chế…', async () => {
      await post(id + '/rule-source/review', { revision: flow.revision, ...ruleSourceDraft });
      await cache.invalidateQueries({ queryKey: ['flow', id] });
      setRuleSourceDirty(false);
    });
  }

  function saveCitationReviews() {
    if (!flow) return;
    return run('Đang lưu rà soát trích dẫn…', async () => {
      await post(id + '/citations/review', { revision: flow.revision, citations: citationReviewPayload, claims: claimReviewPayload });
      await cache.invalidateQueries({ queryKey: ['flow', id] });
      setCitationDrafts({});
      setClaimDrafts({});
      setCitationDirty(false);
    });
  }
  const queryError = list.error || detail.error || (step === 1 ? sources.error : null);
  return (
    <div className="bp scroll-mt-24">
      <div className="bp-bar">
        <div>
          <small>HỌC THUẬT / BIÊN SOẠN</small>
          <h1>{flow?.exam || 'Biên soạn chương trình'}</h1>
          <p>
            {flow
              ? flow.school + ' · ' + flow.subject + ' lớp ' + flow.grade + ' · ' + flow.academicYear
              : 'Từ tài liệu nguồn đến bài học sẵn sàng xuất bản.'}
          </p>
        </div>
        <select
          aria-label="Mở hồ sơ"
          disabled={!!busy || !!edits || reviewDirty}
          value={id}
          onChange={(e) => {
            const next = list.data?.find((s) => s.id === e.target.value);
            open(e.target.value, next?.approvedAt ? 4 : next?.revision ? 2 : next ? 1 : 0);
          }}
        >
          <option value="">+ Hồ sơ mới</option>
          {list.data?.map((s) => (
            <option key={s.id} value={s.id}>
              {s.school} · {s.exam} · {status(s)}
            </option>
          ))}
        </select>
      </div>
      <nav aria-label="Tiến độ">
        {steps.map((title, i) => (
          <button
            key={i}
            aria-current={step === i ? 'step' : undefined}
            disabled={i > max || !!busy || !!edits || reviewDirty || !!feedback.trim() || (approved && i === 1)}
            onClick={() => go(i)}
          >
            <span>{step > i ? '✓' : i + 1}</span>
            {title}
          </button>
        ))}
      </nav>
      {(busy || detail.isLoading || isTrackingGeneration) &&
        (activeProgress ? (
          <div role="status" className="bp-progress-card">
            <div className="bp-progress-head">
              <strong>{progressTitle}</strong>
              <span className="bp-progress-meta">
                {activeProgress.percent}% · {formatElapsed(elapsedSec)}
              </span>
            </div>
            <div
              className="bp-progress-track"
              role="progressbar"
              aria-label={progressTitle}
              aria-valuemin={0}
              aria-valuemax={100}
              aria-valuenow={activeProgress.percent}
            >
              <div className="bp-progress-fill" style={{ width: `${activeProgress.percent}%` }} />
            </div>
            <p className="bp-progress-detail">{activeProgress.detail}</p>
            {activeProgress.showMilestones && (
              <ol className="bp-progress-steps">
                {generationMilestones.map((milestone, index) => {
                  const done = index < activeProgress.stepIndex;
                  const active = index === activeProgress.stepIndex;
                  return (
                    <li
                      key={milestone.key}
                      className={done ? 'is-done' : active ? 'is-active' : undefined}
                    >
                      <span>{done ? '✓' : index + 1}</span>
                      {milestone.label}
                    </li>
                  );
                })}
              </ol>
            )}
          </div>
        ) : (
          <p role="status">{busy || 'Đang mở hồ sơ…'}</p>
        ))}
      {(error || queryError) && <p role="alert">{error || toUserMessage(queryError)}</p>}
      <fieldset disabled={!!busy}>
        {step === 0 &&
          (!id ? (
            <Setup create={(body) => mutate('', body, 1, 'Đang lưu hồ sơ…')} />
          ) : (
            flow && (
              <>
                <h2>{flow.school}</h2>
                <p>
                  {flow.exam} · {flow.academicYear} · {status(flow)}
                </p>
                <p>Quy chế: {flow.sourceReference}</p>
                <Button onClick={() => go(approved ? 4 : 1)}>Tiếp tục</Button>
              </>
            )
          ))}
        {step === 1 && flow && (
          <>
            <h2>Tài liệu học tập</h2>
            <p>Chỉ tải giáo trình và bài học. Quy chế tuyển sinh lấy từ văn bản đã khai báo ở bước 1.</p>
            {stoppedFlowJob && stoppedProgress && (
              <div className="bp-progress-card is-stopped">
                <div className="bp-progress-head">
                  <strong>Tác vụ DeepTutor gần nhất đã dừng ({stoppedFlowJob.status})</strong>
                  <span className="bp-progress-meta">
                    {stoppedProgress.percent}% · {new Date(stoppedFlowJob.updatedAt).toLocaleTimeString('vi-VN')}
                  </span>
                </div>
                <div className="bp-progress-track">
                  <div className="bp-progress-fill is-stopped" style={{ width: `${stoppedProgress.percent}%` }} />
                </div>
                <p className="bp-progress-detail">
                  Dừng tại giai đoạn: {stoppedFlowJob.stage}
                  {stoppedFlowJob.pageCount > 0
                    ? ` (${stoppedFlowJob.createdDraftUnits}/${stoppedFlowJob.pageCount} trang)`
                    : ''}
                  {stoppedFlowJob.lastError ? ` — ${stoppedFlowJob.lastError}` : ''}
                </p>
              </div>
            )}
            <label className="bp-upload">
              Chọn tài liệu · PDF, DOCX, TXT, MD, PNG, JPG
              <input
                type="file"
                multiple
                accept=".pdf,.docx,.txt,.md,.png,.jpg,.jpeg"
                onChange={(e) => {
                  const files = Array.from(e.target.files ?? []);
                  e.target.value = '';
                  void run('Đang tải lên và lập chỉ mục…', async () => {
                    try {
                      for (let i = 0; i < files.length; i++) {
                        const file = files[i];
                        setUploadProgress({ current: i + 1, total: files.length, fileName: file.name, phase: 'staging' });
                        const staged = await academicApi.stageSource(file, file.name, undefined, id);
                        setUploadProgress({ current: i + 1, total: files.length, fileName: file.name, phase: 'indexing' });
                        try {
                          await academicApi.indexSource(staged.id);
                        } finally {
                          await sources.refetch();
                        }
                      }
                    } finally {
                      setUploadProgress(null);
                    }
                  });
                }}
              />
            </label>
            {sources.isLoading
              ? 'Đang đọc tài liệu…'
              : !sources.data?.length && <p>Chưa có tài liệu trong hồ sơ.</p>}
            {sources.data?.map((m) => {
              const usedInBlueprint =
                rows.some((l) => l.sourceId === m.id) ||
                flow.history.some((rev) => rev.lessons.some((l) => l.sourceId === m.id));
              return (
                <section key={m.id} className="bp-bar">
                  <div>
                    <strong>{m.originalFileName}</strong>
                    <p>
                      {states[m.status] || m.status} · {Math.ceil(m.sizeBytes / 1024)} KB {m.lastError}
                    </p>
                  </div>
                  {usedInBlueprint ? (
                    <small>Đã đưa vào bản thiết kế</small>
                  ) : (
                    <div className="bp-actions">
                      {m.status === 'INDEXED' ? (
                        <>
                          <Button
                            onClick={() =>
                              mutate(
                                id + '/revisions',
                                { sourceId: m.id },
                                2,
                                'DeepTutor đang đọc tài liệu và soạn bài…',
                                m.knowledgeBaseName ?? undefined
                              )
                            }
                          >
                            Sinh bản thiết kế AI
                          </Button>
                          {stoppedFlowJob?.lastError?.includes('ACADEMIC_BLOCKED') && (
                            <Button
                              variant="secondary"
                              onClick={() =>
                                mutate(
                                  id + '/revisions',
                                  {
                                    sourceId: m.id,
                                    generationMode: 'REGENERATE_NEW_VERSION',
                                    generationRequestId:
                                      typeof crypto !== 'undefined' && 'randomUUID' in crypto
                                        ? crypto.randomUUID()
                                        : `${Date.now()}-${Math.random().toString(16).slice(2)}`
                                  },
                                  2,
                                  'DeepTutor đang tạo sách mới và soạn bài…',
                                  m.knowledgeBaseName ?? undefined
                                )
                              }
                            >
                              Sinh lại sách mới
                            </Button>
                          )}
                        </>
                      ) : (
                        <Button
                          variant="secondary"
                          onClick={() =>
                            run('Đang kiểm tra chỉ mục…', async () => {
                              try {
                                await academicApi.indexSource(m.id);
                              } finally {
                                await sources.refetch();
                              }
                            })
                          }
                        >
                          Kiểm tra / thử lại
                        </Button>
                      )}
                      <Button
                        variant="danger"
                        onClick={() => {
                          if (!window.confirm(`Xóa tài liệu "${m.originalFileName}" khỏi hồ sơ này?`)) return;
                          void run('Đang xóa tài liệu…', async () => {
                            await request<{ id: string; deleted: boolean }>(`${base}${id}/sources/${m.id}`, {
                              method: 'DELETE'
                            });
                            await sources.refetch();
                          });
                        }}
                      >
                        Xóa tài liệu
                      </Button>
                    </div>
                  )}
                </section>
              );
            })}
          </>
        )}
        {step === 2 && flow && (
          <>
            <div className="bp-bar">
              <h2>
                {flow.subject} · {rows.length} bài học
              </h2>
              <small>
                Phiên bản {flow.revision} · {status(flow)}
              </small>
            </div>
            {Array.from(new Set(rows.map((r) => r.domain))).map((domain) => (
              <details key={domain} open>
                <summary>{domain}</summary>
                {rows.map(
                  (l, i) =>
                    l.domain === domain && (
                      <button
                        key={l.id}
                        className="bp-result"
                        onClick={() => {
                          pick(i);
                          go(3);
                        }}
                      >
                        <small>
                          {l.topic} → {skillsFor(l).map(skill => skill.name).join(', ')}
                        </small>
                        <h3>
                          {l.chapter} / {l.title} {l.locked ? '· Đã khóa' : ''}
                        </h3>
                        <p>{l.objective}</p>
                        <small>
                          Tiên quyết:{' '}
                          {l.requires.map((k) => rows.find((r) => r.id === k)?.skill).join(', ') ||
                            'Không có'}
                        </small>
                      </button>
                    )
                )}
              </details>
            ))}
            <Button onClick={() => go(3)}>Rà soát nội dung →</Button>
          </>
        )}
        {step === 3 && flow && row && (
          <>
            <div className="bp-bar">
              <h2>Xem và sửa bài</h2>
              <small>
                Phiên bản {flow.revision} · {flow.history[flow.revision - 1]?.note}
              </small>
            </div>
            <label>
              Bài học
              <select
                value={selected}
                onChange={(e) => {
                  pick(+e.target.value);
                  say('');
                }}
              >
                {rows.map((r, i) => (
                  <option key={r.id} value={i}>
                    {i + 1}. {r.title} {r.locked ? '· Đã khóa' : ''}
                  </option>
                ))}
              </select>
            </label>
            <article>
              <small>
                {row.domain} / {row.topic} / {skillsFor(row).map(skill => skill.name).join(', ')}
              </small>
              <h2>{row.title}</h2>
              {skillsFor(row).map((skill, i) => (
                <p key={`${skill.name}-${i}`}><strong>{skill.name}</strong> · {skill.objectives.join(' · ')}</p>
              ))}
              <LessonPreview body={row.body} blocks={row.blocks} />
              <ReviewPanel row={row} onApplySuggestion={applyObjectiveSuggestion} />
              {!row.locked && row.generationJobId && row.quality?.issues.some(issue =>
                ['PAGE_OBJECTIVES_MISSING', 'PAGE_OBJECTIVES_MALFORMED', 'CHAPTER_OBJECTIVES_MISSING',
                  'CHAPTER_OBJECTIVES_MALFORMED', 'OBJECTIVE_ALIGNMENT_UNRESOLVED'].includes(issue.code)
              ) && (
                <Button
                  variant="secondary"
                  disabled={!!flow.approvedAt || !!flow.publishedAt || !!busy || !!edits || !!feedback.trim()}
                  onClick={() => mutate(id + '/revisions', {
                    sourceId: row.sourceId,
                    target: null,
                    feedback: null,
                    lessons: null,
                    generationMode: 'REPAIR_METADATA',
                    generationJobId: row.generationJobId
                  }, 2, 'Đang rà lại metadata DeepTutor…', row.kb)}
                >
                  Rà lại metadata từ DeepTutor
                </Button>
              )}
              <small>
                Nguồn: {row.file} · Trang DeepTutor {row.page}
              </small>
              {citationsFor(row).map((citation, i) => (
                <section key={`${citation.text}-${i}`}>
                  <p>Trích dẫn: {citation.text}</p>
                  <strong>{citationStatus(citation.status)}</strong>
                  {citation.reviewedBy && citation.reviewedAt && (
                    <small> · Người rà soát {citation.reviewedBy} · {new Date(citation.reviewedAt).toLocaleString('vi-VN')}</small>
                  )}
                </section>
              ))}
            </article>
            {flow.revision > 1 && (
              <details>
                <summary>So sánh phiên bản</summary>
                <select
                  aria-label="Bản đối chiếu"
                  value={compare < 0 ? flow.revision - 2 : compare}
                  onChange={(e) => setCompare(+e.target.value)}
                >
                  {flow.history.slice(0, -1).map((v, i) => (
                    <option key={i} value={i}>
                      Bản {i + 1} · {v.note}
                    </option>
                  ))}
                </select>
                {!old ? (
                  <p>Bài mới</p>
                ) : JSON.stringify(row) === JSON.stringify(old) ? (
                  <p>Không thay đổi</p>
                ) : (
                  (Object.keys(fields) as Field[]).map(
                    (k) =>
                      old[k] !== row[k] && (
                        <div key={k}>
                          <h3>{fields[k]}</h3>
                          {k === 'body' ? <><LessonPreview body={old.body} /><LessonPreview body={row.body} /></> :
                            <><del>{old[k]}</del><ins>{row[k]}</ins></>}
                        </div>
                      )
                  )
                )}
                {old && JSON.stringify(old.blocks) !== JSON.stringify(row.blocks) &&
                  <details><summary>So sánh với các khối ở phiên bản trước</summary>
                    <LessonPreview body={old.body} blocks={old.blocks} /></details>}
                {old && old.locked !== row.locked && <p>{row.locked ? 'Đã khóa' : 'Đã mở khóa'}</p>}
                {old && String(old.requires) !== String(row.requires) && (
                  <p>
                    Tiên quyết mới:{' '}
                    {row.requires.map((k) => rows.find((r) => r.id === k)?.skill).join(', ') || 'Không có'}
                  </p>
                )}
              </details>
            )}
            {!approved && (
              <>
                <label>
                  <input
                    type="checkbox"
                    checked={row.locked}
                    disabled={flow.history[flow.revision - 1]?.lessons[selected]?.locked}
                    onChange={(e) => change({ locked: e.target.checked })}
                  />{' '}
                  Khóa bài và cấu trúc đã chấp nhận
                </label>
                {!row.locked && !flow.history[flow.revision - 1]?.lessons[selected].locked && (
                  <>
                    <details>
                      <summary>Chỉnh sửa cấu trúc và bài học</summary>
                      {row.blocks?.map((block,i) => ['text','callout','section','markdown','user_note'].includes(block.type) ? (
                      <label key={block.id}>Nội dung khối {block.id}
                        <textarea rows={7} value={block.editedText ?? block.text ?? ''}
                          onChange={e => change({ blocks: row.blocks?.map((b,j) => i === j ?
                            { ...b, editedText: e.target.value === b.text ? null : e.target.value } : b) })} />
                      </label>
                      ) : block.type === 'figure' && block.payload?.render_type === 'chartjs' ? (
                      <label key={block.id}>Nội dung JSON biểu đồ khối {block.id}
                        <textarea rows={7} value={block.editedFigureContent ?? String((block.payload?.code as Record<string, unknown> | undefined)?.content ?? '')}
                          onChange={e => {
                            const original = String((block.payload?.code as Record<string, unknown> | undefined)?.content ?? '');
                            change({ blocks: row.blocks?.map((b,j) => i === j ?
                              { ...b, editedFigureContent: e.target.value === original ? null : e.target.value } : b) });
                          }} />
                      </label>
                      ) : null)}
                      {(Object.keys(fields) as Field[]).filter(k => !row.blocks?.length || k !== 'body').filter(k => !row.skillProposals?.length || !['skill', 'objective'].includes(k)).map((k) => (
                        <label key={k}>
                          {fields[k]}
                          {k === 'body' ? (
                            <textarea
                              rows={16}
                              value={row[k]}
                              onChange={(e) => change({ [k]: e.target.value })}
                            />
                          ) : (
                            <input value={row[k]} onChange={(e) => change({ [k]: e.target.value })} />
                          )}
                        </label>
                      ))}
                      <label>Trạng thái taxonomy
                        <select value={row.taxonomyStatus ?? 'LEGACY_REVIEW'} onChange={e => change({ taxonomyStatus: e.target.value })}>
                          <option value="UNRESOLVED">Chưa phân giải</option>
                          <option value="PROPOSED">Đang đề xuất</option>
                          <option value="LEGACY_REVIEW">Dữ liệu cũ, cần rà soát</option>
                          <option value="APPROVED">Quản lý đã xác nhận</option>
                        </select>
                        <small>Chỉ xác nhận sau khi Domain, Topic và từng Skill đã được đối chiếu với danh mục chuẩn.</small>
                      </label>
                      <h3>Kỹ năng và mục tiêu gắn với từng kỹ năng</h3>
                      {skillsFor(row).map((skill, index) => (
                        <section className="bp-taxonomy-skill" key={index}>
                          <label>
                            Kỹ năng {index + 1}
                            <input value={skill.name} onChange={(e) => changeSkillProposal(index, { name: e.target.value })} />
                          </label>
                          <label>
                            Mục tiêu của kỹ năng này, mỗi dòng một mục tiêu
                            <textarea rows={3} value={skill.objectives.join('\n')} onChange={(e) =>
                              changeSkillProposal(index, { objectives: e.target.value.split(/\r?\n/).map(value => value.trim()).filter(Boolean) })
                            } />
                          </label>
                          {skillsFor(row).length > 1 && (
                            <Button variant="secondary" onClick={() => {
                              const proposals = skillsFor(row).filter((_, i) => i !== index);
                              change({ skillProposals: proposals, skill: proposals[0].name, objective: proposals.flatMap(item => item.objectives).join('\n') });
                            }}>
                              Xóa kỹ năng này
                            </Button>
                          )}
                        </section>
                      ))}
                      <Button variant="secondary" onClick={() => {
                        const proposals = [...skillsFor(row), { name: '', objectives: [''] }];
                        change({ skillProposals: proposals, skill: proposals[0].name, objective: proposals.flatMap(item => item.objectives).join('\n') });
                      }}>
                        + Thêm kỹ năng
                      </Button>
                      <h3>Bài tiên quyết</h3>
                      {rows
                        .filter((r) => r.id !== row.id)
                        .map((r) => (
                          <label key={r.id}>
                            <input
                              type="checkbox"
                              checked={row.requires.includes(r.id)}
                              onChange={(e) =>
                                change({
                                  requires: e.target.checked
                                    ? [...row.requires, r.id]
                                    : row.requires.filter((id) => id !== r.id)
                                })
                              }
                            />{' '}
                            {r.skill}
                          </label>
                        ))}
                      <h3>Ánh xạ tiên quyết giữa các kỹ năng</h3>
                      {!!row.originalTaxonomy?.skillRelations?.length && <details>
                        <summary>Quan hệ kỹ năng do DeepTutor đề xuất ({row.originalTaxonomy.skillRelations.length})</summary>
                        <p>Phân biệt rõ loại quan hệ; chỉ PREREQUISITE đã được duyệt mới được lưu thành cạnh tiên quyết. RELATED có thể hai chiều và không bị ép thành tiên quyết.</p>
                        <ul>{row.originalTaxonomy.skillRelations.map((relation, index) => <li key={index}>
                          {relation.sourceSkill} → {relation.targetSkill} · {relation.relationType} · {relation.evidence}
                        </li>)}</ul>
                      </details>}
                      {(row.skillPrerequisiteProposals ?? []).map((proposal, index) => {
                        const prerequisite = rows.find(item => item.id === proposal.prerequisiteLessonId);
                        return <section className="bp-taxonomy-skill" key={`${proposal.prerequisiteLessonId}-${index}`}>
                          <label>Kỹ năng của bài hiện tại
                            <select value={proposal.skillName} onChange={e => changeSkillPrerequisite(index, { skillName: e.target.value })}>
                              <option value="">Chọn kỹ năng</option>
                              {skillsFor(row).map((skill, i) => <option key={`${skill.name}-${i}`} value={skill.name}>{skill.name || `Kỹ năng ${i + 1} chưa đặt tên`}</option>)}
                            </select>
                          </label>
                          <label>Loại quan hệ
                            <select value={proposal.relationType ?? 'PREREQUISITE'} onChange={e => changeSkillPrerequisite(index, { relationType: e.target.value })}>
                              <option value="PREREQUISITE">PREREQUISITE · Điều kiện tiên quyết (chỉ loại này tạo cạnh DAG)</option>
                              <option value="RELATED">RELATED · Liên hệ hai chiều, không phải tiên quyết</option>
                              <option value="APPLIES">APPLIES · Vận dụng sang kỹ năng khác</option>
                              <option value="UNKNOWN">UNKNOWN · Chưa đủ căn cứ, không tự gán tiên quyết</option>
                            </select>
                          </label>
                          <label>Bài tiên quyết
                            <select value={proposal.prerequisiteLessonId} onChange={e => changeSkillPrerequisite(index, { prerequisiteLessonId: e.target.value, prerequisiteSkillName: '' })}>
                              <option value="">Chọn bài</option>
                              {rows.filter(item => item.id !== row.id).map(item => <option key={item.id} value={item.id}>{item.title}</option>)}
                            </select>
                          </label>
                          <label>Kỹ năng tiên quyết
                            <select value={proposal.prerequisiteSkillName} onChange={e => changeSkillPrerequisite(index, { prerequisiteSkillName: e.target.value })}>
                              <option value="">Chọn kỹ năng</option>
                              {prerequisite && skillsFor(prerequisite).map((skill, i) => <option key={`${skill.name}-${i}`} value={skill.name}>{skill.name || `Kỹ năng ${i + 1} chưa đặt tên`}</option>)}
                            </select>
                          </label>
                          <label>Căn cứ cho quan hệ kỹ năng
                            <textarea rows={2} maxLength={2000} value={proposal.evidence} onChange={e => changeSkillPrerequisite(index, { evidence: e.target.value })} />
                          </label>
                          <label>Quyết định của Quản lý học thuật
                            <select value={proposal.status} onChange={e => changeSkillPrerequisite(index, { status: e.target.value })}>
                              <option value="PROPOSED">Cần rà soát</option>
                              <option value="APPROVED">Xác nhận quan hệ này</option>
                            </select>
                          </label>
                          <Button variant="secondary" onClick={() => change({ skillPrerequisiteProposals: (row.skillPrerequisiteProposals ?? []).filter((_, i) => i !== index) })}>
                            Xóa ánh xạ này
                          </Button>
                        </section>;
                      })}
                      <Button variant="secondary" onClick={() => change({ skillPrerequisiteProposals: [
                        ...(row.skillPrerequisiteProposals ?? []),
                        { skillName: '', prerequisiteLessonId: '', prerequisiteSkillName: '', evidence: '', status: 'PROPOSED', relationType: 'PREREQUISITE' }
                      ] })}>
                        + Thêm ánh xạ tiên quyết tường minh
                      </Button>
                      {row.coverage?.length ? <details className="bp-coverage-review">
                        <summary>Đánh giá coverage theo yêu cầu nguồn ({row.coverage.length})</summary>
                        <p>Đánh giá riêng độ khớp nguồn, mức độ giảng dạy và tính đúng học thuật. Khi chọn SUPPORTED, chỉ gắn các block thực sự chứng minh yêu cầu.</p>
                        {row.coverage.map((item, index) => <section className="bp-coverage-item" key={`${item.pdfPage}-${item.label}-${index}`}>
                          <h4>{item.pdfPage ? `Trang PDF ${item.pdfPage} · ` : ''}{item.label}</h4>
                          {item.excerpt && <p>{item.excerpt}</p>}
                          <label>Đối chiếu với nguồn
                            <select value={item.sourceAlignment ?? 'UNASSESSED'} onChange={e => change({ coverage: row.coverage?.map((current, i) => i === index ? { ...current, sourceAlignment: e.target.value } : current) })}>
                              <option value="UNASSESSED">Chưa đánh giá</option><option value="SUPPORTED">Có hỗ trợ</option><option value="CONTRADICTED">Mâu thuẫn</option><option value="INSUFFICIENT">Chưa đủ bằng chứng</option><option value="NOT_VERIFIABLE">Không thể xác minh</option>
                            </select>
                          </label>
                          <label>Mức độ được giảng dạy
                            <select value={item.instructionalCoverage ?? 'UNASSESSED'} onChange={e => change({ coverage: row.coverage?.map((current, i) => i === index ? { ...current, instructionalCoverage: e.target.value } : current) })}>
                              <option value="UNASSESSED">Chưa đánh giá</option><option value="COVERED">Đã dạy đầy đủ</option><option value="NOT_COVERED">Chưa được dạy</option><option value="NOT_VERIFIABLE">Không thể xác minh</option>
                            </select>
                          </label>
                          <label>Tính đúng học thuật
                            <select value={item.academicCorrectness ?? 'UNASSESSED'} onChange={e => change({ coverage: row.coverage?.map((current, i) => i === index ? { ...current, academicCorrectness: e.target.value } : current) })}>
                              <option value="UNASSESSED">Chưa đánh giá</option><option value="CORRECT">Đúng</option><option value="INCORRECT">Sai</option><option value="NOT_VERIFIABLE">Không thể xác minh</option>
                            </select>
                          </label>
                          <fieldset>
                            <legend>Block làm bằng chứng</legend>
                            {rows.flatMap(lesson => (lesson.blocks ?? []).map(block => ({ id: `${lesson.page}/${block.id}`, title: `${lesson.page} · ${block.id}` }))).map(block => <label key={block.id}>
                              <input type="checkbox" checked={item.blocks.includes(block.id)} onChange={e => change({ coverage: row.coverage?.map((current, i) => i === index ? {
                                ...current,
                                blocks: e.target.checked ? [...current.blocks, block.id] : current.blocks.filter(value => value !== block.id)
                              } : current) })} /> {block.title}
                            </label>)}
                          </fieldset>
                        </section>)}
                      </details> : null}
                      <label>Ghi chú rà soát của Quản lý học thuật
                        <textarea rows={3} maxLength={1500} value={row.reviewNote ?? ''} onChange={e => change({ reviewNote: e.target.value })} />
                        <small>Bắt buộc khi xác nhận taxonomy, quan hệ tiên quyết hoặc coverage.</small>
                      </label>
                    </details>
                    <label>
                      Yêu cầu AI sửa riêng bài này
                      <textarea
                        value={feedback}
                        placeholder="Ví dụ, bổ sung hai ví dụ có lời giải chi tiết"
                        onChange={(e) => say(e.target.value)}
                      />
                    </label>
                    <Button
                      variant="secondary"
                      disabled={!!edits || !feedback.trim()}
                      onClick={() =>
                        mutate(
                          id + '/revisions',
                          { target: row.id, feedback },
                          3,
                          'Đang viết lại bài đã chọn…'
                        )
                      }
                    >
                      Tạo phiên bản bằng AI
                    </Button>
                  </>
                )}
                {edits && (
                  <div className="bp-bar">
                    <Button
                      onClick={() => mutate(id + '/revisions', { lessons: rows }, 3, 'Đang lưu thay đổi…')}
                    >
                      Lưu phiên bản
                    </Button>
                    <Button variant="secondary" onClick={() => edit(undefined)}>
                      Hủy thay đổi
                    </Button>
                  </div>
                )}
              </>
            )}
            <Button disabled={!!edits || !!feedback.trim()} onClick={() => go(4)}>
              Đến bước phê duyệt →
            </Button>
          </>
        )}
        {step === 4 && flow && (
          <>
            <h2>
              {status(flow)} · Phiên bản {flow.revision}
            </h2>
            <p>Quy chế: {flow.sourceReference}</p>
            <p>
              {rows.length} bài học · {rows.filter((r) => r.locked).length} bài đã khóa ·{' '}
              {new Set(rows.map((r) => r.sourceId)).size} tài liệu
            </p>
            {rows.map((r, i) => (
              <button
                className="bp-result"
                key={r.id}
                onClick={() => {
                  pick(i);
                  go(3);
                }}
              >
                {i + 1}. {r.title} ↗
              </button>
            ))}
            <section aria-labelledby="bp-rule-review-heading">
              <h3 id="bp-rule-review-heading">Rà soát nguồn quy chế</h3>
              <p>
                Phạm vi {flow.scopeType || 'chưa có'} · năm {flow.academicYear} · trạng thái đã lưu{' '}
                {citationStatus(flow.blueprintSourceDecision || 'UNVERIFIED')}
              </p>
              <div className="bp-fields">
                <label>
                  Loại nguồn quy chế
                  <select
                    aria-label="Loại nguồn quy chế"
                    value={ruleSourceDraft.sourceType}
                    onChange={(e) => {
                      setRuleSourceDraft({ ...ruleSourceDraft, sourceType: e.target.value });
                      setRuleSourceDirty(true);
                    }}
                  >
                    <option value="UNSPECIFIED">Chưa xác định</option>
                    <option value="OFFICIAL_DOCUMENT">Văn bản chính thức</option>
                    <option value="OFFICIAL_URL">Đường dẫn chính thức</option>
                    <option value="OTHER">Khác</option>
                  </select>
                </label>
                <label>
                  Quyết định rà soát quy chế
                  <select
                    aria-label="Quyết định rà soát quy chế"
                    value={ruleSourceDraft.decision}
                    onChange={(e) => {
                      setRuleSourceDraft({ ...ruleSourceDraft, decision: e.target.value });
                      setRuleSourceDirty(true);
                    }}
                  >
                    <option value="">Chọn quyết định</option>
                    <option value="VERIFIED">Đã đối chiếu bằng chứng</option>
                    <option value="ACCEPTED_UNRESOLVED">Chấp nhận chưa xác minh</option>
                  </select>
                </label>
                <label className="bp-wide">
                  Bằng chứng của nguồn quy chế
                  <input
                    aria-label="Bằng chứng của nguồn quy chế"
                    value={ruleSourceDraft.evidence}
                    onChange={(e) => {
                      setRuleSourceDraft({ ...ruleSourceDraft, evidence: e.target.value });
                      setRuleSourceDirty(true);
                    }}
                    placeholder="URL chính thức hoặc thông tin văn bản đã đối chiếu"
                  />
                </label>
                <label className="bp-wide">
                  Ghi chú rà soát quy chế
                  <textarea
                    aria-label="Ghi chú rà soát quy chế"
                    value={ruleSourceDraft.note}
                    onChange={(e) => {
                      setRuleSourceDraft({ ...ruleSourceDraft, note: e.target.value });
                      setRuleSourceDirty(true);
                    }}
                  />
                </label>
              </div>
              {flow.blueprintSourceReviewedBy && flow.blueprintSourceReviewedAt && (
                <small>Đã lưu bởi {flow.blueprintSourceReviewedBy} · {new Date(flow.blueprintSourceReviewedAt).toLocaleString('vi-VN')}</small>
              )}
              <Button disabled={!canSaveRuleSource} onClick={saveRuleSourceReview}>
                Lưu rà soát nguồn quy chế
              </Button>
            </section>
            <section aria-labelledby="bp-citation-review-heading">
              <h3 id="bp-citation-review-heading">Rà soát từng trích dẫn</h3>
              <p>DeepTutor không tự xác minh trích dẫn. Mỗi quyết định cần ghi chú của Quản lý học thuật.</p>
              {rows.map((lesson) => (
                <section key={lesson.id}>
                  <h4>{lesson.title} · {lesson.file} · trang {lesson.page}</h4>
                  {citationsFor(lesson).map((citation, index) => {
                    const draft = citationDraftFor(lesson, citation);
                    return (
                      <div key={`${citation.text}-${index}`}>
                        <p>{citation.text} · {citationStatus(citation.status)}</p>
                        {citation.reviewedBy && citation.reviewedAt && (
                          <small>Đã lưu bởi {citation.reviewedBy} · {new Date(citation.reviewedAt).toLocaleString('vi-VN')}</small>
                        )}
                        <label>
                          {`Quyết định cho trích dẫn ${citation.text}`}
                          <select
                            aria-label={`Quyết định cho trích dẫn ${citation.text}`}
                            value={draft.decision}
                            onChange={(e) => updateCitation(lesson.id, citation, { decision: e.target.value })}
                          >
                            <option value="">Chọn quyết định</option>
                            <option value="VERIFIED">Đã xác minh</option>
                          </select>
                        </label>
                        <label>
                          {`Bằng chứng cho trích dẫn ${citation.text}`}
                          <input
                            aria-label={`Bằng chứng cho trích dẫn ${citation.text}`}
                            value={draft.evidence}
                            onChange={(e) => updateCitation(lesson.id, citation, { evidence: e.target.value })}
                            placeholder="URL, trang hoặc thông tin đối chiếu"
                          />
                        </label>
                        <label>
                          {`Ghi chú cho trích dẫn ${citation.text}`}
                          <textarea
                            aria-label={`Ghi chú cho trích dẫn ${citation.text}`}
                            value={draft.note}
                            onChange={(e) => updateCitation(lesson.id, citation, { note: e.target.value })}
                          />
                        </label>
                      </div>
                    );
                  })}
                </section>
              ))}
              <Button disabled={!canSaveCitations || !canSaveClaims} onClick={saveCitationReviews}>
                Lưu rà soát citation và claim
              </Button>
            </section>
            <section aria-labelledby="bp-claim-review-heading">
              <h3 id="bp-claim-review-heading">Rà soát evidence cho từng claim hoặc block</h3>
              <p>Kết quả kiểm tra máy đang là NOT_RUN. SUPPORTED là quyết định riêng của Quản lý học thuật dựa trên nguồn, trang và đoạn trích.</p>
              {rows.map((lesson) => (
                <section key={lesson.id}>
                  <h4>{lesson.title} · {lesson.file} · {lesson.page}</h4>
                  {claimsFor(lesson).map((claim) => {
                    const draft = claimDraftFor(lesson, claim);
                    return (
                      <div key={claim.blockId}>
                        <p><strong>Claim {claim.blockId}</strong> · {claim.machineResult}
                          {' · '}Nguồn gốc {claim.origin ?? 'SOURCE_DERIVED'}
                          {' · '}Xác minh {claim.verificationStatus || 'UNREVIEWED'}
                        </p>
                        <blockquote>{claim.claimText}</blockquote>
                        {(claim.providerName || claim.providerVersion) && (
                          <small>Nhà cung cấp: {[claim.providerName, claim.providerVersion, claim.modelName].filter(Boolean).join(' · ')}
                            {typeof claim.confidence === 'number' ? ` · Độ tin cậy ${claim.confidence}` : ''}</small>
                        )}
                        {!!claim.evidencePointers?.length && (
                          <details><summary>Bằng chứng gắn với claim ({claim.evidencePointers.length})</summary>
                            <ul>{claim.evidencePointers.map((pointer, i) => <li key={i}>
                              {pointer.kind} · {pointer.reference}{pointer.pdfPage ? ` · PDF trang ${pointer.pdfPage}` : ''}
                            </li>)}</ul>
                          </details>
                        )}
                        {!!claim.reviewHistory?.length && (
                          <details><summary>Lịch sử rà soát claim ({claim.reviewHistory.length})</summary>
                            <ul>{claim.reviewHistory.map((entry, i) => <li key={i}>
                              {entry.reviewedAt} · {entry.decision} · {entry.origin} · {entry.verificationStatus}
                            </li>)}</ul>
                          </details>
                        )}
                        {claim.reviewedBy && claim.reviewedAt && (
                          <small>Đã lưu bởi {claim.reviewedBy} · {new Date(claim.reviewedAt).toLocaleString('vi-VN')}</small>
                        )}
                        <label>
                          {`Kết luận evidence cho claim ${claim.blockId}`}
                          <select
                            aria-label={`Kết luận evidence cho claim ${claim.blockId}`}
                            value={draft.decision}
                            onChange={(e) => updateClaim(lesson.id, claim, { decision: e.target.value, humanException: false })}
                          >
                            <option value="">Chọn kết luận</option>
                            <option value="SUPPORTED">Evidence hỗ trợ claim</option>
                            <option value="CONTRADICTED">Evidence mâu thuẫn claim</option>
                            <option value="INSUFFICIENT">Evidence chưa đủ</option>
                            <option value="NOT_VERIFIABLE">Không thể xác minh</option>
                          </select>
                        </label>
                        {draft.decision === 'SUPPORTED' && claim.machineResult === 'NOT_RUN' &&
                          claim.origin !== 'UNVERIFIED' && (
                          <label>
                            <input type="checkbox" checked={draft.humanException ?? false}
                              onChange={e => updateClaim(lesson.id, claim, {humanException:e.target.checked})}/>
                            Cho phép ngoại lệ riêng cho nội dung này. Ghi lý do bên dưới.
                            Máy vẫn chưa xác minh. Ngoại lệ không mở khóa câu hỏi.
                          </label>
                        )}
                        <label>
                          {`Nguồn cho claim ${claim.blockId}`}
                          <input
                            aria-label={`Nguồn cho claim ${claim.blockId}`}
                            value={draft.sourceReference}
                            onChange={(e) => updateClaim(lesson.id, claim, { sourceReference: e.target.value })}
                          />
                        </label>
                        <label>
                          {`Trang cho claim ${claim.blockId}`}
                          <input
                            aria-label={`Trang cho claim ${claim.blockId}`}
                            value={draft.sourcePage}
                            onChange={(e) => updateClaim(lesson.id, claim, { sourcePage: e.target.value })}
                          />
                        </label>
                        <label>
                          {`Evidence trích dẫn cho claim ${claim.blockId}`}
                          <textarea
                            aria-label={`Evidence trích dẫn cho claim ${claim.blockId}`}
                            value={draft.sourceExcerpt}
                            onChange={(e) => updateClaim(lesson.id, claim, { sourceExcerpt: e.target.value })}
                          />
                        </label>
                        <label>
                          {`Ghi chú cho claim ${claim.blockId}`}
                          <textarea
                            aria-label={`Ghi chú cho claim ${claim.blockId}`}
                            value={draft.note}
                            onChange={(e) => updateClaim(lesson.id, claim, { note: e.target.value })}
                          />
                        </label>
                      </div>
                    );
                  })}
                </section>
              ))}
            </section>
            {!approved ? (
              <>
                <label>
                  Điểm tối đa của môn
                  <input
                    type="number"
                    min="1"
                    max="1000"
                    value={score}
                    onChange={(e) => setScore(+e.target.value)}
                  />
                </label>
                {rows.filter(r => r.quality?.state === 'BLOCKED' || (r.quality?.state === 'NEEDS_REVIEW' && !r.resolution))
                  .map(r => <p key={r.id}>Quay lại bước 4 để xử lý kiểm định · {r.title}</p>)}
                {needsCitationReview && <p role="alert">Cần lưu rà soát trích dẫn cho bài đã sửa trước khi duyệt.</p>}
                {needsClaimReview && <p role="alert">Cần evidence SUPPORTED riêng cho mọi claim/block trước khi duyệt hoặc xuất bản.</p>}
                <p>Duyệt sẽ khóa bản thiết kế, liên kết tài liệu và lưu bài ở dạng nháp.</p>
                <Button
                  disabled={needsCitationReview || needsClaimReview || reviewDirty || score <= 0 || score > 1000 || rows.some(r => r.quality?.state === 'BLOCKED' ||
                    (r.quality?.state === 'NEEDS_REVIEW' && !r.resolution))}
                  onClick={() => mutate(id + '/approve', { maxScore: score }, 4, 'Đang áp dụng…')}
                >
                  Phê duyệt và lưu bản nháp
                </Button>
              </>
            ) : (
              !flow.publishedAt && (
                <>
                  <p>Xuất bản sẽ công bố quy chế, chương trình và các bài học đã duyệt.</p>
                  {!canPublish && <p role="alert">Cần lưu rà soát nguồn quy chế và từng trích dẫn trước khi xuất bản.</p>}
                  <Button
                    disabled={!canPublish || reviewDirty}
                    onClick={() => {
                      if (window.confirm('Xác nhận xuất bản quy chế và chương trình này?'))
                        void mutate(id + '/publish', {}, 4, 'Đang xuất bản…');
                    }}
                  >
                    Xuất bản chương trình
                  </Button>
                </>
              )
            )}
          </>
        )}
      </fieldset>
    </div>
  );
}

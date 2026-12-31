import { useEffect, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { academicApi, getToken, request } from '../../lib/academicApi';
import { toUserMessage } from '../../lib/format';
import { Button } from '../../components/ui/primitives';
import { LessonPreview, ReviewPanel, type LessonReview } from '../../components/LessonPreview';
import { Setup } from './Setup';
import './blueprint.css';

const steps = ['Cấu hình', 'Tài liệu', 'Bản thiết kế AI', 'Rà soát thông minh', 'Duyệt và xuất bản'];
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
  schemaVersion?: number;
  kb?: string;
  skillProposals?: { name: string; objectives: string[] }[];
  skillPrerequisiteProposals?: SkillPrerequisiteProposal[];
  taxonomyStatus?: string;
  coverage?: CoverageItem[];
  claimEvidence?: ClaimEvidence[];
  originalTaxonomy?: { skillRelations?: { sourceSkill: string; targetSkill: string; relationType: string; evidence: string }[] };
  blocks?: { id: string; text?: string; editedText?: string | null; editedFigureContent?: string | null; payload?: Record<string, unknown> }[];
  matches?: { blockId: string; pdfPage: number; snippet: string }[];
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
  machineOutcome?: string | null;
  machineRationale?: string | null;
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
  academicGateStatus?: string;
  providerName?: string;
  modelName?: string;
  providerVersion?: string;
  confidence?: number | null;
  evidencePointers?: { kind: string; reference: string; pdfPage?: number | null; blockId?: string | null }[];
  reviewHistory?: { reviewedAt: string; reviewer?: string | null; decision: string; note?: string | null; origin: string; verificationStatus: string }[];
};
type ClassifiedDiagnostic = {
  raw: string;
  blockId?: string | null;
  kind: string;
  operationId?: string | null;
  stage?: string | null;
  machineResult?: string | null;
  machineOutcome?: string | null;
  evidence?: string | null;
  rationale?: string | null;
  isTechnical?: boolean;
};
type ReviewNoteItem = {
  kind: string;
  code: string;
  lessonId: string;
  lessonTitle: string;
  reference: string;
  message: string;
  blockId?: string | null;
  pdfPage?: number | null;
  blocking?: boolean;
  provenance?: string | null;
};
type ReviewExceptionItem = {
  kind: string;
  lessonId: string;
  lessonTitle: string;
  reference: string;
  category: string;
  reason: string;
  blockId?: string | null;
  sourceFile?: string | null;
  pdfPage?: number | null;
  excerpt?: string | null;
  claimText?: string | null;
  sourceReference?: string | null;
  relatedChecks?: string[];
  sourceId?: string | null;
  candidateBlockIds?: string[];
  disposition?: string | null;
  provenance?: string | null;
  exhaustedRecovery?: boolean;
  candidateRejection?: ClassifiedDiagnostic | null;
  evidenceNote?: string | null;
};
type ReviewSummaryData = {
  lessonCount: number;
  skillCount: number;
  uniqueReferenceCount: number;
  claimTotal: number;
  claimAutoChecked: number;
  claimResolved: number;
  claimNeedsReview: number;
  claimBlocking: number;
  citationTotal: number;
  citationAutoChecked: number;
  citationResolved: number;
  citationAccepted: number;
  citationNeedsReview: number;
  citationBlocking: number;
  nonSourceCount: number;
  unresolvedExceptionCount: number;
  blockingCount: number;
  regulationApplicable: boolean;
  regulationSatisfied: boolean;
  canApprove: boolean;
  canPublish: boolean;
  requiredHumanDecisionCount?: number;
  requiredHumanDecisionGroupCount?: number;
  advisoryCount?: number;
  advisoryGroupCount?: number;
  sourceCoverageGroupCount?: number;
  exceptions: ReviewExceptionItem[];
  exceptionGroups?: ReviewExceptionItem[];
  technicalFailures?: string[];
  candidateRejections?: ClassifiedDiagnostic[];
  optionalRecommendations?: ReviewNoteItem[];
  functionalRestrictions?: ReviewNoteItem[];
  metadataNotices?: ReviewNoteItem[];
  canResumeValidation?: boolean;
  resumeValidationReason?: string | null;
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
  paperName?: string;
  authority?: string;
  maxScore?: number;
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
  review?: ReviewSummaryData;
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
const chapterLessonLabel = (chapter: string, title: string, separator = ' / ') => {
  const normalize = (value: string) => value.normalize().trim().replace(/\s+/g, ' ').toLocaleLowerCase('vi');
  if (!chapter.trim() || normalize(chapter) === normalize(title)) return title;
  if (!title.trim()) return chapter;
  return `${chapter}${separator}${title}`;
};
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

// --- Review-by-exception classification (mirrors backend BlueprintReviewPolicy;
// backend summary in flow.review is authoritative when present) ---
const compactText = (value: string) => value.normalize().toLowerCase().replace(/\s+/g, '');
const hasAudit = (by?: string | null, at?: string | null, note?: string | null) =>
  !!by && !!at && !!note?.trim();
const isGeneratedPageId = (text: string, lesson: Lesson) =>
  /^pg_[0-9a-z]+$/i.test(text.trim()) || (text.trim() === (lesson.page ?? '').trim() && /^pg_/i.test((lesson.page ?? '').trim()));
const isFormulaLike = (text: string) => {
  const value = text.trim();
  if (!value || value.length > 200) return false;
  if (/(trang|page|pdf|sgk|sách|tài liệu|giáo trình|https?:\/\/|quyết định|điều\s*\d|chương\s*\d|bài\s*\d)/i.test(value)) return false;
  return /(=|\^|[²³√∑∫≤≥≠±×÷π∞⟂∥]|\\\(|\\\[|\$[^$]+\$)/.test(value);
};
const citationCategory = (lesson: Lesson, citation: CitationReview): string => {
  const text = citation.text.trim();
  if (isGeneratedPageId(text, lesson)) return 'NON_SOURCE';
  if (citation.status === 'VERIFIED' && hasAudit(citation.reviewedBy, citation.reviewedAt, citation.note) && citation.evidence?.trim()) return 'RESOLVED';
  if (citation.status === 'ACCEPTED_UNRESOLVED' && hasAudit(citation.reviewedBy, citation.reviewedAt, citation.note)) return 'ACCEPTED';
  if (isFormulaLike(text)) return 'NON_SOURCE';
  const compact = compactText(text);
  if (compact.length >= 8) {
    const snippets = [
      ...(lesson.matches ?? []).map((m) => m.snippet),
      ...((lesson.coverage ?? []).map((c) => c.excerpt))
    ];
    if (snippets.some((s) => { const c = compactText(s ?? ''); return c.length >= 8 && c === compact; })) return 'AUTO_CHECKED';
  }
  return 'NEEDS_REVIEW';
};
const claimCategory = (lesson: Lesson, claim: ClaimEvidence): string => {
  if (!claim.claimText.trim()) return 'BLOCKING';
  if (claim.machineResult === 'INCORRECT') return 'BLOCKING';
  if (claim.reviewerDecision === 'CONTRADICTED') return 'BLOCKING';
  const blockIssues = (lesson.quality?.issues ?? []).filter((i) => i.blockId === claim.blockId && i.severity === 'BLOCKER');
  if (blockIssues.length) return 'BLOCKING';
  const humanResolved = claim.academicGateStatus === 'EXCEPTION'
    || (claim.origin !== 'UNVERIFIED' && claim.reviewerDecision === 'SUPPORTED' && claim.verificationStatus === 'HUMAN_EXCEPTION'
      && hasAudit(claim.reviewedBy, claim.reviewedAt, claim.note)
      && claim.sourceReference?.trim() && claim.sourcePage?.trim() && claim.sourceExcerpt?.trim());
  if (humanResolved) return 'RESOLVED';
  const auto = claim.academicGateStatus === 'VERIFIED'
    || (claim.origin === 'SOURCE_EXACT' && (claim.evidencePointers ?? []).some((p) => ['PDF_PAGE', 'SOURCE_ANCHOR', 'LESSON_ANCHOR'].includes(p.kind)));
  if (auto) return 'AUTO_CHECKED';
  return 'NEEDS_REVIEW';
};
const regulationClaimsPattern = /(điểm chuẩn|chỉ tiêu tuyển sinh|quy chế tuyển sinh|phương thức tuyển sinh|điểm xét tuyển|điều kiện xét tuyển|tuyển sinh lớp|kỳ thi tuyển sinh)/i;
const localReviewSummary = (rows: Lesson[], applied: boolean, regulationSatisfiedByHuman: boolean): ReviewSummaryData => {
  const exceptions: ReviewExceptionItem[] = [];
  const coverageByKey = new Map<string, ReviewExceptionItem>();
  const references = new Set<string>();
  const skills = new Set<string>();
  let claimAuto = 0, claimResolved = 0, claimNeeds = 0, claimBlocking = 0, claimTotal = 0;
  let citationAuto = 0, citationResolved = 0, citationAccepted = 0, citationNeeds = 0, citationBlocking = 0, citationTotal = 0, nonSource = 0;
  for (const lesson of rows) {
    for (const skill of skillsFor(lesson)) if (skill.name.trim()) skills.add(`${lesson.domain}|${lesson.topic}|${skill.name.trim()}`);
    const missingStructure = [!lesson.domain.trim(), !lesson.topic.trim(),
      skillsFor(lesson).every((s) => !s.name.trim()),
      !lesson.objective?.trim() && skillsFor(lesson).every((s) => s.objectives.every((o) => !o.trim()))].some(Boolean);
    if (missingStructure) {
      exceptions.push({ kind: 'STRUCTURE', lessonId: lesson.id, lessonTitle: lesson.title, reference: lesson.title, category: 'BLOCKING', reason: 'Thiếu cấu trúc bắt buộc (mạch kiến thức, chủ đề, kỹ năng hoặc mục tiêu).', sourceFile: lesson.file });
    } else if ((lesson.schemaVersion ?? 0) > 0 && (lesson.taxonomyStatus !== 'APPROVED'
      || !(lesson as { taxonomyReviewedBy?: string }).taxonomyReviewedBy)) {
      exceptions.push({ kind: 'TAXONOMY', lessonId: lesson.id, lessonTitle: lesson.title, reference: lesson.title, category: 'NEEDS_REVIEW', reason: 'Taxonomy chưa có xác nhận riêng từng bài; quyết định này được bao hàm khi phê duyệt toàn chương trình.', sourceFile: lesson.file });
    }
    if ((lesson.skillPrerequisiteProposals ?? []).some((p) => p.status !== 'APPROVED')) {
      exceptions.push({ kind: 'PREREQUISITE', lessonId: lesson.id, lessonTitle: lesson.title, reference: lesson.title, category: 'NEEDS_REVIEW', reason: 'Còn đề xuất liên kết tiên quyết giữa kỹ năng chưa được xác nhận riêng.', sourceFile: lesson.file });
    }
    for (const item of lesson.coverage ?? []) {
      if (item.state === 'COVERED') continue;
      const category = item.state === 'BLOCKED' ? 'BLOCKING' : 'NEEDS_REVIEW';
      const candidate: ReviewExceptionItem = {
        kind: 'COVERAGE', lessonId: lesson.id, lessonTitle: lesson.title, reference: item.label, category,
        reason: category === 'BLOCKING' ? 'Mục độ phủ bị đánh giá mâu thuẫn hoặc sai so với nguồn.' : 'Mục độ phủ chưa được đánh giá đầy đủ ba chiều đối chiếu nguồn, giảng dạy và tính đúng học thuật.',
        pdfPage: item.pdfPage, excerpt: item.excerpt, sourceFile: lesson.file
      };
      const key = `${lesson.sourceId}|${item.pdfPage}|${item.label}|${item.excerpt}`;
      const existing = coverageByKey.get(key);
      if (!existing || (existing.category !== 'BLOCKING' && category === 'BLOCKING')) coverageByKey.set(key, candidate);
    }
    for (const claim of claimsFor(lesson)) {
      claimTotal++;
      const category = claimCategory(lesson, claim);
      if (category === 'AUTO_CHECKED') claimAuto++;
      else if (category === 'RESOLVED') claimResolved++;
      else if (category === 'BLOCKING') claimBlocking++;
      else claimNeeds++;
      if (category === 'NEEDS_REVIEW' || category === 'BLOCKING') {
        const pointer = (claim.evidencePointers ?? []).find((p) => p.pdfPage != null);
        exceptions.push({
          kind: 'CLAIM', lessonId: lesson.id, lessonTitle: lesson.title, reference: claim.blockId, category,
          reason: category === 'BLOCKING' ? 'Nội dung bị chặn học thuật; cần sửa hoặc tạo lại, không thể bỏ qua bằng ghi chú.' : 'Máy chưa xác lập được hỗ trợ ngữ nghĩa từ nguồn; cần đối chiếu với tài liệu gốc.',
          blockId: claim.blockId, sourceFile: lesson.file, pdfPage: pointer?.pdfPage ?? null,
          excerpt: ((pointer as unknown as { quote?: string })?.quote ?? claim.sourceExcerpt ?? null),
          claimText: claim.claimText, sourceReference: claim.sourceReference ?? lesson.file
        });
      }
    }
    for (const citation of citationsFor(lesson)) {
      const category = citationCategory(lesson, citation);
      if (category === 'NON_SOURCE') { nonSource++; continue; }
      citationTotal++;
      references.add(citation.text.trim());
      if (category === 'AUTO_CHECKED') citationAuto++;
      else if (category === 'RESOLVED') citationResolved++;
      else if (category === 'ACCEPTED') citationAccepted++;
      else if (category === 'BLOCKING') citationBlocking++;
      else citationNeeds++;
      if (category === 'NEEDS_REVIEW' || category === 'BLOCKING') {
        exceptions.push({ kind: 'CITATION', lessonId: lesson.id, lessonTitle: lesson.title, reference: citation.text, category, reason: 'Chưa đối chiếu được trích dẫn với đoạn nguồn. Mở tài liệu gốc để chọn bằng chứng hoặc ghi nhận ngoại lệ.', sourceFile: lesson.file, excerpt: citation.evidence });
      }
    }
    for (const issue of lesson.quality?.issues ?? []) {
      if (['CLAIM_EVIDENCE', 'CLAIM_PROVENANCE', 'CLAIM_VERIFICATION', 'TAXONOMY_UNRESOLVED', 'TAXONOMY_LEGACY_REVIEW', 'SKILL_PREREQUISITE_REVIEW', 'COVERAGE_ASSESSMENT'].includes(issue.code)) continue;
      if (issue.severity === 'BLOCKER') exceptions.push({ kind: 'QUALITY', lessonId: lesson.id, lessonTitle: lesson.title, reference: `${issue.blockId}/${issue.code}`, category: 'BLOCKING', reason: issue.evidence, blockId: issue.blockId, sourceFile: lesson.file });
      else if (issue.severity === 'REVIEW' && !lesson.resolution) exceptions.push({ kind: 'QUALITY', lessonId: lesson.id, lessonTitle: lesson.title, reference: `${issue.blockId}/${issue.code}`, category: 'NEEDS_REVIEW', reason: issue.evidence, blockId: issue.blockId, sourceFile: lesson.file });
    }
  }
  exceptions.push(...coverageByKey.values());
  const regulationApplicable = applied;
  const blocking = exceptions.filter((e) => e.category === 'BLOCKING');
  if (regulationApplicable && !regulationSatisfiedByHuman) {
    exceptions.push({ kind: 'REGULATION', lessonId: '', lessonTitle: '', reference: 'Nguồn quy chế', category: 'BLOCKING', reason: 'Chương trình có căn cứ quy chế áp dụng nhưng chưa có rà soát nguồn quy chế hợp lệ.' });
    blocking.push(exceptions[exceptions.length - 1]);
  }
  const advisory = new Set(['TAXONOMY', 'PREREQUISITE', 'COVERAGE']);
  const approvalBlockers = exceptions.filter((e) => e.category === 'BLOCKING' || (e.category === 'NEEDS_REVIEW' && !advisory.has(e.kind)));
  return {
    lessonCount: rows.length, skillCount: skills.size, uniqueReferenceCount: references.size,
    claimTotal, claimAutoChecked: claimAuto, claimResolved, claimNeedsReview: claimNeeds, claimBlocking,
    citationTotal, citationAutoChecked: citationAuto, citationResolved, citationAccepted,
    citationNeedsReview: citationNeeds, citationBlocking, nonSourceCount: nonSource,
    unresolvedExceptionCount: exceptions.length, blockingCount: blocking.length,
    regulationApplicable, regulationSatisfied: regulationSatisfiedByHuman,
    canApprove: rows.length > 0 && approvalBlockers.length === 0,
    canPublish: rows.length > 0 && approvalBlockers.length === 0 && citationAccepted === 0,
    requiredHumanDecisionCount: exceptions.length - exceptions.filter((e) => e.category === 'NEEDS_REVIEW' && advisory.has(e.kind)).length,
    advisoryCount: exceptions.filter((e) => e.category === 'NEEDS_REVIEW' && advisory.has(e.kind)).length,
    exceptions
  };
};
const categoryLabel = (category: string) => ({
  AUTO_CHECKED: 'Đã kiểm tra tự động',
  NEEDS_REVIEW: 'Cần rà soát',
  BLOCKING: 'Lỗi chặn',
  RESOLVED: 'Đã xử lý',
  ACCEPTED: 'Đã chấp nhận ngoại lệ',
  NON_SOURCE: 'Không phải tham chiếu nguồn'
}[category] ?? category);

type RuleSourceDraft = { sourceType: string; decision: string; evidence: string; note: string };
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
    case 'VALIDATING_ACADEMIC':
      return { stepIndex: 4, percent: 96, detail: 'Đang tự động đối chiếu nguồn, kiểm định nội dung và rà soát độ phủ…' };
    case 'CONTENT_RETRIEVED':
    case 'PERSISTED':
    case 'COMPLETED':
      return { stepIndex: 5, percent: 100, detail: 'Đã soạn xong toàn bộ bài học, đang lưu phiên bản vào hồ sơ…' };
    default:
      return { stepIndex: 0, percent: 10, detail: 'Bước 1/5: Đang khởi tạo tác vụ và gửi tài liệu sang DeepTutor…' };
  }
};

type WorkspaceTab = 'overview' | 'exceptions' | 'materials';
type ExceptionDraft = { note: string; evidence: string; sourceReference: string; sourcePage: string; sourceExcerpt: string };

function ReviewWorkspace(props: {
  flow: Flow;
  rows: Lesson[];
  review?: ReviewSummaryData;
  tab: WorkspaceTab;
  setTab: (tab: WorkspaceTab) => void;
  exceptionKey: string;
  selectException: (item: ReviewExceptionItem) => void;
  draft: ExceptionDraft;
  setDraft: (draft: ExceptionDraft) => void;
  submit: (item: ReviewExceptionItem, decision: 'ACCEPT' | 'VERIFY' | 'REJECT') => void;
  regenerate: (item: ReviewExceptionItem) => void;
  openSource: (lesson: Lesson, pdfPage: number | null) => void;
  sourcePreview: { url: string; page: number | null; file: string } | null;
  showResolved: boolean;
  setShowResolved: (show: boolean) => void;
  pickLesson: (lessonId: string) => void;
  goApprove: () => void;
  resumeValidation: () => void;
  resumePending: boolean;
}) {
  const { flow, rows, review, tab } = props;
  if (!review) return null;
  const keyOf = (item: ReviewExceptionItem) => `${item.kind}::${item.lessonId}::${item.blockId ?? ''}::${item.reference}`;
  const reviewGroups = review.exceptionGroups ?? review.exceptions;
  const sorted = [...reviewGroups].filter(e => props.showResolved ||
    e.category === 'BLOCKING' || !['TAXONOMY', 'PREREQUISITE', 'COVERAGE'].includes(e.kind)).sort((a, b) => {
    const rank = (e: ReviewExceptionItem) => e.category === 'BLOCKING' ? 0 : ['TAXONOMY', 'PREREQUISITE', 'COVERAGE'].includes(e.kind) ? 2 : 1;
    return rank(a) - rank(b) || a.kind.localeCompare(b.kind) || a.lessonTitle.localeCompare(b.lessonTitle);
  });
  const kindLabel = (kind: string) => ({
    TAXONOMY: 'Taxonomy', COVERAGE: 'Độ phủ', PREREQUISITE: 'Tiên quyết', CLAIM: 'Nội dung',
    CITATION: 'Trích dẫn', QUALITY: 'Kiểm định', STRUCTURE: 'Cấu trúc', REGULATION: 'Quy chế',
    SOURCE_COVERAGE: 'Nghĩa vụ nguồn'
  }[kind] ?? kind);
  const dispositionLabel = (item: ReviewExceptionItem) => ({
    INTERNAL_ILLUSTRATION: 'Hình minh họa nội bộ',
    RENDER_SECURITY_DEFECT: 'Lỗi hiển thị / bảo mật',
    FUNCTIONAL_RESTRICTION: 'Hạn chế chức năng bắt buộc',
    METADATA: 'Metadata nguồn',
    ADVISORY: 'Lưu ý bao hàm'
  }[item.disposition ?? ''] ?? (item.exhaustedRecovery ? 'Đã thử tự sửa — chờ quyết định' : ''));
  const functionalRestrictions = review.functionalRestrictions ?? [];
  const optionalRecommendations = review.optionalRecommendations ?? [];
  const metadataNotices = review.metadataNotices ?? [];
  const canResumeFromBackend = review.canResumeValidation;
  const shouldShowHeaderResume = !review.technicalFailures?.length && !flow.approvedAt && !flow.publishedAt && (
    canResumeFromBackend !== undefined
      ? canResumeFromBackend
      : (review.claimNeedsReview > 0 || review.exceptions.some((e) => e.kind === 'QUALITY' && e.reference.endsWith('/FOREIGN_SCRIPT')))
  );
  const selected = sorted.find((item) => keyOf(item) === props.exceptionKey);
  const selectedLesson = selected ? rows.find((r) => r.id === selected.lessonId) : undefined;
  const documentSource = selected?.sourceId ? rows.find((r) => r.sourceId === selected.sourceId) : undefined;
  const documentCandidates = selected && !selectedLesson
    ? rows.filter((r) => r.sourceId === selected.sourceId).flatMap((lesson) =>
      (lesson.blocks ?? []).filter((block) => selected.candidateBlockIds?.includes(`${lesson.page}/${block.id}`))
        .map((block) => ({ lesson, block }))).slice(0, 12)
    : [];
  const selectedClaim = selected?.kind === 'CLAIM' && selectedLesson
    ? claimsFor(selectedLesson).find((c) => c.blockId === selected.blockId) : undefined;
  const selectedBlock = selectedClaim
    ? selectedLesson?.blocks?.find((b) => b.id === selectedClaim.blockId) : undefined;
  const checkedClaims = review.claimAutoChecked + review.claimResolved;
  const percent = review.claimTotal > 0 ? Math.round((checkedClaims / review.claimTotal) * 100) : 0;
  const advisoryKinds = ['TAXONOMY', 'PREREQUISITE', 'COVERAGE'];
  const advisoryGroupCount = review.advisoryGroupCount ??
    reviewGroups.filter((e) => e.category === 'NEEDS_REVIEW' && advisoryKinds.includes(e.kind)).length;
  const sourceCoverageGroupCount = review.sourceCoverageGroupCount ??
    reviewGroups.filter((e) => e.kind === 'SOURCE_COVERAGE').length;
  const requiredDecisions = review.sourceCoverageGroupCount !== undefined &&
    review.requiredHumanDecisionGroupCount !== undefined
    ? review.requiredHumanDecisionGroupCount
    : reviewGroups.filter((e) => e.category === 'BLOCKING' ||
      (e.category === 'NEEDS_REVIEW' && !advisoryKinds.includes(e.kind) && e.kind !== 'SOURCE_COVERAGE')).length;
  const manualResolved: string[] = [];
  for (const lesson of rows) {
    for (const claim of claimsFor(lesson)) {
      if (claimCategory(lesson, claim) === 'RESOLVED') manualResolved.push(`${lesson.title} · khối ${claim.blockId}: ngoại lệ được chấp nhận bởi ${claim.reviewedBy ?? ''}${claim.reviewedAt ? ` · ${new Date(claim.reviewedAt).toLocaleString('vi-VN')}` : ''}`);
    }
    for (const citation of citationsFor(lesson)) {
      const category = citationCategory(lesson, citation);
      if (category === 'RESOLVED' || category === 'ACCEPTED') manualResolved.push(`${lesson.title} · trích dẫn “${citation.text}”: ${categoryLabel(category)}${citation.reviewedBy ? ` bởi ${citation.reviewedBy}` : ''}`);
    }
  }
  const excerptFor = (item: ReviewExceptionItem) => {
    if (item.excerpt) return item.excerpt;
    const lesson = rows.find((r) => r.id === item.lessonId);
    if (!lesson) return null;
    const match = (lesson.matches ?? []).find((m) => m.blockId === item.blockId)
      ?? (item.pdfPage ? (lesson.matches ?? []).find((m) => m.pdfPage === item.pdfPage) : undefined);
    if (match) return match.snippet;
    const coverage = (lesson.coverage ?? []).find((c) => item.pdfPage != null && c.pdfPage === item.pdfPage);
    return coverage?.excerpt ?? null;
  };

  return (
    <section aria-label="Rà soát học thuật thông minh">
      {!!review.technicalFailures?.length && <div role="alert">Kiểm định tự động gặp {review.technicalFailures.length} lỗi kỹ thuật. Hệ thống cần xử lý trước khi phê duyệt; bạn không cần tải lại PDF hoặc tự xác minh học thuật cho lỗi này.
        <div className="bp-actions">
          <Button variant="secondary" disabled={props.resumePending || !!flow.approvedAt || !!flow.publishedAt}
            onClick={() => props.resumeValidation()}>Tiếp tục kiểm định tự động</Button>
        </div>
        <details><summary>Xem chẩn đoán hệ thống</summary>{review.technicalFailures.map((failure, i) => <p key={i}>{failure}</p>)}</details>
      </div>}
      <div className="bp-bar">
        <div>
          <h2>{flow.exam} · {flow.subject} lớp {flow.grade} · {flow.academicYear}</h2>
          <small>Phiên bản {flow.revision} · {status(flow)}</small>
        </div>
        <div className="bp-actions">
          {shouldShowHeaderResume && (
              <Button variant="secondary" disabled={props.resumePending}
                onClick={() => props.resumeValidation()}>Tiếp tục kiểm định tự động</Button>
          )}
          <Button variant="secondary" onClick={() => props.setTab('materials')}>Xem học liệu</Button>
          <Button onClick={props.goApprove}>Phê duyệt chương trình</Button>
        </div>
      </div>
      {canResumeFromBackend === false && !flow.approvedAt && !flow.publishedAt && review.resumeValidationReason && (
        <p className="bp-muted-note" role="note">{review.resumeValidationReason}</p>
      )}
      <p>
        {review.lessonCount} bài học · {review.skillCount} kỹ năng · {review.uniqueReferenceCount} tham chiếu duy nhất ·{' '}
        Nội dung tự kiểm định {review.claimAutoChecked} · Trích dẫn khớp nguồn {review.citationAutoChecked} · Cần rà soát {review.claimNeedsReview + review.citationNeedsReview} ·{' '}
        Lỗi kỹ thuật {review.technicalFailures?.length ?? 0} ·{' '}
        Lỗi chặn {review.exceptions.filter((e) => e.category === 'BLOCKING').length} ·{' '}
        Đã xử lý thủ công {review.claimResolved + review.citationResolved + review.citationAccepted} ·{' '}
        Quyết định học thuật cần người duyệt: {requiredDecisions} nhóm · Nghĩa vụ nguồn chờ kiểm định: {sourceCoverageGroupCount} nhóm · Lưu ý không chặn phê duyệt: {advisoryGroupCount} nhóm
        {(functionalRestrictions.length > 0 || optionalRecommendations.length > 0 || metadataNotices.length > 0) && (
          <> · Hạn chế bảo mật/chức năng: {functionalRestrictions.length} · Khuyến nghị tùy chọn: {optionalRecommendations.length} · Metadata nguồn/liên kết cũ: {metadataNotices.length}</>
        )}
      </p>
      <div className="bp-progress-track" role="progressbar" aria-label="Tiến độ kiểm định nội dung" aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
        <div className="bp-progress-fill" style={{ width: `${percent}%` }} />
      </div>
      <small>{checkedClaims}/{review.claimTotal} nội dung đã kiểm định hoặc có quyết định ({percent}%) · {review.citationAutoChecked + review.citationResolved}/{review.citationTotal} trích dẫn đã đối chiếu nguồn (không chứng minh nội dung){review.nonSourceCount > 0 ? ` · ${review.nonSourceCount} chuỗi không phải tham chiếu nguồn (mã trang AI/công thức) được xếp riêng` : ''}</small>
      <nav aria-label="Mục rà soát" className="bp-tabs">
        <button aria-current={tab === 'overview' ? 'page' : undefined} onClick={() => props.setTab('overview')}>Tổng quan</button>
        <button aria-current={tab === 'exceptions' ? 'page' : undefined} onClick={() => props.setTab('exceptions')}>
          Cần rà soát ({review.unresolvedExceptionCount} phát hiện)
        </button>
        <button aria-current={tab === 'materials' ? 'page' : undefined} onClick={() => props.setTab('materials')}>Học liệu</button>
      </nav>

      {tab === 'overview' && (
        <div>
          <section>
            <h3>Cấu trúc và độ phủ</h3>
            <p>{review.exceptions.filter((e) => e.kind === 'STRUCTURE').length === 0
              ? 'Mọi bài học có đủ mạch kiến thức, chủ đề, kỹ năng và mục tiêu.'
              : `${review.exceptions.filter((e) => e.kind === 'STRUCTURE').length} bài còn thiếu cấu trúc bắt buộc.`}</p>
            <p>{review.exceptions.filter((e) => e.kind === 'COVERAGE').length === 0
              ? 'Không có lưu ý độ phủ bổ sung trong dữ liệu đã lưu.'
              : `Có ${review.exceptions.filter((e) => e.kind === 'COVERAGE').length} lưu ý độ phủ bổ sung.`}</p>
            <p>Còn {review.exceptions.filter((e) => e.kind === 'SOURCE_COVERAGE').length} nghĩa vụ nguồn bắt buộc chưa được xác minh đầy đủ.</p>
            <div className="bp-actions">
              <Button variant="secondary" onClick={() => props.setTab('exceptions')}>Xem các ngoại lệ</Button>
              <Button variant="secondary" onClick={() => props.setTab('materials')}>Xem học liệu</Button>
            </div>
          </section>
          <section>
            <h3>Trạng thái bằng chứng</h3>
            <p>Nội dung/khối: {review.claimTotal} mục · tự động đạt {review.claimAutoChecked} · đã xử lý thủ công {review.claimResolved} · cần rà soát {review.claimNeedsReview} · chặn {review.claimBlocking}.</p>
            <p>Trích dẫn nguồn: {review.citationTotal} mục · tự động đạt {review.citationAutoChecked} · đã xác minh thủ công {review.citationResolved} · chấp nhận ngoại lệ {review.citationAccepted} · cần rà soát {review.citationNeedsReview}.</p>
            {review.citationNeedsReview > 0 && <p>Trích dẫn chưa xác minh: {review.citationNeedsReview}</p>}
          </section>
          <section>
            <h3>Quy chế áp dụng</h3>
            {!review.regulationApplicable ? (
              <p>Chương trình không phát sinh căn cứ quy chế tuyển sinh/kỳ thi chính thức trong nội dung đã sinh nên không yêu cầu rà soát quy chế.</p>
            ) : review.regulationSatisfied ? (
              <p>Đã có rà soát nguồn quy chế hợp lệ.</p>
            ) : (
              <p>Chưa có rà soát nguồn quy chế hợp lệ. <Button variant="secondary" onClick={props.goApprove}>Mở bước phê duyệt để rà soát quy chế</Button></p>
            )}
          </section>
          <section>
            <h3>Bài học từ lớn đến nhỏ cần chú ý</h3>
            {rows.map((lesson) => {
              const count = review.exceptions.filter((e) => e.lessonId === lesson.id).length;
              return (
                <button key={lesson.id} className="bp-result" onClick={() => props.pickLesson(lesson.id)}>
                  {chapterLessonLabel(lesson.title, lesson.chapter, ' · ')}{count > 0 ? ` · còn ${count} ngoại lệ` : ' · không có ngoại lệ gắn trực tiếp'}
                </button>
              );
            })}
          </section>
        </div>
      )}

      {tab === 'exceptions' && (
        <div>
          {sorted.length === 0 ? (
            <section>
              <h3>Không còn ngoại lệ cần xử lý</h3>
              <p>{review.technicalFailures?.length
                ? 'Không có quyết định học thuật trong hàng đợi; hệ thống vẫn phải xử lý các lỗi kỹ thuật trước khi phê duyệt.'
                : 'Không có ngoại lệ học thuật trong hàng đợi. Bạn có thể xem lại học liệu hoặc chuyển sang phê duyệt chương trình.'}</p>
            </section>
          ) : (
            <section>
              <h3>Hàng đợi ngoại lệ</h3>
              <p>Hàng đợi gom {review.unresolvedExceptionCount} phát hiện thành các nhóm theo block hoặc nghĩa vụ nguồn: {requiredDecisions} nhóm cần quyết định học thuật, {sourceCoverageGroupCount} nhóm chờ kiểm định độ phủ nguồn tự động; {advisoryGroupCount} nhóm taxonomy/coverage không chặn phê duyệt.</p>
              {sorted.map((item, idx) => {
                const groupKey = `${item.kind} ${item.category}`;
                const groupCount = sorted.filter((x) => `${x.kind} ${x.category}` === groupKey).length;
                const firstOfGroup = sorted.findIndex((x) => `${x.kind} ${x.category}` === groupKey) === idx;
                return (
                  <div key={keyOf(item)}>
                    {groupCount > 1 && firstOfGroup && (
                      <p><strong>Nhóm cùng nguyên nhân: {kindLabel(item.kind)} · {categoryLabel(item.category)} ×{groupCount}</strong></p>
                    )}
                    <button
                      className={`bp-result bp-exception ${keyOf(item) === props.exceptionKey ? 'is-selected' : ''}`}
                      aria-pressed={keyOf(item) === props.exceptionKey}
                      onClick={() => props.selectException(item)}
                    >
                      <strong>{categoryLabel(item.category)}</strong> · {item.lessonTitle || 'Chương trình'} · {item.reference}
                      {dispositionLabel(item) && <span className="bp-chip">{dispositionLabel(item)}</span>}
                      <br /><small>{item.reason}</small>
                    </button>
                  </div>
                );
              })}
            </section>
          )}
          {selected && !selectedLesson && (selected.kind === 'SOURCE_COVERAGE' || selected.kind === 'COVERAGE') && (
            <section aria-label="Chi tiết ngoại lệ cấp tài liệu">
              <h3>Đối chiếu nghĩa vụ tài liệu</h3>
              <p><strong>{selected.sourceFile}</strong>{selected.pdfPage != null ? ` · PDF trang ${selected.pdfPage}` : ''}</p>
              {selected.excerpt && <blockquote>{selected.excerpt}</blockquote>}
              {documentSource && <Button variant="secondary" onClick={() => props.openSource(documentSource, selected.pdfPage ?? null)}>
                Mở tài liệu gốc{selected.pdfPage != null ? ` tại trang ${selected.pdfPage}` : ''}
              </Button>}
              <p>{selected.reason}</p>
              {selected.kind === 'SOURCE_COVERAGE' && <p role="note">
                Đây là nghĩa vụ kiểm định độ phủ nguồn, không phải quyết định chấp nhận thủ công. Nút “Tiếp tục kiểm định tự động” có thể gọi bộ kiểm định; chỉ chạy khi có checkpoint và ngân sách provider được phê duyệt.
              </p>}
              <p>Khối ứng viên dưới đây chỉ gợi ý vị trí đối chiếu, chưa chứng minh độ phủ hoặc tính đúng.</p>
              {documentCandidates.map(({ lesson, block }) => <section key={`${lesson.id}/${block.id}`}>
                <h4>{lesson.title} · {block.id}</h4>
                <LessonPreview blocks={[block]} />
              </section>)}
              {documentCandidates.length === 0 && <p>Chưa xác định được khối ứng viên.</p>}
            </section>
          )}
          {selected && selectedLesson && (
            <section aria-label="Chi tiết ngoại lệ">
              <h3>Đối chiếu tài liệu nguồn và nội dung đã sinh</h3>
              <div className="bp-compare">
                <div className="bp-pane">
                  <h4>Tài liệu nguồn</h4>
                  <p><strong>{selected.sourceFile ?? selectedLesson.file}</strong></p>
                  {selected.pdfPage != null ? (
                    <p>Trang PDF gốc: {selected.pdfPage}</p>
                  ) : /^pg_/i.test(selectedLesson.page ?? '') ? (
                    <p>Trang PDF gốc: chưa xác định · Mã trang AI tạo: {selectedLesson.page} (không phải trang PDF)</p>
                  ) : (
                    <p>Trang PDF gốc: chưa xác định</p>
                  )}
                  {excerptFor(selected) ? (
                    <blockquote>{excerptFor(selected)}</blockquote>
                  ) : (
                    <p>Chưa có đoạn nguồn đối chiếu cho mục này. Hãy mở tài liệu gốc để chọn trang và đoạn bằng chứng, hoặc để ngoại lệ ở trạng thái chưa xử lý.</p>
                  )}
                  {(selected.sourceFile ?? selectedLesson.file)?.toLowerCase().endsWith('.pdf') && (
                    <Button variant="secondary" onClick={() => props.openSource(selectedLesson!, selected.pdfPage ?? null)}>
                      Mở tài liệu gốc{selected.pdfPage != null ? ` tại trang ${selected.pdfPage}` : ''}
                    </Button>
                  )}
                  {props.sourcePreview && (
                    <div className="bp-source-preview">
                      <small>{props.sourcePreview.file}{props.sourcePreview.page != null ? ` · trang PDF ${props.sourcePreview.page}` : ''}</small>
                      {props.sourcePreview.file.toLowerCase().endsWith('.pdf')
                        ? <iframe title="Tài liệu nguồn" src={`${props.sourcePreview.url}#page=${props.sourcePreview.page ?? 1}`} />
                        : props.sourcePreview.file.match(/\.(png|jpe?g)$/i)
                          ? <img src={props.sourcePreview.url} alt={props.sourcePreview.file} />
                          : <p>Định dạng này không xem trực tiếp trong trình duyệt tại đây; hãy tải xuống từ mục Tài liệu gốc.</p>}
                    </div>
                  )}
                </div>
                <div className="bp-pane">
                  <h4>Nội dung đã sinh</h4>
                  <p><strong>{selectedLesson.title}</strong> · {categoryLabel(selected.category)}</p>
                  {selectedBlock ? (
                    <LessonPreview body={selectedLesson.body} blocks={[selectedBlock]} />
                  ) : selectedClaim ? (
                    <p>{selectedClaim.claimText}</p>
                  ) : (
                    <p>{selected.reference}</p>
                  )}
                  <p><small>Lý do xếp ngoại lệ: {selected.reason}</small></p>
                  {selected.evidenceNote && (
                    <p role="note" className="bp-info-note">{selected.evidenceNote}</p>
                  )}
                  {(selected.relatedChecks?.length ?? 0) > 1 && <details><summary>Các kiểm tra trong nhóm ({selected.relatedChecks!.length})</summary>
                    {selected.relatedChecks!.map((check, i) => <p key={i}>{check}</p>)}
                  </details>}
                  {selectedClaim && (
                    <p><small>
                      Kiểm tra máy: {selectedClaim.machineResult}{selectedClaim.machineOutcome ? ` (${selectedClaim.machineOutcome})` : ''} · Nguồn gốc: {selectedClaim.origin} · Xác minh: {selectedClaim.verificationStatus || 'UNREVIEWED'}
                      {(selectedClaim.evidencePointers ?? []).length > 0 ? ` · Bằng chứng: ${selectedClaim.evidencePointers!.map((p) => `${p.kind} ${p.reference}${p.pdfPage ? ` (PDF trang ${p.pdfPage})` : ''}`).join('; ')}` : ''}
                    </small></p>
                  )}
                  {selectedClaim?.machineRationale && (
                    <details open><summary>Nhận định của bộ kiểm định độc lập</summary>
                      <p>{selectedClaim.machineRationale}</p>
                    </details>
                  )}
                  {selected.candidateRejection && (
                    <details><summary>Vì sao không thể tự động sửa (lần thử trước)</summary>
                      <p><small>
                        Phân loại: {selected.candidateRejection.kind}
                        {selected.candidateRejection.stage ? ` · Giai đoạn: ${selected.candidateRejection.stage}` : ''}
                        {selected.candidateRejection.operationId ? ` · Mã thao tác: ${selected.candidateRejection.operationId}` : ''}
                        {selected.candidateRejection.machineResult ? ` · Kết quả ứng viên: ${selected.candidateRejection.machineResult}` : ''}
                        {selected.candidateRejection.machineOutcome ? ` (${selected.candidateRejection.machineOutcome})` : ''}
                      </small></p>
                      {selected.candidateRejection.evidence && <p><small>Bằng chứng ứng viên: {selected.candidateRejection.evidence}</small></p>}
                      {selected.candidateRejection.rationale && <p>{selected.candidateRejection.rationale}</p>}
                    </details>
                  )}
                </div>
              </div>

              <div className="bp-fields">
                <label>Ghi chú / lý do quyết định
                  <textarea rows={3} value={props.draft.note} onChange={(e) => props.setDraft({ ...props.draft, note: e.target.value })} placeholder="Bắt buộc khi trả lại, chấp nhận ngoại lệ hoặc xác nhận thủ công" />
                </label>
                {selected.kind === 'CLAIM' && (
                  <>
                    <label>Nguồn bằng chứng
                      <input value={props.draft.sourceReference} onChange={(e) => props.setDraft({ ...props.draft, sourceReference: e.target.value })} />
                    </label>
                    <label>Trang nguồn (trang PDF gốc)
                      <input value={props.draft.sourcePage} onChange={(e) => props.setDraft({ ...props.draft, sourcePage: e.target.value })} />
                    </label>
                    <label className="bp-wide">Đoạn trích bằng chứng
                      <textarea rows={3} value={props.draft.sourceExcerpt} onChange={(e) => props.setDraft({ ...props.draft, sourceExcerpt: e.target.value })} />
                    </label>
                  </>
                )}
                {selected.kind === 'CITATION' && (
                  <label className="bp-wide">Bằng chứng đối chiếu
                    <input value={props.draft.evidence} onChange={(e) => props.setDraft({ ...props.draft, evidence: e.target.value })} placeholder="URL, trang PDF gốc hoặc thông tin đối chiếu" />
                  </label>
                )}
              </div>
              <div className="bp-actions">
                {selected.kind === 'CLAIM' && selected.category !== 'BLOCKING' && (
                  <Button disabled={!props.draft.note.trim() || !props.draft.sourceReference.trim() || !props.draft.sourcePage.trim() || !props.draft.sourceExcerpt.trim()}
                    onClick={() => props.submit(selected, 'ACCEPT')}>
                    Chấp nhận kèm căn cứ
                  </Button>
                )}
                {selected.kind === 'CITATION' && (
                  <>
                    <Button disabled={!props.draft.note.trim() || !props.draft.evidence.trim()} onClick={() => props.submit(selected, 'VERIFY')}>
                      Xác nhận đã đối chiếu
                    </Button>
                    <Button variant="secondary" disabled={!props.draft.note.trim()} onClick={() => props.submit(selected, 'ACCEPT')}>
                      Chấp nhận chưa xác minh
                    </Button>
                  </>
                )}
                {selected.kind === 'CLAIM' && (
                  <Button variant="danger" disabled={!props.draft.note.trim()} onClick={() => props.submit(selected, 'REJECT')}>
                    Trả lại để sửa
                  </Button>
                )}
                {selectedLesson && (
                  <Button variant="secondary" onClick={() => props.pickLesson(selectedLesson.id)}>Sửa nội dung</Button>
                )}
                {selectedLesson && selected.kind !== 'CITATION' && (
                  <Button variant="secondary" onClick={() => props.regenerate(selected)}>Yêu cầu tạo lại</Button>
                )}
              </div>
              {selected.category === 'BLOCKING' && (
                <p role="alert">Mục này bị chặn học thuật: ghi chú không thể biến nó thành đạt. Hãy sửa nội dung, tạo lại khối/bài liên quan, hoặc bổ sung bằng chứng nguồn thật rồi rà soát lại.</p>
              )}
            </section>
          )}
          {functionalRestrictions.length > 0 && (
            <details>
              <summary>Hạn chế chức năng và bảo mật ({functionalRestrictions.length})</summary>
              <p>Các hạn chế bảo mật tùy chọn không phải lỗi học thuật và không tự động bật thực thi mã HTML/JS.</p>
              <ul>{functionalRestrictions.map((note, i) => (
                <li key={`${note.reference}-${i}`}>
                  <strong>{note.blocking ? 'Chặn chức năng' : 'Tùy chọn / đã tắt bảo mật'}</strong> · {note.lessonTitle} · {note.reference}: {note.message}
                </li>
              ))}</ul>
            </details>
          )}
          {optionalRecommendations.length > 0 && (
            <details>
              <summary>Khuyến nghị tùy chọn ({optionalRecommendations.length})</summary>
              <p>Các gợi ý này không chặn phê duyệt và được giữ riêng khỏi hàng đợi quyết định bắt buộc.</p>
              <ul>{optionalRecommendations.map((note, i) => (
                <li key={`${note.reference}-${i}`}>
                  {note.lessonTitle} · {note.reference}: {note.message}
                </li>
              ))}</ul>
            </details>
          )}
          {metadataNotices.length > 0 && (
            <details>
              <summary>Metadata nguồn và liên kết cũ hết hiệu lực ({metadataNotices.length})</summary>
              <p>Các mục nguồn không bắt buộc; bằng chứng cũ đã stale vẫn bị coi là không hợp lệ và không làm giả xác minh.</p>
              <ul>{metadataNotices.map((note, i) => (
                <li key={`${note.reference}-${i}`}>
                  {note.code}{note.pdfPage != null ? ` · PDF trang ${note.pdfPage}` : ''} · {note.reference}: {note.message}
                </li>
              ))}</ul>
            </details>
          )}
          <section>
            <button className="bp-result" aria-expanded={props.showResolved} onClick={() => props.setShowResolved(!props.showResolved)}>
              {props.showResolved ? 'Ẩn' : 'Hiện'} lưu ý không chặn phê duyệt ({advisoryGroupCount} nhóm) và quyết định đã lưu ({manualResolved.length})
            </button>
            {props.showResolved && (
              <>
                <p>Các lưu ý không chặn phê duyệt đang hiển thị trong hàng đợi phía trên.</p>
                {manualResolved.length
                  ? <ul>{manualResolved.map((line, i) => <li key={i}>{line}</li>)}</ul>
                  : <p>Chưa có quyết định thủ công nào được lưu.</p>}
              </>
            )}
          </section>
        </div>
      )}
    </section>
  );
}

export function BlueprintPage() {
  const admission = new URLSearchParams(window.location.search).get('admission');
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
  const validationResumeInFlight = useRef(false);
  const validationResumeKey = useRef('');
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
  const [ruleSourceDirty, setRuleSourceDirty] = useState(false);
  const [reviewTab, setReviewTab] = useState<'overview' | 'exceptions' | 'materials'>('exceptions');
  const [exceptionKey, setExceptionKey] = useState('');
  const [exceptionDraft, setExceptionDraft] = useState({ note: '', evidence: '', sourceReference: '', sourcePage: '', sourceExcerpt: '' });
  const [sourcePreview, setSourcePreview] = useState<{ url: string; page: number | null; file: string } | null>(null);
  const [showResolved, setShowResolved] = useState(false);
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
    refetchIntervalInBackground: true,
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
  const reviewDirty = ruleSourceDirty;
  const sourceReviewed = !!flow?.blueprintSourceReviewedBy && !!flow.blueprintSourceReviewedAt &&
    !!flow.blueprintSourceReviewNote?.trim() && ['VERIFIED', 'ACCEPTED_UNRESOLVED'].includes(flow.blueprintSourceDecision ?? '');
  // Regulation applicability is derived from the declared source reference and
  // actual regulatory claims in content, never from the subject name alone.
  const regulationApplicable = !!flow?.sourceReference?.trim() || rows.some((lesson) =>
    regulationClaimsPattern.test(`${lesson.body}\n${(lesson.blocks ?? []).map((b) => b.editedText ?? b.text ?? '').join('\n')}`));
  const effectiveReview: ReviewSummaryData | undefined = flow
    ? (flow.review ?? localReviewSummary(rows, regulationApplicable, sourceReviewed))
    : undefined;
  const canApproveProgram = !!effectiveReview?.canApprove;
  const canPublish = !!effectiveReview?.canPublish;
  const max = flow?.revision ? 4 : id ? 1 : 0;

  useEffect(() => {
    if (!flow || initialStepApplied.current || flow.id !== initialFlowId.current) return;
    initialStepApplied.current = true;
    if (flow.maxScore) setScore(flow.maxScore);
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
    setRuleSourceDirty(false);
    setExceptionKey('');
    setSourcePreview(null);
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
    setRuleSourceDirty(false);
    setExceptionKey('');
    setReviewTab('exceptions');
    setSourcePreview(null);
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
  const canSaveRuleSource = !!ruleSourceDraft.decision && !!ruleSourceDraft.note.trim() &&
    (ruleSourceDraft.decision !== 'VERIFIED' ||
      ['OFFICIAL_DOCUMENT', 'OFFICIAL_URL'].includes(ruleSourceDraft.sourceType) && !!ruleSourceDraft.evidence.trim());

  function saveRuleSourceReview() {
    if (!flow) return;
    return run('Đang lưu rà soát nguồn quy chế…', async () => {
      await post(id + '/rule-source/review', { revision: flow.revision, ...ruleSourceDraft });
      await cache.invalidateQueries({ queryKey: ['flow', id] });
      setRuleSourceDirty(false);
    });
  }

  const exceptionKeyOf = (item: ReviewExceptionItem) =>
    `${item.kind}::${item.lessonId}::${item.blockId ?? ''}::${item.reference}`;
  function selectException(item: ReviewExceptionItem) {
    if (item.kind === 'REGULATION') { go(4); return; }
    setExceptionKey(exceptionKeyOf(item));
    const lesson = rows.find((r) => r.id === item.lessonId);
    const claim = item.kind === 'CLAIM' ? claimsFor(lesson!).find((c) => c.blockId === item.blockId) : undefined;
    const citation = item.kind === 'CITATION' ? citationsFor(lesson!).find((c) => c.text === item.reference) : undefined;
    const pointer = claim?.evidencePointers?.find((p) => p.pdfPage != null);
    setExceptionDraft({
      note: claim?.note ?? citation?.note ?? '',
      evidence: citation?.evidence ?? '',
      sourceReference: claim?.sourceReference ?? item.sourceReference ?? lesson?.file ?? '',
      sourcePage: claim?.sourcePage ?? (pointer?.pdfPage ? String(pointer.pdfPage) : item.pdfPage ? String(item.pdfPage) : ''),
      sourceExcerpt: claim?.sourceExcerpt ?? item.excerpt ?? ''
    });
    setSourcePreview(null);
  }
  function submitException(item: ReviewExceptionItem, decision: 'ACCEPT' | 'VERIFY' | 'REJECT') {
    if (!flow) return;
    return run('Đang lưu quyết định rà soát…', async () => {
      await post(id + '/exceptions/review', {
        revision: flow.revision,
        lessonId: item.lessonId,
        kind: item.kind,
        blockId: item.blockId ?? null,
        citationText: item.kind === 'CITATION' ? item.reference : null,
        decision,
        sourceReference: exceptionDraft.sourceReference || null,
        sourcePage: exceptionDraft.sourcePage || null,
        sourceExcerpt: exceptionDraft.sourceExcerpt || null,
        evidence: exceptionDraft.evidence || null,
        note: exceptionDraft.note || null
      });
      await cache.invalidateQueries({ queryKey: ['flow', id] });
      setExceptionKey('');
    });
  }
  function resumeValidation() {
    if (!flow || validationResumeInFlight.current) return;
    validationResumeInFlight.current = true;
    if (!validationResumeKey.current) {
      validationResumeKey.current = `validation-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
    }
    const key = validationResumeKey.current;
    const revision = flow.revision;
    void run('Đang tiếp tục kiểm định tự động…', async () => {
      await post(id + '/academic-validation/resume', { revision, idempotencyKey: key });
      validationResumeKey.current = '';
      await cache.invalidateQueries({ queryKey: ['flow', id] });
      await cache.invalidateQueries({ queryKey: ['flow-generation-jobs', id] });
    }).finally(() => { validationResumeInFlight.current = false; });
  }

  function regenerateLesson(item: ReviewExceptionItem) {
    const lesson = rows.find((r) => r.id === item.lessonId);
    if (!lesson || !flow) return;
    const feedbackText = exceptionDraft.note.trim()
      || `Sửa nội dung có ngoại lệ (${item.reference}): ${item.reason}`;
    mutate(id + '/revisions', { target: lesson.id, feedback: feedbackText }, 3, 'Đang viết lại bài đã chọn…');
  }
  async function openSourcePreview(lesson: Lesson, pdfPage: number | null) {
    if (!lesson.sourceId) return;
    await run('Đang mở tài liệu gốc…', async () => {
      const response = await fetch(`${base}${id}/sources/${lesson.sourceId}/content`, {
        headers: getToken() ? { Authorization: `Bearer ${getToken()}` } : {}
      });
      if (!response.ok) throw new Error('Không mở được tài liệu gốc. Hãy kiểm tra quyền truy cập và thử lại.');
      const blob = await response.blob();
      setSourcePreview({ url: URL.createObjectURL(blob), page: pdfPage, file: lesson.file });
    });
  }
  const queryError = list.error || detail.error || (step === 1 ? sources.error : null);
  return (
    <div className="bp scroll-mt-24">
      <div className="bp-bar">
        <div>
          <small>HỌC THUẬT / BIÊN SOẠN</small>
          <h1>{flow?.exam || 'Biên soạn chương trình'}</h1>
          {admission && flow?.paperName && <p>{flow.paperName} · {flow.authority}</p>}
          <p>
            {flow
              ? flow.school + ' · ' + flow.subject + ' lớp ' + flow.grade + ' · ' + flow.academicYear
              : 'Từ tài liệu nguồn đến bài học sẵn sàng xuất bản.'}
          </p>
        </div>
        {admission ? <a className="text-blue-700" href={`/academic/materials?id=${encodeURIComponent(admission)}`}>← Danh sách học liệu</a> : <select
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
        </select>}
      </div>
      <nav aria-label="Tiến độ" className={admission ? 'bp-context' : undefined}>
        {steps.map((title, i) => admission && i === 0 ? null : (
          <button
            key={i}
            aria-current={step === i ? 'step' : undefined}
            disabled={i > max || !!busy || !!edits || reviewDirty || !!feedback.trim() || (approved && i === 1)}
            onClick={() => go(i)}
          >
            <span>{step > i ? '✓' : i + (admission ? 0 : 1)}</span>
            {admission && i === 4 ? 'Phê duyệt học liệu' : title}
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
        {step === 0 && !admission &&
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
                          {stoppedFlowJob?.stage === 'COMPILING_PAGES' && (
                            <>
                              {stoppedFlowJob.externalBookId && (
                                <Button
                                  variant="secondary"
                                  onClick={() =>
                                    mutate(
                                      id + '/revisions',
                                      {
                                        sourceId: m.id,
                                        target: null,
                                        feedback: null,
                                        lessons: null,
                                        generationMode: 'REPAIR_METADATA',
                                        generationJobId: stoppedFlowJob.id
                                      },
                                      2,
                                      'Đang rà lại metadata DeepTutor…',
                                      m.knowledgeBaseName ?? undefined
                                    )
                                  }
                                >
                                  Rà lại metadata từ DeepTutor
                                </Button>
                              )}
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
                            </>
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
                          setReviewTab('materials');
                          go(3);
                        }}
                      >
                        <small>
                          {l.topic} → {skillsFor(l).map(skill => skill.name).join(', ')}
                        </small>
                        <h3>
                          {chapterLessonLabel(l.chapter, l.title)} {l.locked ? '· Đã khóa' : ''}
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
            <ReviewWorkspace
              flow={flow}
              rows={rows}
              review={effectiveReview}
              tab={reviewTab}
              setTab={(tab) => { setReviewTab(tab); if (tab !== 'exceptions') setExceptionKey(''); }}
              exceptionKey={exceptionKey}
              selectException={selectException}
              draft={exceptionDraft}
              setDraft={setExceptionDraft}
              submit={submitException}
              regenerate={regenerateLesson}
              openSource={openSourcePreview}
              sourcePreview={sourcePreview}
              showResolved={showResolved}
              setShowResolved={setShowResolved}
              pickLesson={(lessonId) => {
                const index = rows.findIndex((r) => r.id === lessonId);
                if (index >= 0) { pick(index); setReviewTab('materials'); }
              }}
              goApprove={() => go(4)}
              resumeValidation={resumeValidation}
              resumePending={!!busy}
            />
            {reviewTab === 'materials' && (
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
          </>
        )}
        {step === 4 && flow && (
          <>
            <h2>
              {status(flow)} · Phiên bản {flow.revision}
            </h2>
            <p>
              {effectiveReview?.lessonCount ?? rows.length} bài học · {effectiveReview?.skillCount ?? 0} kỹ năng ·{' '}
              {effectiveReview?.uniqueReferenceCount ?? 0} tham chiếu duy nhất ·{' '}
              {new Set(rows.map((r) => r.sourceId)).size} tài liệu
            </p>
            {effectiveReview && (
              <section aria-label="Sẵn sàng phê duyệt">
                <h3>Sẵn sàng phê duyệt</h3>
                <p>
                  Nội dung tự kiểm định {effectiveReview.claimAutoChecked} · Trích dẫn khớp nguồn {effectiveReview.citationAutoChecked} · Đã xử lý {effectiveReview.claimResolved + effectiveReview.citationResolved} ·{' '}
                  Cần rà soát {effectiveReview.claimNeedsReview + effectiveReview.citationNeedsReview} · Chưa xác minh trích dẫn {effectiveReview.citationNeedsReview} ·{' '}
                  Lỗi chặn {effectiveReview.exceptions.filter((e) => e.category === 'BLOCKING').length}
                </p>
                {effectiveReview.exceptions.filter((e) => e.category === 'BLOCKING' || (e.category === 'NEEDS_REVIEW' && !['TAXONOMY', 'PREREQUISITE', 'COVERAGE'].includes(e.kind))).slice(0, 6).map((item, i) => (
                  <p key={`${item.kind}-${item.lessonId}-${item.reference}-${i}`}>
                    {categoryLabel(item.category)}: {item.lessonTitle ? `${item.lessonTitle} · ` : ''}{item.reference} — {item.reason}
                  </p>
                ))}
                {effectiveReview.citationAccepted > 0 && !approved && (
                  <p>Có {effectiveReview.citationAccepted} trích dẫn được chấp nhận ở trạng thái chưa xác minh; các trích dẫn này vẫn chặn xuất bản cho đến khi được xác minh hoặc đối chiếu đủ.</p>
                )}
                <Button variant="secondary" onClick={() => { setReviewTab('exceptions'); go(3); }}>
                  Xem ngoại lệ ({effectiveReview.unresolvedExceptionCount})
                </Button>
              </section>
            )}
            {rows.map((r, i) => (
              <button
                className="bp-result"
                key={r.id}
                onClick={() => {
                  pick(i);
                  setReviewTab('materials');
                  go(3);
                }}
              >
                {i + 1}. {r.title} ↗
              </button>
            ))}
            {effectiveReview?.regulationApplicable ? (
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
            ) : (
            <section aria-labelledby="bp-not-applicable-heading">
              <h3 id="bp-not-applicable-heading">Rà soát nguồn quy chế</h3>
              <p>Quy chế: {flow.sourceReference || 'chưa khai báo'}</p>
              <p>Chương trình không phát sinh căn cứ quy chế tuyển sinh/kỳ thi chính thức trong nội dung đã sinh nên không yêu cầu rà soát quy chế.</p>
            </section>
            )}
            <section aria-label="Tóm tắt rà soát trích dẫn và nội dung">
              <h3>Rà soát theo ngoại lệ</h3>
              <p>Các mục đã kiểm tra tự động đạt không yêu cầu xác nhận riêng. Chỉ còn các ngoại lệ dưới đây cần xử lý ở bước Rà soát thông minh trước khi phê duyệt hoặc xuất bản.</p>
              {effectiveReview && effectiveReview.exceptions.length > 0 ? effectiveReview.exceptions.slice(0, 8).map((item, i) => (
                <p key={`${item.kind}-${item.lessonId}-${item.reference}-${i}`}>{categoryLabel(item.category)}: {item.lessonTitle ? `${item.lessonTitle} · ` : ''}{item.reference}</p>
              )) : <p>Không còn ngoại lệ cần xử lý.</p>}
              <Button variant="secondary" onClick={() => { setReviewTab('exceptions'); go(3); }}>Mở hàng đợi ngoại lệ</Button>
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
                    readOnly={!!admission}
                    onChange={(e) => setScore(+e.target.value)}
                  />
                </label>
                {!canApproveProgram && effectiveReview && (
                  <div role="alert">
                    <p><strong>Chưa thể phê duyệt vì:</strong></p>
                    <ul>
                      {(effectiveReview.technicalFailures?.length ?? 0) > 0 && (
                        <li>Còn {effectiveReview.technicalFailures!.length} lỗi kỹ thuật hệ thống cần xử lý.</li>
                      )}
                      {effectiveReview.exceptions.filter((e) => e.category === 'BLOCKING').length > 0 && (
                        <li>Còn {effectiveReview.exceptions.filter((e) => e.category === 'BLOCKING').length} lỗi chặn học thuật hoặc chức năng bắt buộc.</li>
                      )}
                      {effectiveReview.exceptions.filter((e) => e.category === 'NEEDS_REVIEW' && !['TAXONOMY', 'PREREQUISITE', 'COVERAGE'].includes(e.kind)).length > 0 && (
                        <li>Còn {effectiveReview.exceptions.filter((e) => e.category === 'NEEDS_REVIEW' && !['TAXONOMY', 'PREREQUISITE', 'COVERAGE'].includes(e.kind)).length} phát hiện bắt buộc cần Quản lý học thuật rà soát.</li>
                      )}
                      {effectiveReview.regulationApplicable && !effectiveReview.regulationSatisfied && (
                        <li>Chưa hoàn tất rà soát nguồn quy chế áp dụng.</li>
                      )}
                    </ul>
                    <p><small>Các khuyến nghị tùy chọn và widget tương tác tùy chọn đã tắt vì bảo mật không tự động chặn phê duyệt.</small></p>
                  </div>
                )}
                <p>Phê duyệt chương trình ở phiên bản hiện tại sẽ bao hàm các xác nhận cấu trúc/taxonomy của toàn bộ chương trình, liên kết tài liệu và lưu bài ở dạng nháp đã duyệt. Nội dung đã kiểm tra tự động đạt không cần xác nhận riêng từng mục.</p>
                <Button
                  disabled={!canApproveProgram || reviewDirty || score <= 0 || score > 1000}
                  onClick={() => mutate(id + '/approve', { maxScore: score }, 4, 'Đang áp dụng…')}
                >
                  Phê duyệt và lưu bản nháp
                </Button>
              </>
            ) : (
              !flow.publishedAt && (
                <>
                  <p>Thao tác này xuất bản học liệu đã duyệt cùng hướng tại trường. Học sinh chỉ thấy chương trình sau khi quản lý công bố quy chế ở bước 3.</p>
                  {!canPublish && <p role="alert">Chưa thể xuất bản: còn ngoại lệ chưa xử lý, lỗi chặn, trích dẫn chưa xác minh hoặc chưa hoàn tất rà soát quy chế áp dụng.</p>}
                  <Button
                    disabled={!canPublish || reviewDirty}
                    onClick={() => {
                      if (window.confirm('Xác nhận xuất bản nhóm học liệu đã duyệt của hướng này?'))
                        void mutate(id + '/publish', {}, 4, 'Đang xuất bản…');
                    }}
                  >
                    Xuất bản học liệu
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

import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, fireEvent } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, it, vi } from 'vitest';
import { BlueprintPage } from './BlueprintPage';

afterEach(() => vi.unstubAllGlobals());

it('tải lại hồ sơ từ danh sách học liệu mở thẳng tài liệu, không khởi tạo tác vụ mới', async () => {
  const original = window.location.href;
  const flow = { id: 'existing', exam: 'Chuyên Hóa', school: 'Trường A', subject: 'Toán', paperName: 'Toán chung',
    grade: 9, academicYear: 2027, revision: 0, history: [], authority: 'Sở', maxScore: 10 };
  const writes: string[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    if (init.method && init.method !== 'GET') writes.push(url);
    return new Response(JSON.stringify(url.endsWith('/flow/existing') ? flow : []));
  }));
  try {
    window.history.replaceState({}, '', '/academic/materials/author?flowId=existing&admission=r');
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
    await screen.findByText('Toán chung · Sở');
    await waitFor(() => expect(screen.getByRole('button', { name: /1 Tài liệu/ })).toHaveAttribute('aria-current', 'step'));
    expect(screen.getByRole('button', { name: /4 Phê duyệt học liệu/ })).toBeDisabled();
    expect(screen.queryByLabelText('Mở hồ sơ')).toBeNull();
    expect(screen.queryByText('Cấu hình')).toBeNull();
    expect(writes).toEqual([]);
  } finally { window.history.replaceState({}, '', original); }
});

it('hiển thị tên chương và bài một lần khi trùng, giữ cả hai khi khác nhau', async () => {
  const user = userEvent.setup();
  const makeLesson = (id: string, chapter: string, title: string) => ({
    id, chapter, title, domain: 'Đại số', topic: 'Hàm số', skill: 'Tính giá trị',
    objective: 'Tính giá trị của hàm số', body: 'Nội dung học liệu.', requires: [],
    page: id, file: 'Toán.pdf', sourceId: 'source', citation: 'Toán.pdf', locked: false, blocks: []
  });
  const flow = { id: 'titles-flow', school: 'Trường A', exam: 'Test', subject: 'Toán', grade: 9,
    academicYear: 2027, revision: 1, approvedAt: null, publishedAt: null,
    history: [{ lessons: [makeLesson('one', 'Hàm số y = ax²', 'Hàm số y = ax²'),
      makeLesson('two', 'Chương Hai', 'Bài riêng')] }] };
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    const path = url.split('/flow/')[1];
    return new Response(JSON.stringify(path === '' ? [flow] : path === 'titles-flow' ? flow : []), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'titles-flow');
  expect(await screen.findByRole('heading', { name: 'Hàm số y = ax²' })).toBeVisible();
  expect(screen.getByRole('heading', { name: 'Chương Hai / Bài riêng' })).toBeVisible();
  expect(screen.queryByText('Hàm số y = ax² / Hàm số y = ax²')).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Rà soát nội dung →' }));
  await user.click(screen.getByRole('button', { name: 'Tổng quan' }));
  expect(screen.getByRole('button', { name: /Hàm số y = ax² ·/ })).toBeVisible();
  expect(screen.queryByText(/Hàm số y = ax² · Hàm số y = ax²/)).toBeNull();
  expect(screen.getByRole('button', { name: /Bài riêng · Chương Hai/ })).toBeVisible();
});

it('tách tiến độ nội dung khỏi nhận diện tài liệu và cho xem coverage cấp tài liệu', async () => {
  const user = userEvent.setup();
  const finding = { kind: 'SOURCE_COVERAGE', lessonId: '00000000-0000-0000-0000-000000000000',
    lessonTitle: '', reference: 'src-example', category: 'NEEDS_REVIEW', reason: 'Chưa xác minh đầy đủ',
    sourceId: 'source-1', sourceFile: 'Toán.pdf', pdfPage: 3, excerpt: 'Ví dụ nguồn gốc',
    candidateBlockIds: ['page-1/block-1'] };
  const review = { lessonCount: 1, skillCount: 1, uniqueReferenceCount: 1, claimTotal: 33, claimAutoChecked: 4,
    claimResolved: 0, claimNeedsReview: 7, claimBlocking: 0, citationTotal: 5, citationAutoChecked: 5,
    citationResolved: 0, citationAccepted: 0, citationNeedsReview: 0, citationBlocking: 0, nonSourceCount: 0,
    unresolvedExceptionCount: 1, blockingCount: 0, regulationApplicable: false, regulationSatisfied: true,
    requiredHumanDecisionGroupCount: 1,
    canApprove: false, canPublish: false, exceptions: [finding], exceptionGroups: [finding], technicalFailures: ['block-1: lỗi'] };
  const lesson = { id: 'lesson-1', domain: 'Đại số', topic: 'Hàm số', skill: 'Tính', objective: 'Tính giá trị',
    title: 'Bài một', chapter: 'Chương I', body: 'Nội dung ứng viên', requires: [], page: 'page-1', file: 'Toán.pdf',
    sourceId: 'source-1', citation: 'Toán.pdf', locked: false,
    blocks: [{ id: 'block-1', type: 'text', status: 'ready', payload: { body: 'Nội dung ứng viên' } }] };
  const flow = { id: 'coverage-flow', school: 'Trường A', exam: 'Test', subject: 'Toán', grade: 9,
    academicYear: 2027, revision: 1, approvedAt: null, publishedAt: null, review, history: [{ lessons: [lesson] }] };
  const actions: { path: string; body: any }[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const path = url.split('/flow/')[1];
    if (init?.method === 'POST') actions.push({ path, body: JSON.parse(String(init.body ?? '{}')) });
    const data = path === '' ? [flow]
      : path === 'coverage-flow' ? flow
      : path === 'coverage-flow/academic-validation/resume' ? { id: 'coverage-flow', revision: 2, academicValidationStatus: 'TECHNICAL_PENDING', idempotentReplay: false }
      : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'coverage-flow');
  await user.click(await screen.findByRole('button', { name: /Rà soát nội dung/ }));
  expect(screen.getByRole('progressbar', { name: 'Tiến độ kiểm định nội dung' })).toHaveAttribute('aria-valuenow', '12');
  expect(screen.getByText(/4\/33 nội dung/)).toBeVisible();
  expect(screen.getByText(/5\/5 trích dẫn/)).toBeVisible();
  expect(screen.getByText(/Quyết định học thuật cần người duyệt: 0 nhóm/)).toBeVisible();
  expect(screen.getByText(/Nghĩa vụ nguồn chờ kiểm định: 1 nhóm/)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Tổng quan' }));
  expect(screen.getByText(/1 nghĩa vụ nguồn bắt buộc/)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Cần rà soát (1 phát hiện)' }));
  await user.click(screen.getByRole('button', { name: /src-example/ }));
  expect(screen.getByText('Ví dụ nguồn gốc')).toBeVisible();
  expect(screen.getByText(/không phải quyết định chấp nhận thủ công/)).toBeVisible();
  expect(screen.getByText(/Khối ứng viên/)).toBeVisible();
  expect(screen.getAllByText('Nội dung ứng viên').length).toBeGreaterThan(0);
  await user.click(screen.getByRole('button', { name: 'Tiếp tục kiểm định tự động' }));
  await waitFor(() => expect(actions).toEqual([expect.objectContaining({
    path: 'coverage-flow/academic-validation/resume',
    body: expect.objectContaining({ revision: 1, idempotencyKey: expect.any(String) })
  })]));
});

it('mở lại hồ sơ, đọc bài và tách duyệt khỏi xuất bản', async () => {
  const user = userEvent.setup();
  const lesson = {
    id: 'a',
    domain: 'Đại số',
    topic: 'Hàm số',
    skill: 'Tìm nghiệm',
    objective: 'Tìm nghiệm của phương trình',
    title: 'Bài một',
    chapter: 'Chương I',
    body: '{"type":"line","data":{"datasets":[]}}',
    blocks: [{ id: 'b', type: 'section', status: 'ready', payload: { intro: '**Nội dung có ví dụ.**' } }],
    claimEvidence: [{
      blockId: '$lesson', claimText: '{"type":"line","data":{"datasets":[]}}', machineResult: 'NOT_RUN',
      verificationStatus: 'HUMAN_EXCEPTION', reviewerDecision: 'SUPPORTED', sourceId: 'source-1', sourceReference: 'Sách Toán 9', sourcePage: '42',
      sourceExcerpt: 'Nguồn hỗ trợ nội dung.', reviewedBy: 'manager-1', reviewedAt: '2026-12-18T08:00:00Z', note: 'Đã đối chiếu.'
    }],
    requires: [],
    page: 'p1',
    file: 'Toán.pdf',
    locked: false
  };
  const flow = {
    id: 'abc',
    school: 'Trường A',
    exam: 'Thi lớp 10',
    subject: 'Toán',
    revision: 1,
    history: [{ lessons: [lesson] }],
    approvedAt: ''
  };
  const actions: string[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init: RequestInit) => {
      const path = url.split('/flow/')[1];
      if (init.method === 'POST') {
        actions.push(path);
        if (path === 'abc/approve') flow.approvedAt = '2026-12-18';
      }
      const data = path === '' ? [flow] : path === 'abc' || path === 'abc/approve' ? flow : [];
      return new Response(JSON.stringify(data), { status: 200 });
    })
  );
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <BlueprintPage />
    </QueryClientProvider>
  );
  const option = await screen.findByText(/Trường A/, { selector: 'option' });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), option);
  await user.click(await screen.findByRole('button', { name: /Rà soát nội dung/ }));
  await user.click(screen.getByRole('button', { name: 'Học liệu' }));
  expect(screen.getByRole('article')).toHaveTextContent('Nội dung có ví dụ.');
  await user.click(screen.getByRole('button', { name: /Đến bước phê duyệt/ }));
  expect(screen.queryByRole('button', { name: 'Xuất bản học liệu' })).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Phê duyệt và lưu bản nháp' }));
  expect(await screen.findByRole('button', { name: 'Xuất bản học liệu' })).toBeVisible();
  expect(actions).toEqual(['abc/approve']);
});

it('hiển thị trích dẫn chưa xác minh và chặn xuất bản cho đến khi có quyết định của quản lý', async () => {
  const user = userEvent.setup();
  const flow = {
    id: 'review-flow',
    school: 'Trường A',
    exam: 'Thi lớp 10',
    subject: 'Toán',
    grade: 9,
    academicYear: 2027,
    sourceReference: 'Quyết định 123',
    blueprintSourceType: 'UNSPECIFIED',
    blueprintSourceDecision: 'UNVERIFIED',
    revision: 1,
    approvedAt: '2026-12-18T08:00:00Z',
    publishedAt: null,
    history: [{ lessons: [{
      id: 'lesson-1', domain: 'Đại số', topic: 'Hàm số', skill: 'Tìm nghiệm', objective: 'Tìm nghiệm của phương trình', title: 'Bài một',
      chapter: 'Chương I', body: 'Nội dung có ví dụ.', requires: [], page: 'p1', file: 'Toán.pdf',
      sourceId: 'source-1', citation: 'Trang 12', citationReviews: [{
        text: 'Trang 12', status: 'UNVERIFIED', evidence: null, reviewedBy: null, reviewedAt: null, note: null
      }], locked: false
    }] }]
  };
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    const path = url.split('/flow/')[1];
    const data = path === '' ? [flow] : path === 'review-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'review-flow');

  expect((await screen.findAllByText(/Chưa xác minh/)).length).toBeGreaterThan(0);
  expect(screen.getByRole('button', { name: 'Xuất bản học liệu' })).toBeDisabled();
});

it('rà soát nguồn quy chế áp dụng, xử lý ngoại lệ trong hàng đợi rồi mới xuất bản được', async () => {
  const user = userEvent.setup();
  const lesson: any = {
    id: 'lesson-1', domain: 'Đại số', topic: 'Hàm số', skill: 'Tìm nghiệm', objective: 'Tìm nghiệm của phương trình', title: 'Bài một',
    chapter: 'Chương I', body: 'Nội dung có ví dụ.', requires: [], page: 'p1', file: 'Toán.pdf',
    sourceId: 'source-1', citation: 'Trang 12', locked: false,
    citationReviews: [{ text: 'Trang 12', status: 'UNVERIFIED', evidence: null, reviewedBy: null, reviewedAt: null, note: null }]
  };
  const flow: any = {
    id: 'review-flow', school: 'Trường A', schoolProvince: '01', exam: 'Thi lớp 10', subject: 'Toán', grade: 9,
    academicYear: 2027, sourceReference: 'Quyết định 123', scopeType: 'SCHOOL', provinceCode: '01',
    targetSchoolName: 'Trường A', blueprintSourceType: 'UNSPECIFIED', blueprintSourceDecision: 'UNVERIFIED',
    blueprintSourceEvidence: null, blueprintSourceReviewNote: null, blueprintSourceReviewedBy: null, blueprintSourceReviewedAt: null,
    revision: 1, approvedAt: '2026-12-18T08:00:00Z', publishedAt: null, history: [{ lessons: [lesson] }]
  };
  const actions: string[] = [];
  vi.stubGlobal('confirm', vi.fn(() => true));
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    const path = url.split('/flow/')[1];
    if (init.method === 'POST') {
      actions.push(path);
      const body = JSON.parse(String(init.body));
      if (path.endsWith('/rule-source/review')) {
        flow.blueprintSourceType = body.sourceType;
        flow.blueprintSourceDecision = body.decision;
        flow.blueprintSourceEvidence = body.evidence;
        flow.blueprintSourceReviewNote = body.note;
        flow.blueprintSourceReviewedBy = 'manager-1';
        flow.blueprintSourceReviewedAt = '2026-12-18T08:00:00Z';
      }
      if (path.endsWith('/exceptions/review')) {
        if (body.kind === 'CITATION') {
          lesson.citationReviews = [{
            text: body.citationText,
            status: body.decision === 'VERIFY' ? 'VERIFIED' : 'ACCEPTED_UNRESOLVED',
            evidence: body.evidence, reviewedBy: 'manager-1', reviewedAt: '2026-12-18T08:00:00Z', note: body.note
          }];
        }
        if (body.kind === 'CLAIM') {
          lesson.claimEvidence = [{
            blockId: body.blockId, claimText: lesson.body, machineResult: 'NOT_RUN', reviewerDecision: 'SUPPORTED',
            verificationStatus: 'HUMAN_EXCEPTION', origin: 'SOURCE_DERIVED',
            sourceId: lesson.sourceId, sourceReference: body.sourceReference, sourcePage: body.sourcePage,
            sourceExcerpt: body.sourceExcerpt, reviewedBy: 'manager-1', reviewedAt: '2026-12-18T08:00:00Z', note: body.note
          }];
        }
      }
      if (path.endsWith('/publish')) flow.publishedAt = '2026-12-18T08:01:00Z';
      return new Response(JSON.stringify({ id: flow.id }), { status: 200 });
    }
    const data = path === '' ? [flow] : path === 'review-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'review-flow');

  // Step 4 keeps the regulation review because this program declares a source reference.
  expect(screen.getByRole('button', { name: 'Xuất bản học liệu' })).toBeDisabled();
  await user.selectOptions(screen.getByLabelText('Quyết định rà soát quy chế'), 'ACCEPTED_UNRESOLVED');
  fireEvent.change(screen.getByLabelText('Ghi chú rà soát quy chế'), { target: { value: 'Đã ghi nhận văn bản chưa đối chiếu.' } });
  await user.click(screen.getByRole('button', { name: 'Lưu rà soát nguồn quy chế' }));

  // Exceptions are handled in the review queue, side by side with the source.
  await user.click(await screen.findByRole('button', { name: /Xem ngoại lệ/ }));
  await user.click(await screen.findByRole('button', { name: /Trang 12/ }));
  fireEvent.change(screen.getByLabelText('Bằng chứng đối chiếu'), { target: { value: 'Sách Toán 9, trang in 12.' } });
  fireEvent.change(screen.getByLabelText(/Ghi chú \/ lý do quyết định/), { target: { value: 'Đã đối chiếu.' } });
  await user.click(screen.getByRole('button', { name: 'Xác nhận đã đối chiếu' }));

  await user.click(await screen.findByRole('button', { name: /\$lesson/ }));
  fireEvent.change(screen.getByLabelText(/Trang nguồn/), { target: { value: '12' } });
  fireEvent.change(screen.getByLabelText(/Đoạn trích bằng chứng/), { target: { value: 'Đoạn ví dụ ở trang 12.' } });
  fireEvent.change(screen.getByLabelText(/Ghi chú \/ lý do quyết định/), { target: { value: 'Đã xác minh claim với evidence.' } });
  await user.click(screen.getByRole('button', { name: 'Chấp nhận kèm căn cứ' }));

  await user.click(screen.getByRole('button', { name: /Duyệt và xuất bản/ }));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Xuất bản học liệu' })).toBeEnabled());
  await user.click(screen.getByRole('button', { name: 'Xuất bản học liệu' }));
  expect(actions).toEqual([
    'review-flow/rule-source/review',
    'review-flow/exceptions/review',
    'review-flow/exceptions/review',
    'review-flow/publish'
  ]);
});

it('hiển thị provenance, đề xuất mục tiêu, manifest, trùng lặp và phân biệt loại quan hệ kỹ năng', async () => {
  const user = userEvent.setup();
  const flow: any = {
    id: 'integrity-review-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Vật lí', grade: 9,
    academicYear: 2027, revision: 1, approvedAt: null, publishedAt: null,
    history: [{ lessons: [
      {
        id: 'lesson-rich', domain: 'Vật lí', topic: 'Điện học', skill: 'Định luật Ôm', objective: '',
        title: 'Bài định luật Ôm', chapter: 'Chương I', body: 'Nội dung định luật Ôm đủ dài để hiển thị.', requires: [],
        page: 'p1', file: 'KHTN.pdf', sourceId: 'source-1', citation: 'Trang 12', locked: false,
        citationReviews: [{
          text: 'Trang 12', status: 'VERIFIED', evidence: 'SGK Vật lí 9 trang 2.',
          reviewedBy: 'manager-1', reviewedAt: '2026-12-22T08:00:00Z', note: 'Đã đối chiếu.'
        }],
        quality: {
          state: 'BLOCKED',
          issues: [{ blockId: 'b1', code: 'CLAIM_VERIFICATION', severity: 'BLOCKER', evidence: 'Cần xác minh độc lập.' }],
          claims: [{
            blockId: 'b1', origin: 'SOURCE_DERIVED', evidence: [],
            provenanceOrigin: 'SOURCE_EXACT', verificationStatus: 'VERIFIED',
            providerName: 'DeepTutor', providerVersion: '1.7.7', confidence: 1,
            evidencePointers: [{ kind: 'PDF_PAGE', reference: 'pdf-page:2', pdfPage: 2, blockId: 'b1' }],
            reviewHistory: [{ reviewedAt: '2026-12-22T08:00:00Z', decision: 'SUPPORTED', origin: 'SOURCE_EXACT', verificationStatus: 'VERIFIED' }]
          }]
        },
        deepTutorProvenance: {
          providerName: 'DeepTutor', providerVersion: '1.7.7', contractVersion: '1.7.7', revision: '2',
          chapterObjectivesState: 0, pageObjectivesState: 0, chapterAnchorsState: 0,
          pageAnchorsState: 3, blockAnchorsState: 3,
          validationDiagnostics: ['CHAPTER_OBJECTIVES_MISSING: Chương thiếu mục tiêu.'],
          spineResponseSha256: 'a'.repeat(64), pageResponseSha256: 'b'.repeat(64)
        },
        objectiveSuggestions: [{
          text: 'Phát biểu định luật Ôm', evidenceSnippet: 'Định luật Ôm cho đoạn mạch.', status: 'UNAPPROVED_SUGGESTION'
        }],
        sourceManifest: {
          manifestVersion: '1.0',
          items: [{ itemId: 'src-1', pdfPage: 2, contentType: 'EXAMPLE', state: 'COVERED', protectedTokens: ['EQ:u=8'], missingProtectedTokens: [], coveredByBlockIds: ['b1'] }],
          regenerateProposals: []
        },
        duplicateCandidates: [{
          id: 'dup-1', scope: 'BLOCK', kind: 'SOLVED_EXAMPLE', leftKey: '1/b1', rightKey: '2/b2',
          reason: 'Trùng ví dụ có lời giải', exempt: false, status: 'NEEDS_REVIEW'
        }],
        originalTaxonomy: {
          skillRelations: [{ sourceSkill: 'Giải bài toán', targetSkill: 'Chuyển đổi đơn vị', relationType: 'RELATED', evidence: 'Hai kỹ năng hỗ trợ nhau.' }]
        },
        skillPrerequisiteProposals: [{
          skillName: 'Định luật Ôm', prerequisiteLessonId: 'lesson-parent', prerequisiteSkillName: 'Chuyển đổi đơn vị',
          evidence: 'Liên hệ hai chiều.', status: 'PROPOSED', relationType: 'RELATED'
        }],
        claimEvidence: [{
          blockId: 'b1', claimText: 'Nội dung định luật Ôm.', machineResult: 'NOT_RUN', reviewerDecision: 'SUPPORTED',
          sourceId: 'source-1', sourceReference: 'SGK Vật lí 9', sourcePage: '2', sourceExcerpt: 'Định luật Ôm cho đoạn mạch.',
          reviewedBy: 'manager-1', reviewedAt: '2026-12-22T08:00:00Z', note: 'Đã đối chiếu.',
          origin: 'SOURCE_EXACT', verificationStatus: 'VERIFIED', providerName: 'DeepTutor', providerVersion: '1.7.7', confidence: 1,
          evidencePointers: [{ kind: 'PDF_PAGE', reference: 'pdf-page:2', pdfPage: 2, blockId: 'b1' }],
          reviewHistory: [{ reviewedAt: '2026-12-22T08:00:00Z', decision: 'SUPPORTED', origin: 'SOURCE_EXACT', verificationStatus: 'VERIFIED' }]
        }],
        blocks: [{ id: 'b1', type: 'text', status: 'ready', payload: { body: 'Nội dung định luật Ôm.' }, text: 'Nội dung định luật Ôm.' }]
      },
      {
        id: 'lesson-parent', domain: 'Vật lí', topic: 'Điện học', skill: 'Chuyển đổi đơn vị', objective: 'Đổi đơn vị',
        title: 'Bài đổi đơn vị', chapter: 'Chương I', body: 'Nội dung bài đổi đơn vị đủ dài.', requires: [],
        page: 'p0', file: 'KHTN.pdf', sourceId: 'source-1', citation: 'Trang 10', locked: false, blocks: []
      }
    ] }]
  };
  const actions: string[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    const path = url.split('/flow/')[1];
    if (init.method === 'POST') actions.push(path);
    const data = path === '' ? [flow] : path === flow.id ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), flow.id);
  await user.click(await screen.findByRole('button', { name: 'Rà soát nội dung →' }));
  await user.click(screen.getByRole('button', { name: 'Học liệu' }));

  const article = screen.getByRole('article');
  expect(article).toHaveTextContent('Mục tiêu chương: MISSING');
  expect(article).toHaveTextContent('CHAPTER_OBJECTIVES_MISSING');
  expect(article).toHaveTextContent('Phát biểu định luật Ôm');
  expect(article).toHaveTextContent('Định luật Ôm cho đoạn mạch.');
  expect(article).toHaveTextContent('Kế hoạch độ phủ nguồn (phiên bản 1.0)');
  expect(article).toHaveTextContent('Cảnh báo trùng lặp nội dung');
  expect(article).toHaveTextContent('SOLVED_EXAMPLE');
  expect(article).toHaveTextContent('SOURCE_EXACT');
  expect(article).toHaveTextContent('VERIFIED');
  expect(article).toHaveTextContent('pdf-page:2');
  expect(article).toHaveTextContent('Lịch sử rà soát claim');
  expect(article).toHaveTextContent('Đã xác minh bởi Quản lý học thuật');

  await user.click(screen.getByText('Chỉnh sửa cấu trúc và bài học'));
  const objective = screen.getByLabelText('Mục tiêu');
  expect(objective).toHaveValue('');
  await user.click(screen.getByRole('button', { name: 'Dùng đề xuất mục tiêu: Phát biểu định luật Ôm' }));
  expect(objective).toHaveValue('Phát biểu định luật Ôm');
  expect(actions).toEqual([]);

  expect(screen.getByLabelText('Loại quan hệ')).toHaveValue('RELATED');
  expect(screen.getByRole('option', { name: /RELATED · Liên hệ hai chiều/ })).toBeInTheDocument();
  expect(screen.getByText(/Giải bài toán → Chuyển đổi đơn vị · RELATED/)).toBeInTheDocument();
});

it('giữ khóa bài đã khóa và không cho mở khóa từ giao diện', async () => {
  const user = userEvent.setup();
  const flow = {
    id: 'locked-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Toán', grade: 9, academicYear: 2027,
    revision: 1, approvedAt: null, history: [{ lessons: [{
      id: 'locked-lesson', domain: 'Đại số', topic: 'Hàm số', skill: 'Tìm nghiệm', objective: 'Tìm nghiệm',
      title: 'Bài đã khóa', chapter: 'Chương I', body: 'Nội dung đã được chấp nhận.', requires: [], page: 'p1',
      file: 'Toán.pdf', locked: true, sourceId: 'source-1', citation: 'Trang 12'
    }] }]
  };
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    const path = url.split('/flow/')[1];
    const data = path === '' ? [flow] : path === 'locked-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'locked-flow');
  await user.click(await screen.findByRole('button', { name: 'Rà soát nội dung →' }));
  await user.click(screen.getByRole('button', { name: 'Học liệu' }));

  expect(screen.getByRole('checkbox', { name: /Khóa bài và cấu trúc đã chấp nhận/ })).toBeDisabled();
});

it('chặn điều hướng và cảnh báo đóng trang khi có bản nháp chưa lưu', async () => {
  const user = userEvent.setup();
  const flow = {
    id: 'draft-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Toán', grade: 9, academicYear: 2027,
    revision: 1, approvedAt: null, history: [{ lessons: [{
      id: 'draft-lesson', domain: 'Đại số', topic: 'Hàm số', skill: 'Tìm nghiệm', objective: 'Tìm nghiệm',
      title: 'Bài nháp', chapter: 'Chương I', body: 'Nội dung ban đầu.', requires: [], page: 'p1',
      file: 'Toán.pdf', locked: false, sourceId: 'source-1', citation: 'Trang 12'
    }] }]
  };
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    const path = url.split('/flow/')[1];
    const data = path === '' ? [flow] : path === 'draft-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'draft-flow');
  await user.click(await screen.findByRole('button', { name: 'Rà soát nội dung →' }));
  await user.click(screen.getByRole('button', { name: 'Học liệu' }));
  await user.click(screen.getByText('Chỉnh sửa cấu trúc và bài học'));
  await user.type(screen.getByLabelText('Nội dung bài học'), ' Có thay đổi.');

  expect(screen.getByLabelText('Mở hồ sơ')).toBeDisabled();
  expect(screen.getByRole('button', { name: 'Đến bước phê duyệt →' })).toBeDisabled();
  const beforeUnload = new Event('beforeunload', { cancelable: true });
  window.dispatchEvent(beforeUnload);
  expect(beforeUnload.defaultPrevented).toBe(true);
});

it('hiện trạng thái chờ khi sinh nội dung và cho phép thử lại sau lỗi dịch vụ', async () => {
  const user = userEvent.setup();
  const flow = {
    id: 'job-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Toán', grade: 9, academicYear: 2027,
    revision: 0, approvedAt: null, history: []
  };
  let finishFirstAttempt!: (response: Response) => void;
  let attempts = 0;
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    const path = url.split('/flow/')[1];
    if (init.method === 'POST' && path === 'job-flow/revisions') {
      attempts++;
      if (attempts === 1) return await new Promise<Response>((resolve) => { finishFirstAttempt = resolve; });
      return new Response(JSON.stringify({ id: flow.id }), { status: 200 });
    }
    const data = path === '' ? [flow] : path === 'job-flow' ? flow : path === 'job-flow/sources' ? [{
      id: 'source-1', originalFileName: 'Toán.pdf', sizeBytes: 1024, status: 'INDEXED', lastError: null
    }] : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'job-flow');
  await user.click(await screen.findByRole('button', { name: 'Sinh bản thiết kế AI' }));

  expect(await screen.findByRole('status')).toHaveTextContent('DeepTutor đang đọc tài liệu và soạn bài…');
  expect(screen.getByRole('button', { name: 'Sinh bản thiết kế AI' })).toBeDisabled();
  finishFirstAttempt(new Response(JSON.stringify({ error: 'unavailable' }), { status: 503 }));
  expect(await screen.findByRole('alert')).toBeVisible();
  expect(await screen.findByRole('button', { name: 'Sinh bản thiết kế AI' })).toBeEnabled();

  await user.click(screen.getByRole('button', { name: 'Sinh bản thiết kế AI' }));
  expect(await screen.findByRole('button', { name: 'Rà soát nội dung →' })).toBeVisible();
  expect(attempts).toBe(2);
});

it('đọc lại metadata DeepTutor trên sách gốc khi mục tiêu học tập đang chặn', async () => {
  const user = userEvent.setup();
  const flow = {
    id: 'metadata-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Toán', grade: 9, academicYear: 2027,
    revision: 1, approvedAt: null, publishedAt: null, history: [{ lessons: [{
      id: 'lesson-1', domain: '', topic: '', skill: '', objective: '', title: 'Bài parabol', chapter: 'Chương I',
      body: 'Nội dung bài học có đủ độ dài để giữ lại làm bản nháp rà soát.', requires: [], page: 'pg-1',
      file: 'Toán.pdf', sourceId: 'source-1', generationJobId: 'job-original', kb: 'tpai-source', citation: '', locked: false,
      quality: { state: 'BLOCKED', issues: [{ blockId: 'lesson', code: 'PAGE_OBJECTIVES_MISSING', severity: 'BLOCKER', evidence: 'DeepTutor trả mảng mục tiêu rỗng.' }], claims: [] }
    }] }]
  };
  let postedBody: Record<string, unknown> | undefined;
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    const path = url.split('/flow/')[1];
    if (init.method === 'POST' && path === 'metadata-flow/revisions') {
      postedBody = JSON.parse(String(init.body));
      return new Response(JSON.stringify({ id: flow.id }), { status: 200 });
    }
    const data = path === '' ? [flow] : path === 'metadata-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'metadata-flow');
  await user.click(await screen.findByRole('button', { name: /Rà soát nội dung/ }));
  await user.click(screen.getByRole('button', { name: 'Học liệu' }));

  await user.click(await screen.findByRole('button', { name: 'Rà lại metadata từ DeepTutor' }));

  await waitFor(() => expect(postedBody).toMatchObject({
    sourceId: 'source-1',
    generationMode: 'REPAIR_METADATA',
    generationJobId: 'job-original',
    target: null,
    lessons: null
  }));
});

it('cho phép xóa tài liệu chưa đưa vào bản thiết kế và ẩn nút xóa với tài liệu đã dùng', async () => {
  const user = userEvent.setup();
  const flow = {
    id: 'src-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Toán', grade: 9, academicYear: 2027,
    revision: 1, approvedAt: null, history: [{
      note: 'v1',
      lessons: [{
        id: 'l-1', domain: 'Đại số', topic: 'Hàm số', skill: 'Tìm nghiệm', objective: 'Tìm nghiệm',
        title: 'Bài 1', chapter: 'Chương I', body: 'Nội dung.', requires: [], page: 'p1',
        file: 'DaDung.pdf', locked: false, sourceId: 'src-used', citation: 'Trang 1'
      }]
    }]
  };
  let stagedSources = [
    { id: 'src-used', originalFileName: 'DaDung.pdf', sizeBytes: 2048, status: 'INDEXED', lastError: null },
    { id: 'src-new', originalFileName: 'MoiTaiLen.pdf', sizeBytes: 4096, status: 'INDEXED', lastError: null }
  ];
  const deletedPaths: string[] = [];
  vi.stubGlobal('confirm', vi.fn(() => true));
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    const path = url.split('/flow/')[1];
    if (init.method === 'DELETE') {
      deletedPaths.push(path);
      const removedId = path.split('/').pop();
      stagedSources = stagedSources.filter((s) => s.id !== removedId);
      return new Response(JSON.stringify({ id: removedId, deleted: true }), { status: 200 });
    }
    const data = path === '' ? [flow] : path === 'src-flow' ? flow : path === 'src-flow/sources' ? stagedSources : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));

  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'src-flow');
  await user.click(screen.getByRole('button', { name: /Tài liệu/ }));

  expect(await screen.findByText('DaDung.pdf')).toBeVisible();
  expect(screen.getByText('MoiTaiLen.pdf')).toBeVisible();
  const deleteButtons = screen.getAllByRole('button', { name: 'Xóa tài liệu' });
  expect(deleteButtons).toHaveLength(1);

  await user.click(deleteButtons[0]);
  expect(deletedPaths).toEqual(['src-flow/sources/src-new']);
  expect(await screen.findByText('DaDung.pdf')).toBeVisible();
  expect(screen.queryByText('MoiTaiLen.pdf')).toBeNull();
});

it('hiển thị thanh tiến trình thực tế theo giai đoạn và số trang khi AI đang sinh bản thiết kế', async () => {
  const user = userEvent.setup();
  const flow = {
    id: 'prog-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Toán', grade: 9, academicYear: 2027,
    revision: 0, approvedAt: null, history: []
  };
  let finishGenerate!: (response: Response) => void;
  let started = false;
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    if (url.includes('/generation-jobs')) {
      return new Response(JSON.stringify(started ? [{
        id: 'job-1',
        curriculumVersionId: 'prog-flow',
        idempotencyKey: 'k1',
        status: 'RUNNING',
        stage: 'COMPILING_PAGES',
        knowledgeBaseName: 'tpai-src1',
        externalBookId: 'bk-1',
        pageCount: 4,
        createdDraftUnits: 2,
        lastError: null,
        createdAt: new Date().toISOString(),
        updatedAt: new Date().toISOString()
      }] : []), { status: 200 });
    }
    const path = url.split('/flow/')[1];
    if (init.method === 'POST' && path === 'prog-flow/revisions') {
      started = true;
      return await new Promise<Response>((resolve) => { finishGenerate = resolve; });
    }
    const data = path === '' ? [flow] : path === 'prog-flow' ? flow : path === 'prog-flow/sources' ? [{
      id: 'src1', originalFileName: 'Toán.pdf', sizeBytes: 1024, status: 'INDEXED', knowledgeBaseName: 'tpai-src1', lastError: null
    }] : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));

  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'prog-flow');
  await user.click(await screen.findByRole('button', { name: 'Sinh bản thiết kế AI' }));

  expect(await screen.findByText(/Đang soạn chi tiết bài học \(2\/4 trang\)/)).toBeVisible();
  const bar = screen.getByRole('progressbar', { name: 'DeepTutor đang đọc tài liệu và soạn bài…' });
  expect(bar).toHaveAttribute('aria-valuenow', '77');

  started = false;
  finishGenerate(new Response(JSON.stringify({ id: flow.id }), { status: 200 }));
  expect(await screen.findByRole('button', { name: 'Rà soát nội dung →' })).toBeVisible();
});

it('khôi phục thanh tiến trình khi có tác vụ đang chạy trên server và báo rõ khi tác vụ đã dừng lỗi', async () => {
  const user = userEvent.setup();
  const flow = {
    id: 'resume-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Toán', grade: 9, academicYear: 2027,
    revision: 0, approvedAt: null, history: []
  };
  let jobStatus: 'RUNNING' | 'FAILED' = 'RUNNING';
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url.includes('/generation-jobs')) {
      return new Response(JSON.stringify([{
        id: 'job-resume',
        curriculumVersionId: 'resume-flow',
        idempotencyKey: 'k2',
        status: jobStatus,
        stage: 'SPINE_CONFIRMED',
        knowledgeBaseName: 'tpai-src2',
        externalBookId: 'bk-2',
        pageCount: 4,
        createdDraftUnits: 0,
        lastError: jobStatus === 'FAILED' ? 'DeepTutor chưa trả taxonomy.' : null,
        createdAt: new Date().toISOString(),
        updatedAt: new Date().toISOString()
      }]), { status: 200 });
    }
    const path = url.split('/flow/')[1];
    const data = path === '' ? [flow] : path === 'resume-flow' ? flow : path === 'resume-flow/sources' ? [{
      id: 'src2', originalFileName: 'Toán.pdf', sizeBytes: 1024, status: 'INDEXED', knowledgeBaseName: 'tpai-src2', lastError: null
    }] : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));

  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const { unmount } = render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'resume-flow');

  const bar = await screen.findByRole('progressbar', { name: 'DeepTutor đang đọc tài liệu và soạn bài…' });
  expect(bar).toHaveAttribute('aria-valuenow', '56');
  unmount();

  jobStatus = 'FAILED';
  const client2 = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client2}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'resume-flow');
  expect(await screen.findByText(/Tác vụ DeepTutor gần nhất đã dừng \(FAILED\)/)).toBeVisible();
  expect(screen.getByText(/SPINE_CONFIRMED \(0\/4 trang\)/)).toBeVisible();
});

it('lưu duyệt taxonomy, coverage ba chiều và ánh xạ prerequisite giữa skill cụ thể', async () => {
  const user = userEvent.setup();
  const flow: any = {
    id: 'academic-review-flow', school: 'Trường A', exam: 'Thi lớp 10', subject: 'Toán', grade: 9,
    academicYear: 2027, revision: 1, approvedAt: null, publishedAt: null,
    history: [{ lessons: [
      {
        id: 'lesson-current', domain: '', topic: '', skill: '', objective: 'Tính tọa độ đỉnh', title: 'Bài hiện tại',
        chapter: 'Chương I', body: 'Nội dung học đủ độ dài để lưu revision kiểm thử.', requires: ['lesson-parent'],
        page: 'p1', file: 'Toán.pdf', sourceId: 'source-1', citation: 'Trang 12', locked: false,
        taxonomyStatus: 'UNRESOLVED', skillProposals: [{ name: 'Tính tọa độ đỉnh', objectives: ['Tính tọa độ đỉnh'] }],
        skillPrerequisiteProposals: [],
        coverage: [{ pdfPage: 42, label: 'Tọa độ đỉnh', excerpt: 'Nguồn yêu cầu tìm tọa độ đỉnh.', state: 'NEEDS_REVIEW',
          blocks: [], textMatch: 'PARTIAL', sourceAlignment: 'UNASSESSED', instructionalCoverage: 'UNASSESSED',
          academicCorrectness: 'UNASSESSED', reviewedBy: null, reviewedAt: null, reviewNote: null }],
        blocks: [{ id: 'block-current', type: 'text', status: 'ready', payload: { body: 'Nguồn yêu cầu tìm tọa độ đỉnh.' }, text: 'Nguồn yêu cầu tìm tọa độ đỉnh.' }]
      },
      {
        id: 'lesson-parent', domain: 'Đại số', topic: 'Hàm số', skill: 'Nhận diện hệ số', objective: 'Nhận diện hệ số',
        title: 'Bài tiên quyết', chapter: 'Chương I', body: 'Nội dung bài tiên quyết đủ độ dài để được lưu.', requires: [],
        page: 'p2', file: 'Toán.pdf', sourceId: 'source-1', citation: 'Trang 11', locked: false,
        skillProposals: [{ name: 'Nhận diện hệ số', objectives: ['Nhận diện hệ số'] }], blocks: []
      }
    ] }]
  };
  let savedLessons: any[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    const path = url.split('/flow/')[1];
    if (init.method === 'POST' && path === 'academic-review-flow/revisions') {
      savedLessons = JSON.parse(String(init.body)).lessons;
      return new Response(JSON.stringify({ id: flow.id }), { status: 200 });
    }
    const data = path === '' ? [flow] : path === 'academic-review-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), flow.id);
  await user.click(await screen.findByRole('button', { name: 'Rà soát nội dung →' }));
  await user.click(screen.getByRole('button', { name: 'Học liệu' }));
  await user.click(screen.getByText('Chỉnh sửa cấu trúc và bài học'));

  await user.selectOptions(screen.getByLabelText(/Trạng thái taxonomy/), 'APPROVED');
  await user.click(screen.getByRole('button', { name: '+ Thêm ánh xạ tiên quyết tường minh' }));
  await user.selectOptions(screen.getByLabelText('Kỹ năng của bài hiện tại'), 'Tính tọa độ đỉnh');
  await user.selectOptions(screen.getByLabelText('Bài tiên quyết'), 'lesson-parent');
  await user.selectOptions(screen.getByLabelText('Kỹ năng tiên quyết'), 'Nhận diện hệ số');
  fireEvent.change(screen.getByLabelText('Căn cứ cho quan hệ kỹ năng'), { target: { value: 'Nhận diện hệ số là bước cần thiết trước khi tính tọa độ đỉnh.' } });
  await user.selectOptions(screen.getByLabelText('Quyết định của Quản lý học thuật'), 'APPROVED');
  await user.click(screen.getByText(/Đánh giá coverage theo yêu cầu nguồn/));
  await user.selectOptions(screen.getByLabelText('Đối chiếu với nguồn'), 'SUPPORTED');
  await user.selectOptions(screen.getByLabelText('Mức độ được giảng dạy'), 'COVERED');
  await user.selectOptions(screen.getByLabelText('Tính đúng học thuật'), 'CORRECT');
  await user.click(screen.getByRole('checkbox', { name: /p1 · block-current/ }));
  fireEvent.change(screen.getByLabelText(/Ghi chú rà soát của Quản lý học thuật/), { target: { value: 'Đã kiểm tra danh mục, quan hệ kỹ năng và cả ba chiều coverage.' } });
  await user.click(screen.getByRole('button', { name: 'Lưu phiên bản' }));

  await waitFor(() => expect(savedLessons).toHaveLength(2));
  expect(savedLessons[0].taxonomyStatus).toBe('APPROVED');
  expect(savedLessons[0].skillPrerequisiteProposals).toMatchObject([{
    skillName: 'Tính tọa độ đỉnh', prerequisiteLessonId: 'lesson-parent', prerequisiteSkillName: 'Nhận diện hệ số',
    status: 'APPROVED'
  }]);
  expect(savedLessons[0].coverage[0]).toMatchObject({
    sourceAlignment: 'SUPPORTED', instructionalCoverage: 'COVERED', academicCorrectness: 'CORRECT', blocks: ['p1/block-current']
  });
});

it('công thức và mã trang AI không phải trích dẫn; claim khớp nguyên văn tự động đạt nên phê duyệt cấp chương trình không cần xác nhận riêng', async () => {
  const user = userEvent.setup();
  const lesson: any = {
    id: 'auto-lesson', domain: 'Đại số', topic: 'Hàm số bậc hai', skill: 'Nhận diện hàm số bậc hai',
    objective: 'Nhận diện hàm số bậc hai', title: 'Bài parabol', chapter: 'Chương I',
    body: 'Hàm số bậc hai có dạng y = ax² với a ≠ 0.', requires: [], page: 'pg_3f35a435b0', file: 'Toán9.pdf',
    sourceId: 'source-1', citation: 'y = ax² • pg_3f35a435b0', locked: false,
    blocks: [{ id: 'b1', type: 'text', status: 'ready', payload: { body: 'Hàm số bậc hai có dạng y = ax² với a ≠ 0.' }, text: 'Hàm số bậc hai có dạng y = ax² với a ≠ 0.' }],
    claimEvidence: [{
      blockId: 'b1', claimText: 'Hàm số bậc hai có dạng y = ax² với a ≠ 0.', machineResult: 'NOT_RUN',
      reviewerDecision: 'UNREVIEWED', origin: 'SOURCE_EXACT', verificationStatus: 'UNREVIEWED', sourceId: 'source-1',
      sourceReference: null, sourcePage: null, sourceExcerpt: null, reviewedBy: null, reviewedAt: null, note: null,
      evidencePointers: [{ kind: 'PDF_PAGE', reference: 'pdf-page:42', pdfPage: 42, blockId: 'b1' }]
    }]
  };
  const flow: any = {
    id: 'auto-flow', school: 'Trường A', exam: 'Học liệu Toán 9', subject: 'Toán', grade: 9, academicYear: 2027,
    sourceReference: '', revision: 1, approvedAt: null, publishedAt: null, history: [{ lessons: [lesson] }]
  };
  const actions: string[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    const path = url.split('/flow/')[1];
    if (init.method === 'POST') {
      actions.push(path);
      if (path === 'auto-flow/approve') flow.approvedAt = '2026-12-18';
      return new Response(JSON.stringify({ id: flow.id }), { status: 200 });
    }
    const data = path === '' ? [flow] : path === 'auto-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'auto-flow');
  await user.click(await screen.findByRole('button', { name: 'Rà soát nội dung →' }));

  expect(await screen.findByText(/2 chuỗi không phải tham chiếu nguồn/)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Phê duyệt chương trình' }));
  expect(screen.getByText(/không phát sinh căn cứ quy chế/)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Phê duyệt và lưu bản nháp' }));
  expect(await screen.findByRole('button', { name: 'Xuất bản học liệu' })).toBeVisible();
  expect(actions).toEqual(['auto-flow/approve']);
});

it('claim bị chặn không thể phê duyệt và không có nút chấp nhận bằng ghi chú', async () => {
  const user = userEvent.setup();
  const lesson: any = {
    id: 'blocked-lesson', domain: 'Đại số', topic: 'Hàm số bậc hai', skill: 'Tính giá trị',
    objective: 'Tính giá trị của hàm số', title: 'Bài giá trị sai', chapter: 'Chương I',
    body: 'Tại x = 2 thì y = 9.', requires: [], page: 'pg_abc123', file: 'Toán9.pdf',
    sourceId: 'source-1', citation: 'Trang PDF 7', locked: false,
    blocks: [{ id: 'b1', type: 'text', status: 'ready', payload: { body: 'Tại x = 2 thì y = 9.' }, text: 'Tại x = 2 thì y = 9.' }],
    claimEvidence: [{
      blockId: 'b1', claimText: 'Tại x = 2 thì y = 9.', machineResult: 'INCORRECT',
      reviewerDecision: 'UNREVIEWED', origin: 'SOURCE_DERIVED', verificationStatus: 'UNREVIEWED', sourceId: 'source-1',
      sourceReference: null, sourcePage: null, sourceExcerpt: null, reviewedBy: null, reviewedAt: null, note: null,
      evidencePointers: [{ kind: 'PDF_PAGE', reference: 'pdf-page:7', pdfPage: 7, blockId: 'b1' }]
    }]
  };
  const flow: any = {
    id: 'blocked-flow', school: 'Trường A', exam: 'Học liệu Toán 9', subject: 'Toán', grade: 9, academicYear: 2027,
    sourceReference: '', revision: 1, approvedAt: null, publishedAt: null, history: [{ lessons: [lesson] }]
  };
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    const path = url.split('/flow/')[1];
    const data = path === '' ? [flow] : path === 'blocked-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'blocked-flow');
  await user.click(await screen.findByRole('button', { name: 'Rà soát nội dung →' }));

  await user.click(await screen.findByRole('button', { name: /^Cần rà soát \(\d+ phát hiện\)$/ }));
  await user.click(await screen.findByRole('button', { name: /Lỗi chặn.*b1/ }));
  expect(screen.getByText(/bị chặn học thuật: ghi chú không thể biến nó thành đạt/)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Chấp nhận kèm căn cứ' })).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Phê duyệt chương trình' }));
  expect(screen.getByRole('button', { name: 'Phê duyệt và lưu bản nháp' })).toBeDisabled();
});

it('phân tách ngoại lệ học thuật đã thử tự sửa, hạn chế bảo mật, khuyến nghị tùy chọn, metadata stale và ẩn nút tiếp tục khi hết bước tự động', async () => {
  const user = userEvent.setup();
  const lesson: any = {
    id: 'exc-lesson', domain: 'Đại số', topic: 'Phương trình bậc hai', skill: 'Phương trình bậc hai',
    objective: 'Tính biệt thức Δ và xét số nghiệm thực.', title: 'Phương trình bậc hai và biệt thức', chapter: 'Chương I',
    body: 'Cẩn thận dấu của Δ.', requires: [], page: 'pg_fda0a8caa5', file: 'Toán9.pdf',
    sourceId: 'source-1', citation: 'Toán9.pdf', locked: false,
    blocks: [{ id: 'blk_708', type: 'callout', status: 'ready', payload: { body: 'Cẩn thận dấu của Δ.' }, text: 'Cẩn thận dấu của Δ.' }],
    claimEvidence: [{
      blockId: 'blk_708', claimText: 'Cẩn thận dấu của Δ.', machineResult: 'INCONCLUSIVE', machineOutcome: 'partial',
      machineRationale: 'PDF nguồn hỗ trợ Δ = b² - 4ac nhưng không nêu công thức nghiệm tổng quát và dấu ±.',
      reviewerDecision: 'UNREVIEWED', origin: 'SOURCE_DERIVED', verificationStatus: 'UNREVIEWED', sourceId: 'source-1',
      sourceReference: null, sourcePage: null, sourceExcerpt: null, reviewedBy: null, reviewedAt: null, note: null,
      evidencePointers: [{ kind: 'PDF_PAGE', reference: 'src-657', pdfPage: 4, blockId: 'blk_708' }]
    }]
  };
  const exc = {
    kind: 'CLAIM', lessonId: 'exc-lesson', lessonTitle: lesson.title, reference: 'blk_708', category: 'NEEDS_REVIEW',
    reason: 'Chưa đủ bằng chứng nguồn. Đã thử sửa cục bộ nhưng ứng viên không đạt kiểm định lại.',
    blockId: 'blk_708', sourceFile: 'Toán9.pdf', pdfPage: 4, claimText: 'Cẩn thận dấu của Δ.',
    disposition: 'ACADEMIC_DECISION', exhaustedRecovery: true,
    evidenceNote: 'Bằng chứng đã gắn thực tế có Kiểm tra: 2²-5×2+6 = 0; vẫn giữ INCONCLUSIVE vì thiếu công thức nghiệm tổng quát.',
    candidateRejection: {
      raw: 'blk_708: rejected', blockId: 'blk_708', kind: 'INSUFFICIENT_EVIDENCE',
      operationId: 'op-123', stage: 'candidate_claim_revalidation', machineResult: 'INCONCLUSIVE', machineOutcome: 'partial',
      evidence: 'src-a293@p4', rationale: 'Thiếu dấu ± trong PDF nguồn.'
    }
  };
  const flow: any = {
    id: 'p4-flow', school: 'Trường A', exam: 'Học liệu Toán 9', subject: 'Toán', grade: 9, academicYear: 2027,
    sourceReference: '', revision: 11, approvedAt: null, publishedAt: null, history: Array.from({ length: 11 }, () => ({ lessons: [lesson] })),
    review: {
      lessonCount: 5, skillCount: 20, uniqueReferenceCount: 1,
      claimTotal: 32, claimAutoChecked: 31, claimResolved: 0, claimNeedsReview: 1, claimBlocking: 0,
      citationTotal: 5, citationAutoChecked: 5, citationResolved: 0, citationAccepted: 0, citationNeedsReview: 0, citationBlocking: 0,
      nonSourceCount: 0, unresolvedExceptionCount: 1, blockingCount: 0,
      regulationApplicable: false, regulationSatisfied: true, canApprove: false, canPublish: false,
      requiredHumanDecisionCount: 1, requiredHumanDecisionGroupCount: 1, advisoryCount: 0,
      exceptions: [exc], exceptionGroups: [exc], technicalFailures: [],
      canResumeValidation: false,
      resumeValidationReason: 'Không còn tác vụ kiểm định tự động hữu ích; các mục còn lại cần Quản lý học thuật quyết định.',
      functionalRestrictions: [{
        kind: 'SECURITY_RESTRICTION', code: 'DISABLED', lessonId: 'exc-lesson', lessonTitle: lesson.title,
        reference: 'blk_int/DISABLED', message: 'Widget HTML tương tác đã tắt để bảo vệ phiên làm việc.', blocking: false
      }],
      optionalRecommendations: [{
        kind: 'NAMING_RECOMMENDATION', code: 'AMBIGUOUS_SKILL', lessonId: 'exc-lesson', lessonTitle: lesson.title,
        reference: 'lesson/AMBIGUOUS_SKILL', message: 'Kỹ năng là cụm danh từ rõ nghĩa và đã có mục tiêu đo lường được.'
      }],
      metadataNotices: [{
        kind: 'STALE_NON_REQUIRED_BINDING', code: 'EQUATION', lessonId: '', lessonTitle: '',
        reference: 'src-c866', pdfPage: 2, message: 'Liên kết kiểm định cũ đã hết hiệu lực (stale).'
      }]
    }
  };
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    const path = url.split('/flow/')[1];
    const data = path === '' ? [flow] : path === 'p4-flow' ? flow : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><BlueprintPage /></QueryClientProvider>);
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'p4-flow');
  await user.click(await screen.findByRole('button', { name: 'Rà soát nội dung →' }));

  expect(screen.queryByRole('button', { name: 'Tiếp tục kiểm định tự động' })).toBeNull();
  expect(await screen.findByText(/Không còn tác vụ kiểm định tự động hữu ích/)).toBeVisible();
  expect(screen.getByText(/Lỗi kỹ thuật 0/)).toBeVisible();
  expect(screen.getByText('Hạn chế chức năng và bảo mật (1)')).toBeVisible();
  expect(screen.getByText('Khuyến nghị tùy chọn (1)')).toBeVisible();
  expect(screen.getByText('Metadata nguồn và liên kết cũ hết hiệu lực (1)')).toBeVisible();

  await user.click(screen.getByRole('button', { name: /blk_708/ }));
  expect(screen.getByText(/Kiểm tra: 2²-5×2\+6 = 0/)).toBeVisible();
  expect(screen.getByText(/Vì sao không thể tự động sửa/)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Phê duyệt chương trình' }));
  expect(screen.getByText(/Chưa thể phê duyệt vì:/)).toBeVisible();
  expect(screen.getByRole('button', { name: 'Phê duyệt và lưu bản nháp' })).toBeDisabled();
});

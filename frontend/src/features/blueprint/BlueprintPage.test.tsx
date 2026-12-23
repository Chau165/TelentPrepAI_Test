import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, fireEvent } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, it, vi } from 'vitest';
import { BlueprintPage } from './BlueprintPage';

afterEach(() => vi.unstubAllGlobals());

it('mở lại hồ sơ, đọc bài và tách duyệt khỏi xuất bản', async () => {
  const user = userEvent.setup();
  const lesson = {
    id: 'a',
    domain: 'Đại số',
    topic: 'Hàm số',
    skill: 'Tìm nghiệm',
    title: 'Bài một',
    chapter: 'Chương I',
    body: '{"type":"line","data":{"datasets":[]}}',
    blocks: [{ id: 'b', type: 'section', status: 'ready', payload: { intro: '**Nội dung có ví dụ.**' } }],
    claimEvidence: [{
      blockId: '$lesson', claimText: '{"type":"line","data":{"datasets":[]}}', machineResult: 'NOT_RUN',
      reviewerDecision: 'SUPPORTED', sourceId: 'source-1', sourceReference: 'Sách Toán 9', sourcePage: '42',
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
  expect(screen.getByRole('article')).toHaveTextContent('Nội dung có ví dụ.');
  await user.click(screen.getByRole('button', { name: /Đến bước phê duyệt/ }));
  expect(screen.queryByRole('button', { name: 'Xuất bản chương trình' })).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Phê duyệt và lưu bản nháp' }));
  expect(await screen.findByRole('button', { name: 'Xuất bản chương trình' })).toBeVisible();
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
      id: 'lesson-1', domain: 'Đại số', topic: 'Hàm số', skill: 'Tìm nghiệm', title: 'Bài một',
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
  expect(screen.getByRole('button', { name: 'Xuất bản chương trình' })).toBeDisabled();
});

it('lưu quyết định có kiểm toán cho nguồn quy chế và từng trích dẫn trước khi xuất bản', async () => {
  const user = userEvent.setup();
  const lesson: any = {
    id: 'lesson-1', domain: 'Đại số', topic: 'Hàm số', skill: 'Tìm nghiệm', title: 'Bài một',
    chapter: 'Chương I', body: 'Nội dung có ví dụ.', requires: [], page: 'p1', file: 'Toán.pdf',
    sourceId: 'source-1', citation: 'Trang 12', locked: false,
    citationReviews: [{ text: 'Trang 12', status: 'UNVERIFIED', evidence: null, reviewedBy: null, reviewedAt: null, note: null }]
  };
  const flow: any = {
    id: 'review-flow', school: 'Trường A', schoolProvince: '01', exam: 'Thi lớp 10', subject: 'Toán', grade: 9,
    academicYear: 2027, sourceReference: 'Quyết định 123', scopeType: 'SCHOOL', provinceCode: '01',
    targetSchoolName: 'Trường A', blueprintSourceType: 'UNSPECIFIED', blueprintSourceDecision: 'UNVERIFIED',
    blueprintSourceEvidence: null, blueprintSourceReviewNote: null, revision: 1,
    approvedAt: '2026-12-18T08:00:00Z', publishedAt: null, history: [{ lessons: [lesson] }]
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
      if (path.endsWith('/citations/review')) {
        lesson.citationReviews = body.citations.map((citation: { text: string; decision: string; evidence: string; note: string }) => ({
          text: citation.text, status: citation.decision, evidence: citation.evidence,
          reviewedBy: 'manager-1', reviewedAt: '2026-12-18T08:00:00Z', note: citation.note
        }));
        lesson.claimEvidence = body.claims.map((claim: { blockId: string; decision: string; sourceReference: string; sourcePage: string; sourceExcerpt: string; note: string }) => ({
          blockId: claim.blockId, claimText: lesson.body, machineResult: 'NOT_RUN', reviewerDecision: claim.decision,
          sourceId: lesson.sourceId, sourceReference: claim.sourceReference, sourcePage: claim.sourcePage,
          sourceExcerpt: claim.sourceExcerpt, reviewedBy: 'manager-1', reviewedAt: '2026-12-18T08:00:00Z', note: claim.note
        }));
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

  await user.selectOptions(screen.getByLabelText('Quyết định rà soát quy chế'), 'ACCEPTED_UNRESOLVED');
  fireEvent.change(screen.getByLabelText('Ghi chú rà soát quy chế'), { target: { value: 'Đã ghi nhận văn bản chưa đối chiếu.' } });
  await user.click(screen.getByRole('button', { name: 'Lưu rà soát nguồn quy chế' }));
  await waitFor(() => expect(screen.getByLabelText('Quyết định cho trích dẫn Trang 12')).toBeEnabled());
  await user.selectOptions(screen.getByLabelText('Quyết định cho trích dẫn Trang 12'), 'VERIFIED');
  fireEvent.change(screen.getByLabelText('Bằng chứng cho trích dẫn Trang 12'), { target: { value: 'Sách Toán 9, trang in 42.' } });
  fireEvent.change(screen.getByLabelText('Ghi chú cho trích dẫn Trang 12'), { target: { value: 'Đã đối chiếu.' } });
  await user.selectOptions(screen.getByLabelText('Kết luận evidence cho claim $lesson'), 'SUPPORTED');
  fireEvent.change(screen.getByLabelText('Nguồn cho claim $lesson'), { target: { value: 'Sách Toán 9' } });
  fireEvent.change(screen.getByLabelText('Trang cho claim $lesson'), { target: { value: '42' } });
  fireEvent.change(screen.getByLabelText('Evidence trích dẫn cho claim $lesson'), { target: { value: 'Đoạn hướng dẫn và ví dụ ở trang 42.' } });
  fireEvent.change(screen.getByLabelText('Ghi chú cho claim $lesson'), { target: { value: 'Đã xác minh claim với evidence.' } });
  await user.click(screen.getByRole('button', { name: 'Lưu rà soát citation và claim' }));

  await waitFor(() => expect(screen.getByRole('button', { name: 'Xuất bản chương trình' })).toBeEnabled());
  await user.click(screen.getByRole('button', { name: 'Xuất bản chương trình' }));
  expect(actions).toEqual(['review-flow/rule-source/review', 'review-flow/citations/review', 'review-flow/publish']);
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

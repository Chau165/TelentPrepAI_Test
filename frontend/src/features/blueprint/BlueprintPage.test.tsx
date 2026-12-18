import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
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
    body: 'Nội dung có ví dụ.',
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
  await screen.findByRole('option', { name: /Trường A/ });
  await user.selectOptions(screen.getByLabelText('Mở hồ sơ'), 'abc');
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
  await user.type(screen.getByLabelText('Ghi chú rà soát quy chế'), 'Đã ghi nhận văn bản chưa đối chiếu.');
  await user.click(screen.getByRole('button', { name: 'Lưu rà soát nguồn quy chế' }));
  await user.selectOptions(screen.getByLabelText('Quyết định cho trích dẫn Trang 12'), 'ACCEPTED_UNRESOLVED');
  await user.type(screen.getByLabelText('Ghi chú cho trích dẫn Trang 12'), 'Chấp nhận có ghi nhận.');
  await user.click(screen.getByRole('button', { name: 'Lưu rà soát trích dẫn' }));

  expect(screen.getByRole('button', { name: 'Xuất bản chương trình' })).toBeEnabled();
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

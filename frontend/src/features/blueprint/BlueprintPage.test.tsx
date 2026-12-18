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

  expect(await screen.findByText(/Chưa xác minh/)).toBeVisible();
  expect(screen.getByRole('button', { name: 'Xuất bản chương trình' })).toBeDisabled();
});

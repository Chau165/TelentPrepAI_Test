import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import { Admissions } from './Admissions';
import { StudentPrograms } from './ProgramView';

afterEach(() => {
  vi.unstubAllGlobals();
  sessionStorage.clear();
});

const reply = (body: unknown) => new Response(JSON.stringify(body));
function Path() { return <p>{useLocation().search}</p>; }
function mount(url: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={client}><MemoryRouter initialEntries={[url]}>
    <Routes>
      <Route path="/academic/setup" element={<Admissions mode="setup" />} />
      <Route path="/academic/materials" element={<Admissions mode="materials" />} />
      <Route path="/academic/materials/author" element={<Path />} />
      <Route path="/academic/release" element={<Admissions mode="release" />} />
      <Route path="/student" element={<StudentPrograms />} />
    </Routes>
  </MemoryRouter></QueryClientProvider>);
}

const workspace = {
  userId: 'mgr', schools: [{ id: 's', name: 'Trường A', provinceCode: '79' }],
  subjects: [{ id: 'math', name: 'Toán' }], components: [], tracks: [], curricula: [], reports: [], progress: []
};
const program = { id: 'offer', schoolId: 's', school: 'Trường A', name: 'Lớp thường', trackId: 't', year: 2027,
  papers: [{ id: 'paper', name: 'Toán chung', examType: 'COMMON', maxScore: 10, durationMinutes: 90,
    weight: 1, isRequired: true, curriculumId: 'v', version: 2, curriculum: 'Toán 9', ready: false }] };
const report = { rule: { id: 'r', name: 'Thi thử', academicYear: 2027, status: 'DRAFT' },
  programs: [program], blockers: ['Chưa duyệt học liệu'] };
const readyWorkspace = { ...workspace, reports: [report], components: [{ id: 'paper', subjectId: 'math' }],
  curricula: [{ id: 'v', examComponentId: 'paper', status: 'DRAFT' }] };
const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }));
const fill = (label: string | RegExp, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } });

it('mở lại hướng chưa gắn trường, thêm môn và trường tại chỗ mà vẫn giữ tên hướng', async () => {
  vi.stubGlobal('scrollTo', vi.fn());
  vi.stubGlobal('localStorage', sessionStorage);
  const openReport = { ...report, programs: [], unassigned: [{ ...program, schoolId: '', papers: [] }],
    rule: { ...report.rule, scopeType: 'PROVINCE', provinceCode: '79', sourceReference: 'Văn bản' } };
  const data = { ...workspace, schools: [...workspace.schools], subjects: [...workspace.subjects], reports: [openReport] };
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (options.method === 'POST') {
      const row = { ...JSON.parse(String(options.body)), id: 'added' };
      if (url.endsWith('/subjects')) data.subjects.push(row);
      else if (url.endsWith('/schools')) data.schools.push(row);
      else throw new Error('Không được lưu kỳ thi khi thêm danh mục');
      return reply(row);
    }
    return reply(data);
  }));
  mount('/academic/setup?id=r');
  await screen.findByDisplayValue('Thi thử');
  fill(/Đơn vị ra đề/, 'Sở'); click('Tiếp tục');
  fireEvent.click(screen.getByText('+ Thêm môn học vào danh mục'));
  fill('Tên môn học', 'Hóa học'); click('Lưu vào danh mục');
  await screen.findByText('Đã thêm Hóa học.');
  click('Tiếp tục');
  fireEvent.click(screen.getByText(/Thêm trường tại tỉnh/));
  fill('Tên trường', 'Trường B'); fill('Địa chỉ', 'Địa chỉ B');
  fireEvent.click(screen.getAllByText('Lưu vào danh mục')[1]);
  await screen.findByText('Đã thêm Trường B.');
  expect(screen.getByDisplayValue('Lớp thường')).toBeVisible();
  fill(/Chọn trường cho Lớp thường/, 'added');
  expect(screen.getByRole('heading', { name: 'Trường B' })).toBeVisible();
});

it('khôi phục bản nháp, giữ dữ liệu khi quay lại và gửi một lệnh cho hướng không chuyên', async () => {
  vi.stubGlobal('scrollTo', vi.fn());
  vi.stubGlobal('localStorage', sessionStorage);
  const submit = vi.fn();
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (options.method === 'POST') {
      submit(url, JSON.parse(String(options.body)));
      return reply({ id: 'r' });
    }
    return reply(submit.mock.calls.length ? readyWorkspace : workspace);
  }));
  const first = mount('/academic/setup');
  await screen.findByLabelText('Tên kỳ thi');
  click('Tiếp tục');
  expect(screen.getByText(/Nhập tên kỳ thi/)).toBeVisible();
  fill('Tên kỳ thi', 'Thi thử'); fill('Năm tuyển sinh', '2027'); fill(/Phạm vi quy chế/, 'PROVINCE');
  fill(/Mã tỉnh\/thành/, '79'); fill(/Đơn vị ra đề/, 'Sở'); fill(/Căn cứ quy chế/, 'Quy chế A');
  click('Tiếp tục'); click('+ Bài thi chung');
  fill(/^Môn học/, 'math'); fill('Tên bài thi', 'Toán chung'); fill('Thời gian (phút)', '90');
  fill('Điểm tối đa', '10'); fill('Hệ số', '1');
  click('Lưu nháp');
  first.unmount();
  mount('/academic/setup');
  expect(await screen.findByDisplayValue('Toán chung')).toBeVisible();
  click('Quay lại');
  expect(screen.getByDisplayValue('Thi thử')).toBeVisible();
  click('Tiếp tục'); click('Tiếp tục');
  fill(/^Trường/, 's'); click('+ Thêm hướng tuyển sinh');
  fill('Tên lớp chuyên hoặc hướng không chuyên', 'Lớp thường');
  click('Tiếp tục'); click('Xác nhận quy chế, hệ số và tạo học liệu');
  await screen.findByText(/Đã lưu cấu hình tuyển sinh/);
  expect(submit).toHaveBeenCalledTimes(1);
  expect(submit).toHaveBeenCalledWith('/api/academic/admissions', expect.objectContaining({
    directions: [{ schoolId: 's', name: 'Lớp thường', papers: [{ id: expect.any(String), isRequired: true, weight: 1 }] }]
  }));
});

it('mở đúng ngữ cảnh biên soạn và chặn công bố bản nháp', async () => {
  const create = vi.fn();
  vi.stubGlobal('fetch', vi.fn(async (url: string, options: RequestInit) => {
    if (url.endsWith('/flow/')) { create(JSON.parse(String(options.body))); return reply({ id: 'f' }); }
    return reply(readyWorkspace);
  }));
  const page = mount('/academic/materials?id=r');
  fireEvent.click(await screen.findByRole('button', { name: 'Biên soạn' }));
  await screen.findByText('?flowId=f&admission=r');
  expect(create).toHaveBeenCalledWith(expect.objectContaining({
    schoolId: 's', trackId: 't', componentId: 'paper', curriculumVersionId: 'v', subject: 'Toán', year: 2027
  }));
  page.unmount();
  mount('/academic/release?id=r');
  expect(await screen.findByRole('button', { name: 'Công bố cho học sinh' })).toBeDisabled();
  expect(screen.getByText('Chưa duyệt học liệu')).toBeVisible();
});

it('học sinh mở đúng phiên bản theo trường và hướng bằng phiên đăng nhập học sinh', async () => {
  sessionStorage.setItem('tpai-student-token', 'student-test');
  vi.stubGlobal('confirm', () => true);
  let selected = false;
  const api = vi.fn(async (url: string, options: RequestInit) => {
    expect((options.headers as Headers).get('Authorization')).toBe('Bearer student-test');
    if (url === '/api/student/programs/offer/select' && options.method === 'POST') selected = true;
    return reply(url.includes('?') ? [{ title: 'Phương trình', body: 'Bài đã duyệt' }] : [{ ...program, selected, papers: [{ ...program.papers[0], ready: true }] }]);
  });
  vi.stubGlobal('fetch', api);
  mount('/student');
  await screen.findByRole('combobox');
  fill('Trường, năm và hướng tuyển sinh', 'offer');
  expect(screen.queryByText('Mở học liệu Toán chung')).toBeNull();
  click('Chọn hướng này để học');
  fireEvent.click(await screen.findByRole('button', { name: 'Mở học liệu Toán chung' }));
  await waitFor(() => expect(api).toHaveBeenCalledWith('/api/student/programs?offeringId=offer&curriculumId=v', expect.anything()));
  fireEvent.click(await screen.findByText('Phương trình'));
  expect(screen.getByText('Bài đã duyệt')).toBeVisible();
});

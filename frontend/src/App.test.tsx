import { render, screen, waitFor, within, fireEvent } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import App from './App';
import type { School } from './lib/types';
import { Modal } from './components/ui/Modal';
import { useState } from 'react';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function stubAuthenticatedFetch(respond: (path: string, init?: RequestInit) => Response) {
  sessionStorage.setItem('tpai-academic-token', 'test-token');
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const path = String(input);
    if (path.endsWith('/api/academic/me')) {
      return jsonResponse({ id: 'user-1', email: 'manager@example.test', fullName: 'Quản lý', roles: ['ACADEMIC_MANAGER'] });
    }
    return respond(path, init);
  }));
}

function ModalFocusHarness() {
  const [value, setValue] = useState('');
  const [open, setOpen] = useState(false);
  return <>
    <button type="button" onClick={() => setOpen(true)}>Open modal</button>
    <Modal open={open} onClose={() => setOpen(false)} title="Interactive modal">
      <input aria-label="Modal value" value={value} onChange={(event) => setValue(event.target.value)} />
    </Modal>
  </>;
}

describe('Academic workspace routes and authentication', () => {
  // Cold transformation of KaTeX belongs to module setup, outside login assertions.
  beforeAll(async () => { await import('./features/review/ReviewPage'); });

  beforeEach(() => {
    window.history.replaceState({}, '', '/academic');
    sessionStorage.clear();
    vi.unstubAllGlobals();
  });

  it('keeps login copy legible and preserves keyboard focus order', async () => {
    const user = userEvent.setup();
    render(<App />);

    const email = await screen.findByLabelText(/Email/);
    const password = screen.getByLabelText(/Mật khẩu/);
    const submit = screen.getByRole('button', { name: 'Đăng nhập' });

    await user.tab();
    expect(email).toHaveFocus();
    await user.tab();
    expect(password).toHaveFocus();
    await user.tab();
    expect(submit).toHaveFocus();
    expect(document.querySelector('.login-intro .eyebrow')).toHaveStyle({ color: '#475569' });
  });

  it('keeps unauthenticated users on the login screen for a protected route', async () => {
    window.history.replaceState({}, '', '/academic/review');
    render(<App />);

    expect(await screen.findByRole('heading', { name: 'Đăng nhập Quản lý học thuật' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Hàng đợi duyệt' })).not.toBeInTheDocument();
  });

  it('logs in and reaches the requested protected route', async () => {
    const user = userEvent.setup();
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const path = String(input);
      if (path.endsWith('/api/academic/auth/login')) {
        return jsonResponse({
          accessToken: 'test-token',
          expiresAt: '2030-01-01T00:00:00Z',
          user: { id: 'user-1', email: 'manager@example.test', fullName: 'Quản lý', roles: ['ACADEMIC_MANAGER'] }
        });
      }
      if (path.endsWith('/api/academic/me')) {
        return jsonResponse({ id: 'user-1', email: 'manager@example.test', fullName: 'Quản lý', roles: ['ACADEMIC_MANAGER'] });
      }
      if (path.endsWith('/api/academic/questions')) return jsonResponse([]);
      if (path.endsWith('/api/academic/curricula')) return jsonResponse([]);
      if (path.endsWith('/api/academic/schools')) return jsonResponse([]);
      if (path.endsWith('/api/academic/rulesets')) return jsonResponse([]);
      if (path.endsWith('/api/academic/tracks')) return jsonResponse([]);
      if (path.endsWith('/api/academic/subjects')) return jsonResponse([]);
      if (path.endsWith('/api/academic/domains')) return jsonResponse([]);
      if (path.endsWith('/api/academic/topics')) return jsonResponse([]);
      if (path.endsWith('/api/academic/skills')) return jsonResponse([]);
      if (path.endsWith('/api/academic/sources')) return jsonResponse([]);
      if (path.endsWith('/api/academic/generation-jobs')) return jsonResponse([]);
      if (path.endsWith('/api/academic/skill-prerequisites')) return jsonResponse([]);
      if (path.endsWith('/health')) return jsonResponse({ status: 'ok' });
      if (path.endsWith('/ready')) return jsonResponse({ status: 'ready', database: 'ready' });
      if (path.includes('/api/academic/deeptutor/readiness')) return jsonResponse({ status: 'BLOCKED', probes: [], blockedReasons: [] });
      return jsonResponse({ error: 'Not found' }, 404);
    }));
    window.history.replaceState({}, '', '/academic/review');
    render(<App />);

    await user.type(await screen.findByLabelText(/Email/), 'manager@example.test');
    await user.type(screen.getByLabelText(/Mật khẩu/), 'valid-password');
    await user.click(screen.getByRole('button', { name: 'Đăng nhập' }));

    expect(await screen.findByRole('heading', { name: 'Hàng đợi duyệt' })).toBeInTheDocument();
    await waitFor(() => expect(sessionStorage.getItem('tpai-academic-token')).toBe('test-token'));
  });

  it('shows the backend login reason instead of mislabeling invalid credentials as an expired session', async () => {
    const user = userEvent.setup();
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      if (String(input).endsWith('/api/academic/auth/login')) {
        return jsonResponse({ error: 'Thông tin đăng nhập không đúng hoặc tài khoản bị khóa.', code: 'UNAUTHORIZED' }, 401);
      }
      return jsonResponse({ error: 'Not found' }, 404);
    }));

    render(<App />);
    await user.type(await screen.findByLabelText(/Email/), 'academic.manager@talentprep.local');
    await user.type(screen.getByLabelText(/Mật khẩu/), 'wrong-password');
    await user.click(screen.getByRole('button', { name: 'Đăng nhập' }));

    expect(await screen.findByText('Thông tin đăng nhập không đúng hoặc tài khoản bị khóa.')).toBeVisible();
    expect(screen.queryByText('Phiên đăng nhập đã hết hạn hoặc không hợp lệ. Vui lòng đăng nhập lại.')).not.toBeInTheDocument();
  });

  it('renders a coherent not-found page for unknown workspace routes', async () => {
    sessionStorage.setItem('tpai-academic-token', 'test-token');
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const path = String(input);
      if (path.endsWith('/api/academic/me')) {
        return jsonResponse({ id: 'user-1', email: 'manager@example.test', fullName: 'Quản lý', roles: ['ACADEMIC_MANAGER'] });
      }
      return jsonResponse([], 200);
    }));
    window.history.replaceState({}, '', '/academic/unknown');
    render(<App />);

    expect(await screen.findByRole('heading', { name: 'Không tìm thấy trang' })).toBeInTheDocument();
  });

  it('creates a school from its empty state using the API payload', async () => {
    const user = userEvent.setup();
    const schools: School[] = [];
    const fetchMock = vi.fn((path: string, init?: RequestInit) => {
      if (path.endsWith('/api/academic/schools')) {
        if (init?.method === 'POST') {
          const body = JSON.parse(String(init.body)) as { code: string; name: string };
          const school: School = {
            id: 'school-1', code: body.code, name: body.name, provinceCode: null, address: null,
            schoolType: 'UNKNOWN', managingAuthority: null, isActive: true,
            createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z'
          };
          schools.push(school);
          return jsonResponse(school, 201);
        }
        return jsonResponse(schools);
      }
      return jsonResponse([], 200);
    });
    stubAuthenticatedFetch(fetchMock);
    window.history.replaceState({}, '', '/academic/schools');
    render(<App />);

    await user.click(await screen.findByRole('button', { name: 'Tạo trường đầu tiên' }));
    expect(await screen.findByRole('dialog', { name: 'Thêm trường học' })).toBeInTheDocument();
    await user.type(screen.getByLabelText(/Mã trường/), 'TRUONG-MOI');
    await user.type(screen.getByLabelText(/Tên trường/), 'Trường mới');
    await user.click(screen.getByRole('button', { name: 'Tạo trường' }));
    expect(await screen.findByText('Đã tạo trường học.')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(expect.stringContaining('/api/academic/schools'), expect.objectContaining({ method: 'POST', body: expect.stringContaining('TRUONG-MOI') }));
  });

  it('keeps modal focus while controlled fields update', async () => {
    const user = userEvent.setup();
    render(<ModalFocusHarness />);
    await user.click(screen.getByRole('button', { name: 'Open modal' }));
    const input = screen.getByRole('textbox', { name: 'Modal value' });
    await user.type(input, 'nhap-lieu');
    expect(input).toHaveValue('nhap-lieu');
    expect(input).toHaveFocus();
  });

  it('keeps the optional step score valid at its default value', async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn((path: string) => path.endsWith('/api/academic/questions') ? jsonResponse([]) : jsonResponse([]));
    stubAuthenticatedFetch(fetchMock);
    window.history.replaceState({}, '', '/academic/questions');
    render(<App />);
    await user.click(await screen.findByRole('button', { name: 'Soạn câu hỏi' }));
    const score = await screen.findByLabelText('Điểm tối đa');
    expect(score).toBeValid();
    expect(score).toHaveValue(1);
  });

  it('shows only questions awaiting review by default', async () => {
    stubAuthenticatedFetch(() => jsonResponse([]));
    window.history.replaceState({}, '', '/academic/review');
    render(<App />);

    expect(await screen.findByRole('heading', { name: 'Hàng đợi duyệt' })).toBeInTheDocument();
    expect(screen.getByLabelText('Lọc trạng thái')).toHaveValue('IN_REVIEW');
  });

  it('creates a province-scoped RuleSet without a trim error', async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn((path: string, init?: RequestInit) => {
      if (path.endsWith('/api/academic/rulesets') && init?.method === 'POST') {
        return jsonResponse({ id: 'ruleset-1' }, 201);
      }
      return jsonResponse([]);
    });
    stubAuthenticatedFetch(fetchMock);
    window.history.replaceState({}, '', '/academic/exams');
    render(<App />);

    await user.click(await screen.findByRole('button', { name: 'Tạo RuleSet' }));
    await user.type(screen.getByLabelText(/Mã RuleSet/), 'TS10_HCM_2026');
    fireEvent.change(screen.getByLabelText(/Tên RuleSet/), { target: { value: 'Cấu trúc kỳ thi tuyển sinh lớp 10' } });
    await user.selectOptions(screen.getByLabelText(/Phạm vi/), 'PROVINCE');
    await user.type(screen.getByLabelText(/Mã tỉnh\/thành phố/), '79');
    fireEvent.change(screen.getByLabelText(/Căn cứ/), { target: { value: 'Thông báo tham chiếu' } });
    await user.click(screen.getByRole('button', { name: 'Lưu cấu hình' }));

    const createRequest = fetchMock.mock.calls.find(([path, init]) => path.endsWith('/api/academic/rulesets') && init?.method === 'POST');
    const visibleError = screen.queryByText("Cannot read properties of undefined (reading 'trim')")?.textContent;
    expect(createRequest, `Province-scoped RuleSet save did not send a POST. Visible error: ${visibleError ?? 'none'}`).toBeDefined();
    expect(JSON.parse(String(createRequest?.[1]?.body))).toMatchObject({
      scopeType: 'PROVINCE',
      provinceCode: '79',
      targetSchoolName: null,
      sourceReference: 'Thông báo tham chiếu'
    });
    expect(await screen.findByText('Đã tạo RuleSet nháp.')).toBeInTheDocument();
    expect(screen.queryByText("Cannot read properties of undefined (reading 'trim')")).not.toBeInTheDocument();
  });

  it('creates a skill when its optional learning objective is blank', async () => {
    const user = userEvent.setup();
    const topic = { id: 'topic-1', domainId: 'domain-1', code: 'PHUONG_TRINH', name: 'Phương trình' };
    const fetchMock = vi.fn((path: string, init?: RequestInit) => {
      if (path.endsWith('/api/academic/topics')) return jsonResponse([topic]);
      if (path.endsWith('/api/academic/skills') && init?.method === 'POST') return jsonResponse({ id: 'skill-1' }, 201);
      return jsonResponse([]);
    });
    stubAuthenticatedFetch(fetchMock);
    window.history.replaceState({}, '', '/academic/knowledge');
    render(<App />);

    await user.click((await screen.findAllByRole('button', { name: 'Thêm kỹ năng' }))[0]);
    const dialog = await screen.findByRole('dialog', { name: 'Thêm kỹ năng' });
    await user.selectOptions(within(dialog).getByLabelText(/Chủ đề/), 'topic-1');
    await user.type(within(dialog).getByLabelText(/Mã kỹ năng/), 'TOAN9_HEPT');
    fireEvent.change(within(dialog).getByLabelText(/Tên kỹ năng/), { target: { value: 'Giải hệ phương trình bằng phương pháp thế' } });
    await user.clear(within(dialog).getByLabelText(/Độ khó/));
    await user.type(within(dialog).getByLabelText(/Độ khó/), '3');
    await user.click(within(dialog).getByRole('button', { name: 'Lưu' }));

    const createRequest = fetchMock.mock.calls.find(([path, init]) => path.endsWith('/api/academic/skills') && init?.method === 'POST');
    const visibleError = screen.queryByText("Cannot read properties of undefined (reading 'trim')")?.textContent;
    expect(createRequest, `Creating a skill with no learning objective did not send a POST. Visible error: ${visibleError ?? 'none'}`).toBeDefined();
    expect(JSON.parse(String(createRequest?.[1]?.body))).toMatchObject({
      topicId: 'topic-1',
      code: 'TOAN9_HEPT',
      name: 'Giải hệ phương trình bằng phương pháp thế',
      gradeLevel: 9,
      difficultyTier: 3,
      learningObjective: null
    });
    expect(await screen.findByText('Đã thêm kỹ năng.')).toBeInTheDocument();
    expect(screen.queryByText("Cannot read properties of undefined (reading 'trim')")).not.toBeInTheDocument();
  });

});

it('xác thực lại khi mở phiên mới, không dùng cache của quản lý trước', async () => {
  window.history.replaceState({}, '', '/academic/missing');
  stubAuthenticatedFetch(() => jsonResponse([]));
  const first = render(<App />);
  await screen.findByText('Không tìm thấy trang');
  first.unmount();

  sessionStorage.setItem('tpai-academic-token', 'expired-session');
  vi.stubGlobal('fetch', vi.fn(async () => jsonResponse({},401)));
  render(<App />);
  expect(await screen.findByLabelText(/Email/)).toBeVisible();
  expect(screen.queryByText('Không tìm thấy trang')).toBeNull();
});

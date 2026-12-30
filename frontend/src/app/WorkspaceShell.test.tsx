import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import App from '../App';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function stubAcademicSession() {
  sessionStorage.setItem('tpai-academic-token', 'mgr-token');
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const path = String(input);
    if (path.endsWith('/api/academic/me')) {
      return jsonResponse({ id: 'mgr-1', email: 'manager@example.test', fullName: 'Quản lý Học thuật', roles: ['ACADEMIC_MANAGER'] });
    }
    if (path.endsWith('/api/academic/admissions')) return jsonResponse({ userId: 'mgr-1', reports: [] });
    if (path.includes('/api/academic/flow/wards')) return jsonResponse([]);
    if (path.includes('/api/academic/flow/places')) return jsonResponse([]);
    if (path.includes('/api/academic/flow/')) return jsonResponse([]);
    return jsonResponse([]);
  }));
}

describe('Phase 4 Left-Sidebar UX Redesign (Mandatory Left Sidebar, No Horizontal Primary Nav)', () => {
  beforeEach(() => {
    sessionStorage.clear();
    vi.unstubAllGlobals();
  });

  it('preserves the LEFT sidebar with 5 primary routes + collapsed Quản trị nâng cao, and keeps top header free of primary navigation', async () => {
    const user = userEvent.setup();
    stubAcademicSession();
    window.history.replaceState({}, '', '/academic');
    render(<App />);

    // 1. Left sidebar exists as <aside> with primary navigation
    const aside = await screen.findByRole('complementary', { name: 'Thanh điều hướng' });
    const nav = within(aside).getByRole('navigation', { name: 'Điều hướng học thuật' });

    expect(within(nav).getByRole('link', { name: 'Tổng quan học thuật' })).toHaveAttribute('href', '/academic');
    expect(within(nav).getByRole('link', { name: '1. Thiết lập tuyển sinh' })).toHaveAttribute('href', '/academic/setup');
    expect(within(nav).getByRole('link', { name: '2. Biên soạn học liệu' })).toHaveAttribute('href', '/academic/materials');
    expect(within(nav).getByRole('link', { name: '3. Duyệt và xuất bản' })).toHaveAttribute('href', '/academic/release');
    expect(within(nav).getByRole('link', { name: 'Hoạt động tương tác' })).toHaveAttribute('href', '/academic/interactive');
    expect(within(nav).getByRole('link', { name: 'Tích hợp dịch vụ' })).toHaveAttribute('href', '/academic/settings/integrations');

    // Old noisy first-class links are removed from primary sidebar
    expect(within(nav).queryByRole('link', { name: 'Tổng quan' })).not.toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'AI Studio' })).not.toBeInTheDocument();

    // 2. Quản trị nâng cao is collapsed by default and reveals historic tools on click
    const advancedToggle = within(nav).getByRole('button', { name: /Quản trị nâng cao/i });
    expect(advancedToggle).toHaveAttribute('aria-expanded', 'false');
    expect(within(nav).queryByRole('link', { name: 'Danh mục trường học' })).not.toBeInTheDocument();

    await user.click(advancedToggle);
    expect(advancedToggle).toHaveAttribute('aria-expanded', 'true');
    expect(within(nav).getByRole('link', { name: 'Danh mục trường học' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Quy chế tuyển sinh' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Kiểm duyệt' })).toHaveAttribute('href', '/academic/review');
    expect(within(nav).getByRole('link', { name: 'Kho kiến thức' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Chương trình học' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Ngân hàng câu hỏi' })).toBeInTheDocument();

    // 3. Top bar NEVER repeats PR #8 horizontal primary navigation
    const header = screen.getAllByRole('banner').find(element => element.classList.contains('workspace-topbar'))!;
    expect(within(header).queryByRole('link', { name: '2. Biên soạn học liệu' })).not.toBeInTheDocument();
    expect(within(header).queryByRole('link', { name: 'Hoạt động tương tác' })).not.toBeInTheDocument();
    expect(within(header).queryByRole('link', { name: 'Kiểm duyệt' })).not.toBeInTheDocument();

    // 4. Desktop collapse toggle works
    const collapseBtn = within(header).getByRole('button', { name: /Thu gọn thanh điều hướng/i });
    await user.click(collapseBtn);
    expect(aside.className).toContain('workspace-sidebar-collapsed');
  });

  it('safely redirects legacy /academic/ai-studio to standalone authoring without breaking job history', async () => {
    stubAcademicSession();
    window.history.replaceState({}, '', '/academic/ai-studio');
    render(<App />);

    await screen.findByRole('complementary', { name: 'Thanh điều hướng' });
    expect(window.location.pathname).toBe('/academic/materials/author');
  });
});

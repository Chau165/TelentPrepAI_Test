import { describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { WorkspaceShell } from './WorkspaceShell';
import type { MeInfo } from '../lib/types';

const manager = {
  fullName: 'Quản lý QA',
  email: 'qa@example.test',
  roles: ['ACADEMIC_MANAGER']
} as MeInfo;

function renderWorkspace(onSignOut = vi.fn()) {
  return render(
    <MemoryRouter initialEntries={['/academic']}>
      <WorkspaceShell user={manager} onSignOut={onSignOut}>
        <h1>Biên soạn chương trình</h1>
      </WorkspaceShell>
    </MemoryRouter>
  );
}

describe('Main Flow 1 focused workspace navigation', () => {
  it('shows a single primary authoring route without the old multi-section sidebar', () => {
    renderWorkspace();
    const primary = screen.getByRole('navigation', { name: 'Điều hướng chính' });
    const links = within(primary).getAllByRole('link');
    expect(links).toHaveLength(1);
    expect(links[0]).toHaveAttribute('href', '/academic');
    expect(screen.getByRole('link', { name: 'Dịch vụ' })).toHaveAttribute(
      'href', '/academic/settings/integrations'
    );
    expect(screen.queryByRole('complementary', { name: 'Thanh điều hướng' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'AI Studio' })).not.toBeInTheDocument();
    expect(screen.getByRole('main')).toContainElement(
      screen.getByRole('heading', { name: 'Biên soạn chương trình' })
    );
  });

  it('keeps historic manual tools in an explicitly secondary disclosure', async () => {
    const user = userEvent.setup();
    renderWorkspace();
    await user.click(screen.getByText('Công cụ nâng cao'));
    const advanced = screen.getByRole('navigation', { name: 'Công cụ quản trị dữ liệu cũ' });
    expect(within(advanced).getByRole('link', { name: 'Trường học' })).toHaveAttribute(
      'href', '/academic/schools'
    );
    expect(within(advanced).getByRole('link', { name: 'Kho kiến thức' })).toBeInTheDocument();
    expect(within(advanced).queryByRole('link', { name: 'AI Studio' })).not.toBeInTheDocument();
  });

  it('preserves manager sign-out', async () => {
    const user = userEvent.setup();
    const onSignOut = vi.fn();
    renderWorkspace(onSignOut);
    await user.click(screen.getByRole('button', { name: 'Tài khoản và đăng xuất' }));
    await user.click(screen.getByRole('menuitem', { name: 'Đăng xuất' }));
    expect(onSignOut).toHaveBeenCalledTimes(1);
  });
});

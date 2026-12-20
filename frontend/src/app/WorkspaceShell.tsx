import React, { useState } from 'react';
import { NavLink } from 'react-router-dom';
import {
  Activity, BookOpen, ChevronDown, LogOut, Settings2
} from 'lucide-react';
import type { MeInfo } from '../lib/types';

/**
 * Main Flow 1 is the primary workspace. Legacy manual-management screens remain
 * reachable only through the secondary tools disclosure while historic records
 * and API consumers are being assessed. No duplicate AI generation entry point.
 */
const advancedTools = [
  { to: '/academic/schools', label: 'Trường học' },
  { to: '/academic/exams', label: 'Kỳ thi & cấu hình' },
  { to: '/academic/knowledge', label: 'Kho kiến thức' },
  { to: '/academic/curricula', label: 'Chương trình cũ' },
  { to: '/academic/sources', label: 'Nguồn tài liệu cũ' },
  { to: '/academic/questions', label: 'Ngân hàng câu hỏi' },
  { to: '/academic/review', label: 'Duyệt câu hỏi' }
] as const;

const initials = (name: string) =>
  name.split(/\s+/).filter(Boolean).slice(-2).map((part) => part[0]).join('').toLocaleUpperCase('vi-VN') || 'TP';

export const WorkspaceShell: React.FC<{
  user: MeInfo;
  onSignOut: () => void;
  children: React.ReactNode;
}> = ({ user, onSignOut, children }) => {
  const [profileOpen, setProfileOpen] = useState(false);

  return (
    <div className="workspace-frame">
      <a className="skip-link" href="#main-content">Chuyển đến nội dung chính</a>
      <header className="workspace-topbar">
        <NavLink to="/academic" end className="workspace-brand-link" aria-label="TalentPrep - Biên soạn học thuật">
          <span className="brand-mark brand-mark-small" aria-hidden="true">TP</span>
          <span className="workspace-brand-text">
            <strong>TalentPrep</strong>
            <span>Không gian học thuật</span>
          </span>
        </NavLink>

        <nav className="workspace-primary-nav" aria-label="Điều hướng chính">
          <NavLink
            to="/academic"
            end
            className={({ isActive }) => 'workspace-primary-link' + (isActive ? ' is-active' : '')}
          >
            <BookOpen aria-hidden className="h-4 w-4" />
            Biên soạn chương trình
          </NavLink>
        </nav>

        <div className="workspace-header-actions">
          <details className="workspace-advanced">
            <summary>
              <Settings2 aria-hidden className="h-4 w-4" />
              <span>Công cụ nâng cao</span>
              <ChevronDown aria-hidden className="h-3.5 w-3.5" />
            </summary>
            <nav className="workspace-advanced-menu" aria-label="Công cụ quản trị dữ liệu cũ">
              <p>Chỉ dùng khi cần kiểm tra hoặc bảo trì dữ liệu cũ.</p>
              {advancedTools.map(({ to, label }) => (
                <NavLink key={to} to={to} className="workspace-advanced-link">{label}</NavLink>
              ))}
            </nav>
          </details>

          <NavLink to="/academic/settings/integrations" className="service-status-link">
            <Activity aria-hidden className="h-4 w-4" />
            <span>Dịch vụ</span>
          </NavLink>

          <div className="relative">
            <button
              type="button"
              aria-haspopup="menu"
              aria-expanded={profileOpen}
              onClick={() => setProfileOpen((value) => !value)}
              className="profile-trigger"
              aria-label="Tài khoản và đăng xuất"
            >
              <span className="avatar-circle avatar-circle-small" aria-hidden="true">{initials(user.fullName)}</span>
              <span className="workspace-user-name">{user.fullName}</span>
              <ChevronDown aria-hidden className="h-4 w-4 text-slate-500" />
            </button>
            {profileOpen && (
              <div role="menu" className="profile-menu">
                <div className="border-b border-slate-100 px-3 py-2">
                  <p className="truncate text-xs font-semibold text-slate-800">{user.email}</p>
                  <p className="mt-1 text-[11px] text-slate-500">{user.roles.join(' · ')}</p>
                </div>
                <button
                  type="button"
                  role="menuitem"
                  className="profile-menu-item"
                  onClick={() => { setProfileOpen(false); onSignOut(); }}
                >
                  <LogOut aria-hidden className="h-4 w-4" />
                  Đăng xuất
                </button>
              </div>
            )}
          </div>
        </div>
      </header>

      <main id="main-content" tabIndex={-1} className="workspace-content">
        {children}
        <footer className="workspace-footer">
          <span>TalentPrep AI · Biên soạn học thuật</span>
          <span>Từ tài liệu nguồn đến bài học được duyệt</span>
        </footer>
      </main>
    </div>
  );
};

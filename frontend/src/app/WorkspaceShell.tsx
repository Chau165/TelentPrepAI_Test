import React, { useState } from 'react';
import type { LucideIcon } from 'lucide-react';
import { NavLink, useLocation } from 'react-router-dom';
import {
  Activity, BookCopy, BookOpen, Building2, ChevronDown, ClipboardCheck, FileStack,
  GraduationCap, LayoutDashboard, Library, LogOut, Menu, Network, PanelLeftClose,
  PanelLeftOpen, Settings2, X
} from 'lucide-react';
import type { MeInfo } from '../lib/types';
import { Drawer } from '../components/ui/Modal';
import { classNames } from '../components/ui/primitives';

interface NavigationItem {
  label: string;
  to: string;
  icon: LucideIcon;
  end?: boolean;
}

const navSections: Array<{ title: string; items: NavigationItem[] }> = [
  {
    title: 'TỔNG QUAN',
    items: [{ label: 'Biên soạn học thuật', to: '/academic', icon: BookOpen, end: true },
      { label: 'Tổng quan', to: '/academic/overview', icon: LayoutDashboard }]
  },
  {
    title: 'QUẢN LÝ NÂNG CAO',
    items: [
      { label: 'Trường học', to: '/academic/schools', icon: Building2 },
      { label: 'Kỳ thi & cấu hình', to: '/academic/exams', icon: GraduationCap },
      { label: 'Kho kiến thức', to: '/academic/knowledge', icon: Network },
      { label: 'Chương trình học', to: '/academic/curricula', icon: BookCopy },
      { label: 'Nguồn tài liệu', to: '/academic/sources', icon: FileStack }
    ]
  },
  {
    title: 'BIÊN SOẠN & KIỂM DUYỆT',
    items: [
      { label: 'AI Studio', to: '/academic/ai-studio', icon: BookOpen },
      { label: 'Ngân hàng câu hỏi', to: '/academic/questions', icon: Library },
      { label: 'Hàng đợi duyệt', to: '/academic/review', icon: ClipboardCheck }
    ]
  },
  {
    title: 'HỆ THỐNG',
    items: [{ label: 'Tích hợp dịch vụ', to: '/academic/settings/integrations', icon: Settings2 }]
  }
];

function Navigation({ onNavigate, collapsed = false }: { onNavigate?: () => void; collapsed?: boolean }) {
  return (
    <nav aria-label="Điều hướng học thuật" className="space-y-5">
      {navSections.map((section) => (
        <div key={section.title}>
          {!collapsed && <h2 className="mb-2 px-3 text-[10px] font-bold tracking-[0.12em] text-slate-400">{section.title}</h2>}
          <ul className="space-y-1">
            {section.items.map(({ label, to, icon: Icon, end }) => (
              <li key={to}>
                <NavLink
                  to={to}
                  end={end}
                  title={collapsed ? label : undefined}
                  aria-label={label}
                  onClick={onNavigate}
                  className={({ isActive }) => classNames(
                    'group flex min-h-10 items-center gap-3 rounded-md px-3 text-sm font-medium transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-500',
                    isActive ? 'bg-brand-50 text-brand-800' : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900',
                    collapsed && 'justify-center px-2'
                  )}
                >
                  <Icon aria-hidden className="h-[18px] w-[18px] shrink-0" />
                  {!collapsed && <span className="truncate">{label}</span>}
                </NavLink>
              </li>
            ))}
          </ul>
        </div>
      ))}
    </nav>
  );
}

const initials = (name: string) => name.split(/\s+/).filter(Boolean).slice(-2).map((part) => part[0]).join('').toLocaleUpperCase('vi-VN');

export const WorkspaceShell: React.FC<{ user: MeInfo; onSignOut: () => void; children: React.ReactNode }> = ({ user, onSignOut, children }) => {
  const [mobileOpen, setMobileOpen] = useState(false);
  const [collapsed, setCollapsed] = useState(false);
  const [profileOpen, setProfileOpen] = useState(false);
  const location = useLocation();
  const active = navSections.flatMap((section) => section.items)
    .filter((item) => location.pathname === item.to || (!item.end && location.pathname.startsWith(`${item.to}/`)))
    .sort((a, b) => b.to.length - a.to.length)[0];

  return (
    <div className="workspace-frame">
      <a className="skip-link" href="#main-content">Chuyển đến nội dung chính</a>
      <aside className={classNames('workspace-sidebar', collapsed && 'workspace-sidebar-collapsed')} aria-label="Thanh điều hướng">
        <div className="sidebar-brand">
          <div className="brand-mark brand-mark-small" aria-hidden="true">TP</div>
          {!collapsed && <div><p className="text-sm font-bold leading-tight text-slate-900">TalentPrep</p><p className="mt-0.5 text-[10px] font-medium tracking-wide text-slate-500">ACADEMIC WORKSPACE</p></div>}
        </div>
        <div className="sidebar-content"><Navigation collapsed={collapsed} /></div>
        <div className="sidebar-footer">
          <div className="flex items-center gap-3">
            <div className="avatar-circle" aria-hidden="true">{initials(user.fullName)}</div>
            {!collapsed && <div className="min-w-0 flex-1"><p className="truncate text-xs font-semibold text-slate-800">{user.fullName}</p><p className="truncate text-[11px] text-slate-500">Quản lý học thuật</p></div>}
            <button type="button" onClick={onSignOut} title="Đăng xuất" aria-label="Đăng xuất" className="icon-button"><LogOut aria-hidden className="h-4 w-4" /></button>
          </div>
        </div>
      </aside>

      <div className={classNames('workspace-main', collapsed && 'workspace-main-expanded')}>
        <header className="workspace-topbar">
          <div className="flex min-w-0 items-center gap-3">
            <button type="button" onClick={() => setMobileOpen(true)} aria-label="Mở điều hướng" className="icon-button lg:hidden"><Menu aria-hidden className="h-5 w-5" /></button>
            <button type="button" onClick={() => setCollapsed((value) => !value)} aria-label={collapsed ? 'Mở rộng thanh điều hướng' : 'Thu gọn thanh điều hướng'} className="icon-button hidden lg:flex">
              {collapsed ? <PanelLeftOpen aria-hidden className="h-4 w-4" /> : <PanelLeftClose aria-hidden className="h-4 w-4" />}
            </button>
            <div className="min-w-0">
              <p className="truncate text-xs text-slate-500">Không gian học thuật</p>
              <p className="truncate text-sm font-semibold text-slate-800">{active?.label ?? 'TalentPrep'}</p>
            </div>
          </div>
          <div className="flex items-center gap-3">
            <NavLink to="/academic/settings/integrations" className="service-status-link"><Activity aria-hidden className="h-3.5 w-3.5" /><span>Dịch vụ</span></NavLink>
            <div className="relative">
              <button type="button" aria-haspopup="menu" aria-expanded={profileOpen} onClick={() => setProfileOpen((value) => !value)} className="profile-trigger">
                <span className="avatar-circle avatar-circle-small" aria-hidden="true">{initials(user.fullName)}</span>
                <span className="hidden max-w-36 truncate text-sm font-medium text-slate-700 sm:block">{user.fullName}</span>
                <ChevronDown aria-hidden className="h-4 w-4 text-slate-500" />
              </button>
              {profileOpen && <div role="menu" className="profile-menu">
                <div className="border-b border-slate-100 px-3 py-2"><p className="truncate text-xs font-semibold text-slate-800">{user.email}</p><p className="mt-1 text-[11px] text-slate-500">{user.roles.join(' · ')}</p></div>
                <button type="button" role="menuitem" onClick={() => { setProfileOpen(false); onSignOut(); }} className="profile-menu-item"><LogOut aria-hidden className="h-4 w-4" />Đăng xuất</button>
              </div>}
            </div>
          </div>
        </header>
        <main id="main-content" tabIndex={-1} className="workspace-content">
          {children}
          <footer className="workspace-footer"><span>TalentPrep AI · Quản lý học thuật</span><span>Dữ liệu được lưu qua API hệ thống</span></footer>
        </main>
      </div>

      <Drawer open={mobileOpen} onClose={() => setMobileOpen(false)} title="Điều hướng học thuật" description="Chọn khu vực làm việc">
        <div className="mb-6 flex items-center gap-3 rounded-lg bg-slate-50 p-3"><div className="avatar-circle" aria-hidden="true">{initials(user.fullName)}</div><div className="min-w-0"><p className="truncate text-sm font-semibold text-slate-900">{user.fullName}</p><p className="truncate text-xs text-slate-500">{user.email}</p></div><button type="button" onClick={() => setMobileOpen(false)} className="icon-button ml-auto" aria-label="Đóng điều hướng"><X aria-hidden className="h-4 w-4" /></button></div>
        <Navigation onNavigate={() => setMobileOpen(false)} />
      </Drawer>
    </div>
  );
};

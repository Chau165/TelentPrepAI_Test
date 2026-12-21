import React, { useState } from 'react';
import type { LucideIcon } from 'lucide-react';
import { NavLink, useLocation } from 'react-router-dom';
import { BarChart3, BookOpen, LogOut, Menu, PanelLeftClose, PanelLeftOpen, Sparkles, X } from 'lucide-react';
import type { StudentInfo } from '../../lib/interactiveTypes';
import { Drawer } from '../../components/ui/Modal';
import { classNames } from '../../components/ui/primitives';

interface StudentNavItem {
  label: string;
  to: string;
  icon: LucideIcon;
  end?: boolean;
}

const studentNavItems: StudentNavItem[] = [
  { label: 'Bài học', to: '/student', icon: BookOpen, end: true },
  { label: 'Hoạt động', to: '/student/activities', icon: Sparkles },
  { label: 'Tiến độ', to: '/student/progress', icon: BarChart3 }
];

function StudentNavigation({ collapsed = false, onNavigate }: { collapsed?: boolean; onNavigate?: () => void }) {
  return (
    <nav aria-label="Điều hướng học sinh" className="space-y-1.5">
      {!collapsed && <p className="mb-2 px-3 text-[10px] font-bold tracking-[0.12em] text-slate-400">HỌC TẬP</p>}
      <ul className="space-y-1">
        {studentNavItems.map(({ label, to, icon: Icon, end }) => (
          <li key={to}>
            <NavLink
              to={to}
              end={end}
              title={collapsed ? label : undefined}
              aria-label={label}
              onClick={onNavigate}
              className={({ isActive }) => classNames(
                'flex min-h-10 items-center gap-3 rounded-md px-3 text-sm font-medium transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-500',
                isActive ? 'bg-emerald-50 text-emerald-900' : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900',
                collapsed && 'justify-center px-2'
              )}
            >
              <Icon aria-hidden className="h-[18px] w-[18px] shrink-0" />
              {!collapsed && <span className="truncate">{label}</span>}
            </NavLink>
          </li>
        ))}
      </ul>
    </nav>
  );
}

const initials = (name: string) => name.split(/\s+/).filter(Boolean).slice(-2).map((p) => p[0]).join('').toLocaleUpperCase('vi-VN');

export const StudentShell: React.FC<{ student: StudentInfo; onSignOut: () => void; children: React.ReactNode }> = ({
  student,
  onSignOut,
  children
}) => {
  const [mobileOpen, setMobileOpen] = useState(false);
  const [collapsed, setCollapsed] = useState(false);
  const location = useLocation();
  const active = studentNavItems
    .filter((item) => location.pathname === item.to || (!item.end && location.pathname.startsWith(`${item.to}/`)))
    .sort((a, b) => b.to.length - a.to.length)[0];

  return (
    <div className="workspace-frame">
      <a className="skip-link" href="#student-main-content">Chuyển đến nội dung học tập</a>
      <aside className={classNames('workspace-sidebar', collapsed && 'workspace-sidebar-collapsed')} aria-label="Thanh điều hướng học sinh">
        <div className="sidebar-brand">
          <div className="brand-mark brand-mark-small" style={{ background: '#047857' }} aria-hidden="true">TP</div>
          {!collapsed && (
            <div>
              <p className="text-sm font-bold leading-tight text-slate-900">TalentPrep</p>
              <p className="mt-0.5 text-[10px] font-medium tracking-wide text-emerald-700">CỔNG HỌC SINH</p>
            </div>
          )}
        </div>
        <div className="sidebar-content">
          <StudentNavigation collapsed={collapsed} />
        </div>
        <div className="sidebar-footer">
          <div className="flex items-center gap-3">
            <div className="avatar-circle" style={{ background: '#d1fae5', color: '#065f46' }} aria-hidden="true">
              {initials(student.fullName)}
            </div>
            {!collapsed && (
              <div className="min-w-0 flex-1">
                <p className="truncate text-xs font-semibold text-slate-800">{student.fullName}</p>
                <p className="truncate text-[11px] text-slate-500">Học sinh</p>
              </div>
            )}
            <button type="button" onClick={onSignOut} title="Đăng xuất" aria-label="Đăng xuất" className="icon-button">
              <LogOut aria-hidden className="h-4 w-4" />
            </button>
          </div>
        </div>
      </aside>

      <div className={classNames('workspace-main', collapsed && 'workspace-main-expanded')}>
        <header className="workspace-topbar">
          <div className="flex min-w-0 items-center gap-3">
            <button type="button" onClick={() => setMobileOpen(true)} aria-label="Mở điều hướng học sinh" className="icon-button lg:hidden">
              <Menu aria-hidden className="h-5 w-5" />
            </button>
            <button type="button" onClick={() => setCollapsed((v) => !v)} aria-label={collapsed ? 'Mở rộng thanh điều hướng' : 'Thu gọn thanh điều hướng'} className="icon-button hidden lg:flex">
              {collapsed ? <PanelLeftOpen aria-hidden className="h-4 w-4" /> : <PanelLeftClose aria-hidden className="h-4 w-4" />}
            </button>
            <div className="min-w-0">
              <p className="truncate text-xs text-slate-500">Không gian học tập</p>
              <p className="truncate text-sm font-semibold text-slate-800">{active?.label ?? 'Hoạt động tương tác'}</p>
            </div>
          </div>
          <div className="flex items-center gap-2 text-xs text-slate-600">
            <span className="hidden sm:inline font-medium">{student.fullName}</span>
            <button type="button" onClick={onSignOut} className="service-status-link">
              <LogOut aria-hidden className="h-3.5 w-3.5" />
              <span>Đăng xuất</span>
            </button>
          </div>
        </header>
        <main id="student-main-content" tabIndex={-1} className="workspace-content">
          {children}
        </main>
      </div>

      <Drawer open={mobileOpen} onClose={() => setMobileOpen(false)} title="Điều hướng học sinh" description="Chọn khu vực học tập">
        <div className="mb-5 flex items-center justify-between rounded-lg bg-emerald-50/70 p-3">
          <span className="text-sm font-semibold text-slate-900">{student.fullName}</span>
          <button type="button" onClick={() => setMobileOpen(false)} className="icon-button" aria-label="Đóng điều hướng">
            <X aria-hidden className="h-4 w-4" />
          </button>
        </div>
        <StudentNavigation onNavigate={() => setMobileOpen(false)} />
      </Drawer>
    </div>
  );
};

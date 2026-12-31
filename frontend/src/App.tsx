import React, { createContext, useContext, useEffect, useMemo, useState } from 'react';
import { QueryClient, QueryClientProvider, useQuery, useQueryClient } from '@tanstack/react-query';
import { BrowserRouter, Navigate, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router-dom';
import { academicApi, ApiError, getToken, setToken } from './lib/academicApi';
import type { MeInfo } from './lib/types';
import { ToastProvider } from './components/ui/Toast';
import { Button, FormField, InlineAlert, TextInput } from './components/ui/primitives';
import { toUserMessage } from './lib/format';
import { WorkspaceShell } from './app/WorkspaceShell';
import { OverviewPage } from './features/overview/OverviewPage';
import { SchoolsPage } from './features/schools/SchoolsPage';
import { ExamsPage } from './features/exams/ExamsPage';
import { Admissions } from './features/admissions/Admissions';
import { KnowledgePage } from './features/knowledge/KnowledgePage';
import { SourcesPage } from './features/sources/SourcesPage';
import { IntegrationsPage } from './features/settings/IntegrationsPage';
import { RequireStudentAuth, StudentAuthProvider } from './features/student/StudentAuth';
import './index.css';

const BlueprintPage = React.lazy(() => import('./features/blueprint/BlueprintPage').then(m => ({ default: m.BlueprintPage })));
const AcademicInteractivePage = React.lazy(() => import('./features/interactive/AcademicInteractivePage').then(m => ({ default: m.AcademicInteractivePage })));
const StudentActivitiesPage = React.lazy(() => import('./features/student/StudentPortalPages').then(m => ({ default: m.StudentActivitiesPage })));
const StudentActivityRunnerPage = React.lazy(() => import('./features/student/StudentPortalPages').then(m => ({ default: m.StudentActivityRunnerPage })));
const StudentProgressPage = React.lazy(() => import('./features/student/StudentPortalPages').then(m => ({ default: m.StudentProgressPage })));
const CurriculaPage = React.lazy(() => import('./features/curricula/CurriculaPage').then(m => ({ default: m.CurriculaPage })));
const CurriculumDetailPage = React.lazy(() => import('./features/curricula/CurriculaPage').then(m => ({ default: m.CurriculumDetailPage })));
const GenerationJobPage = React.lazy(() => import('./features/ai-studio/AiStudioPage').then(m => ({ default: m.GenerationJobPage })));
const ReviewPage = React.lazy(() => import('./features/review/ReviewPage').then(m => ({ default: m.ReviewPage })));
const QuestionsPage = React.lazy(() => import('./features/questions/QuestionsPage').then(m => ({ default: m.QuestionsPage })));

const createClient = () => new QueryClient({
  defaultOptions: {
    queries: { staleTime: 20_000, refetchOnWindowFocus: false, retry: 1 },
    mutations: { retry: 0 }
  }
});

interface AuthContextValue {
  token: string | null;
  setAuthenticated: (token: string, user: MeInfo) => void;
  signOut: () => void;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth(): AuthContextValue {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth phải được dùng trong workspace.');
  return value;
}

const AuthProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const queryClient = useQueryClient();
  const [token, setTokenState] = useState<string | null>(() => getToken());

  useEffect(() => {
    const clear = () => {
      setToken(null);
      setTokenState(null);
      queryClient.clear();
    };
    window.addEventListener('tpai:unauthorized', clear);
    return () => window.removeEventListener('tpai:unauthorized', clear);
  }, [queryClient]);

  const value = useMemo<AuthContextValue>(() => ({
    token,
    setAuthenticated: (nextToken, user) => {
      setToken(nextToken);
      setTokenState(nextToken);
      queryClient.setQueryData(['academic-me'], user);
    },
    signOut: () => {
      setToken(null);
      setTokenState(null);
      queryClient.clear();
    }
  }), [queryClient, token]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
};

const LoginPage: React.FC = () => {
  const { setAuthenticated, token } = useAuth();
  const location = useLocation();
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  React.useEffect(() => {
    if (token) navigate('/academic', { replace: true });
  }, [token, navigate]);

  const handleSubmit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const result = await academicApi.login(email.trim(), password);
      setAuthenticated(result.accessToken, result.user);
      const destination = (location.state as { from?: string } | null)?.from ?? (location.pathname === '/academic' ? '/academic' : location.pathname);
      navigate(destination, { replace: true });
    } catch (cause) {
      setError(cause instanceof ApiError && cause.status === 401 ? cause.message : toUserMessage(cause));
    } finally {
      setBusy(false);
      setPassword('');
    }
  };

  return (
    <main className="login-page">
      <div className="login-layout">
        <section className="login-intro">
          <div className="brand-mark" aria-hidden="true">TP</div>
          <p className="eyebrow">TALENTPREP · QUẢN TRỊ HỌC THUẬT</p>
          <h1>Không gian xây dựng chương trình học</h1>
          <p className="login-lede">Quản lý trường, cấu hình tuyển sinh, nguồn kiến thức, chương trình và ngân hàng câu hỏi trong một quy trình thống nhất.</p>
          <div className="login-trust"><span className="trust-dot" /> Đăng nhập bảo mật · Phân quyền theo vai trò</div>
        </section>
        <section className="login-card" aria-labelledby="login-title">
          <p className="eyebrow text-brand-700">BẮT ĐẦU PHIÊN LÀM VIỆC</p>
          <h2 id="login-title">Đăng nhập Quản lý học thuật</h2>
          <p className="mt-2 text-sm leading-relaxed text-slate-600">Dùng tài khoản được cấp quyền ACADEMIC_MANAGER hoặc PLATFORM_ADMIN.</p>
          <form className="mt-6 space-y-4" onSubmit={handleSubmit}>
            <FormField id="email" label="Email" required>
              <TextInput id="email" name="email" type="email" autoComplete="username" required value={email} onChange={(event) => setEmail(event.target.value)} />
            </FormField>
            <FormField id="password" label="Mật khẩu" required>
              <TextInput id="password" name="password" type="password" autoComplete="current-password" required value={password} onChange={(event) => setPassword(event.target.value)} />
            </FormField>
            {error && <InlineAlert tone="danger" title="Không thể đăng nhập">{error}</InlineAlert>}
            <Button className="w-full" type="submit" loading={busy}>Đăng nhập</Button>
          </form>
          <p className="mt-5 border-t border-slate-100 pt-4 text-xs leading-relaxed text-slate-500">Phiên đăng nhập được lưu trong phiên trình duyệt hiện tại. Không nhập mật khẩu DeepTutor hoặc 9Router tại đây.</p>
        </section>
      </div>
    </main>
  );
};

const RequireAuth: React.FC = () => {
  const { token, signOut } = useAuth();
  const me = useQuery({
    queryKey: ['academic-me'],
    queryFn: academicApi.me,
    enabled: !!token,
    staleTime: 60_000,
    retry: false
  });

  if (!token) return <LoginPage />;
  if (me.isPending) {
    return <main className="min-h-screen bg-slate-50 p-8"><div className="mx-auto max-w-lg"><p role="status" className="text-sm text-slate-600">Đang xác thực phiên làm việc…</p></div></main>;
  }
  if (me.isError || !me.data) return <LoginPage />;

  return <WorkspaceShell user={me.data} onSignOut={signOut}><Outlet /></WorkspaceShell>;
};

const NotFoundPage: React.FC = () => (
  <div className="mx-auto max-w-xl py-16 text-center">
    <p className="eyebrow">404 · KHÔNG TÌM THẤY</p>
    <h1 className="mt-2 text-2xl font-bold text-slate-900">Không tìm thấy trang</h1>
    <p className="mt-2 text-sm text-slate-600">Đường dẫn này không tồn tại hoặc đã được thay đổi.</p>
    <a className="button-link-primary mt-5 inline-flex" href="/academic">Về tổng quan học thuật</a>
  </div>
);

const RoutedApp: React.FC = () => (
  <Routes>
    <Route path="/" element={<Navigate to="/academic" replace />} />
    <Route path="/academic" element={<RequireAuth />}>
      <Route element={<WorkspaceShellRoute />}>
        <Route index element={new URLSearchParams(useLocation().search).has('flowId') ? <BlueprintPage /> : <Admissions mode="home" />} />
        <Route path="setup" element={<Admissions mode="setup" />} />
        <Route path="materials" element={<Admissions mode="materials" />} />
        <Route path="materials/author" element={<BlueprintPage />} />
        <Route path="release" element={<Admissions mode="release" />} />
        <Route path="subjects" element={<Admissions mode="subjects" />} />
        <Route path="papers" element={<Admissions mode="papers" />} />
        <Route path="interactive" element={<AcademicInteractivePage />} />
        <Route path="overview" element={<OverviewPage />} />
        <Route path="schools" element={<SchoolsPage />} />
        <Route path="exams" element={<ExamsPage />} />
        <Route path="knowledge" element={<KnowledgePage />} />
        <Route path="curricula" element={<CurriculaPage />} />
        <Route path="curricula/:id" element={<CurriculumDetailPage />} />
        <Route path="sources" element={<SourcesPage />} />
        <Route path="ai-studio" element={<Navigate to="/academic/materials/author" replace />} />
        <Route path="ai-studio/jobs/:id" element={<GenerationJobPage />} />
        <Route path="questions" element={<QuestionsPage />} />
        <Route path="review" element={<ReviewPage />} />
        <Route path="settings/integrations" element={<IntegrationsPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Route>
    <Route path="/student" element={<RequireStudentAuth />}>
      <Route element={<WorkspaceShellRoute />}>
        <Route index element={<StudentActivitiesPage lessonsView />} />
        <Route path="activities" element={<StudentActivitiesPage />} />
        <Route path="activities/:id" element={<StudentActivityRunnerPage />} />
        <Route path="progress" element={<StudentProgressPage />} />
        <Route path="*" element={<Navigate to="/student" replace />} />
      </Route>
    </Route>
    <Route path="*" element={<Navigate to="/academic" replace />} />
  </Routes>
);

// Outlet wrapper lets RequireAuth authenticate before rendering the shell around nested pages.
class RouteBoundary extends React.Component<React.PropsWithChildren> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  render() {
    return this.state.failed ? <div role="alert">
      Không tải được trang. <Button onClick={() => window.location.reload()}>Tải lại trang</Button>
    </div> : this.props.children;
  }
}

const WorkspaceShellRoute: React.FC = () => (
  <RouteBoundary key={useLocation().pathname}>
    <React.Suspense fallback={<p role="status">Đang tải trang…</p>}><Outlet /></React.Suspense>
  </RouteBoundary>
);

const App: React.FC = () => {
  const [client] = useState(createClient);
  return <QueryClientProvider client={client}>
    <ToastProvider>
      <AuthProvider>
        <StudentAuthProvider>
          <BrowserRouter>
            <RoutedApp />
          </BrowserRouter>
        </StudentAuthProvider>
      </AuthProvider>
    </ToastProvider>
  </QueryClientProvider>;
};

export default App;

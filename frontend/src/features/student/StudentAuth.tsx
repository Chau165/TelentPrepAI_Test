import React, { createContext, useContext, useEffect, useMemo, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, Outlet, useNavigate } from 'react-router-dom';
import { getStudentToken, setStudentToken, studentInteractiveApi } from '../../lib/interactiveApi';
import type { StudentInfo } from '../../lib/interactiveTypes';
import { toUserMessage } from '../../lib/format';
import { Button, FormField, InlineAlert, TextInput } from '../../components/ui/primitives';
import { StudentShell } from './StudentShell';

interface StudentAuthContextValue {
  token: string | null;
  setAuthenticated: (token: string, user: StudentInfo) => void;
  signOut: () => void;
}

const StudentAuthContext = createContext<StudentAuthContextValue | null>(null);

export const StudentAuthProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const queryClient = useQueryClient();
  const [token, setTokenState] = useState<string | null>(() => getStudentToken());

  useEffect(() => {
    const onUnauth = () => {
      setStudentToken(null);
      setTokenState(null);
      queryClient.removeQueries({ queryKey: ['student'] });
    };
    window.addEventListener('tpai:student-unauthorized', onUnauth);
    return () => window.removeEventListener('tpai:student-unauthorized', onUnauth);
  }, [queryClient]);

  const value = useMemo<StudentAuthContextValue>(() => ({
    token,
    setAuthenticated: (nextToken, user) => {
      setStudentToken(nextToken);
      setTokenState(nextToken);
      queryClient.setQueryData(['student', 'me'], user);
    },
    signOut: () => {
      setStudentToken(null);
      setTokenState(null);
      queryClient.removeQueries({ queryKey: ['student'] });
    }
  }), [queryClient, token]);

  return <StudentAuthContext.Provider value={value}>{children}</StudentAuthContext.Provider>;
};

const StudentLoginPage: React.FC = () => {
  const ctx = useContext(StudentAuthContext)!;
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const res = await studentInteractiveApi.login(email.trim(), password);
      ctx.setAuthenticated(res.accessToken, res.user);
      navigate('/student', { replace: true });
    } catch (cause) {
      setError(toUserMessage(cause));
    } finally {
      setBusy(false);
      setPassword('');
    }
  };

  return (
    <main className="login-page">
      <div className="login-layout">
        <section className="login-intro">
          <div className="brand-mark" style={{ background: '#047857' }} aria-hidden="true">TP</div>
          <p className="eyebrow">TALENTPREP · CỔNG HỌC SINH</p>
          <h1>Luyện tập tương tác đa môn</h1>
          <p className="login-lede">Khám phá bài học đã kiểm duyệt, thao tác thí nghiệm trực quan ở cả 8 môn học và theo dõi tiến độ làm chủ từng kỹ năng.</p>
        </section>
        <section className="login-card" aria-labelledby="student-login-title">
          <p className="eyebrow text-emerald-700">ĐĂNG NHẬP HỌC SINH</p>
          <h2 id="student-login-title">Bắt đầu phiên học</h2>
          <p className="mt-2 text-sm text-slate-600">Dùng tài khoản có vai trò STUDENT được cấp quyền.</p>
          <form className="mt-6 space-y-4" onSubmit={handleSubmit}>
            <FormField id="stu-email" label="Email học sinh" required>
              <TextInput id="stu-email" type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} />
            </FormField>
            <FormField id="stu-password" label="Mật khẩu" required>
              <TextInput id="stu-password" type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} />
            </FormField>
            {error && <InlineAlert tone="danger" title="Không thể đăng nhập">{error}</InlineAlert>}
            <Button className="w-full" type="submit" loading={busy}>Vào không gian học tập</Button>
          </form>
          <p className="mt-5 border-t border-slate-100 pt-4 text-xs text-slate-500">
            Bạn là Quản lý học thuật? <Link to="/academic" className="font-semibold text-brand-700 hover:underline">Chuyển sang cổng học thuật</Link>
          </p>
        </section>
      </div>
    </main>
  );
};

export const RequireStudentAuth: React.FC = () => {
  const ctx = useContext(StudentAuthContext)!;
  const me = useQuery({
    queryKey: ['student', 'me'],
    queryFn: studentInteractiveApi.me,
    enabled: !!ctx.token,
    staleTime: 60_000,
    retry: false
  });

  if (!ctx.token) return <StudentLoginPage />;
  if (me.isPending) return <main className="min-h-screen bg-slate-50 p-8"><p role="status" className="text-sm text-slate-600">Đang xác thực phiên học sinh…</p></main>;
  if (me.isError || !me.data) return <StudentLoginPage />;

  return <StudentShell student={me.data} onSignOut={ctx.signOut}><Outlet /></StudentShell>;
};

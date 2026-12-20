import React, { createContext, useContext, useEffect, useMemo, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, Outlet, useNavigate, useParams } from 'react-router-dom';
import { ArrowLeft, BookOpen, CheckCircle2, Sparkles } from 'lucide-react';
import { getStudentToken, setStudentToken, studentInteractiveApi } from '../../lib/interactiveApi';
import type { StudentInfo } from '../../lib/interactiveTypes';
import { formatDateTime, toUserMessage } from '../../lib/format';
import { ActivityRendererRegistry, SUBJECT_LABELS } from '../../components/interactive/ActivityRendererRegistry';
import { Button, EmptyState, ErrorState, FormField, InlineAlert, LoadingState, PageHeader, SectionCard, Select, StatusBadge, TextInput } from '../../components/ui/primitives';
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

export const StudentActivitiesPage: React.FC<{ lessonsView?: boolean }> = ({ lessonsView = false }) => {
  const [subject, setSubject] = useState('');
  const list = useQuery({
    queryKey: ['student', 'activities', subject],
    queryFn: () => studentInteractiveApi.listActivities(subject || undefined)
  });

  return (
    <>
      <PageHeader
        title={lessonsView ? 'Bài học tương tác của bạn' : 'Danh mục hoạt động 8 môn học'}
        description={lessonsView
          ? 'Chỉ hiển thị các bài học và hoạt động tương tác đã được kiểm duyệt và xuất bản trong phạm vi học của bạn.'
          : 'Chọn môn học để thực hành tương tác trực quan, nhận phản hồi tức thời và tích lũy chứng cứ làm chủ kỹ năng.'}
      />

      <SectionCard
        title="Chọn hoạt động để thực hành"
        actions={
          <div className="w-full sm:w-56">
            <Select aria-label="Lọc theo môn học" value={subject} onChange={(e) => setSubject(e.target.value)}>
              <option value="">Tất cả 8 môn học</option>
              {Object.entries(SUBJECT_LABELS).map(([code, label]) => (
                <option key={code} value={code}>{label}</option>
              ))}
            </Select>
          </div>
        }
      >
        {list.isPending ? <LoadingState label="Đang tải danh sách hoạt động…" rows={3} /> : list.isError ? (
          <ErrorState message={toUserMessage(list.error)} onRetry={() => void list.refetch()} />
        ) : !list.data?.length ? (
          <EmptyState icon={<BookOpen aria-hidden className="h-5 w-5" />} title="Chưa có hoạt động nào được xuất bản" description="Các hoạt động tương tác sẽ xuất hiện sau khi Quản lý học thuật kiểm duyệt và công bố bài học." />
        ) : (
          <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
            {list.data.map((act) => (
              <article key={act.id} className="flex flex-col justify-between rounded-xl border border-slate-200 p-4 transition-colors hover:border-emerald-300">
                <div>
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <StatusBadge tone="brand">{SUBJECT_LABELS[act.subjectCode] ?? act.subjectName}</StatusBadge>
                    <StatusBadge tone={act.passed ? 'success' : act.attemptCount > 0 ? 'info' : 'neutral'}>
                      {act.passed ? 'Đã đạt' : act.attemptCount > 0 ? `Đã thử ${act.attemptCount} lần` : 'Chưa làm'}
                    </StatusBadge>
                  </div>
                  <h3 className="mt-2.5 text-base font-bold text-slate-900">{act.title}</h3>
                  <p className="mt-1 text-xs text-slate-500">
                    Lớp {act.grade} {act.bestScore !== null ? `· Điểm cao nhất: ${act.bestScore}` : ''}
                  </p>
                </div>
                <div className="mt-4 pt-3 border-t border-slate-100">
                  <Link
                    to={`/student/activities/${act.id}`}
                    className="button-link-primary inline-flex w-full items-center justify-center gap-2"
                  >
                    <Sparkles aria-hidden className="h-4 w-4" />
                    {act.passed ? 'Luyện lại hoạt động' : 'Bắt đầu tương tác'}
                  </Link>
                </div>
              </article>
            ))}
          </div>
        )}
      </SectionCard>
    </>
  );
};

export const StudentActivityRunnerPage: React.FC = () => {
  const { id = '' } = useParams();
  const queryClient = useQueryClient();
  const sessionIdRef = useRef<string | null>(null);

  const detail = useQuery({
    queryKey: ['student', 'activity', id],
    queryFn: () => studentInteractiveApi.getActivity(id),
    enabled: !!id
  });

  useEffect(() => {
    if (!id || !detail.data || sessionIdRef.current) return;
    void studentInteractiveApi.startSession(id)
      .then((res) => { sessionIdRef.current = res.sessionId; })
      .catch(() => { /* session auto-created on attempt if start fails */ });
  }, [id, detail.data]);

  if (detail.isPending) return <LoadingState label="Đang mở hoạt động tương tác…" rows={4} />;
  if (detail.isError || !detail.data) {
    return (
      <>
        <PageHeader title="Hoạt động tương tác" breadcrumbs={[{ label: 'Hoạt động', to: '/student/activities' }, { label: 'Chi tiết' }]} />
        <ErrorState message={detail.isError ? toUserMessage(detail.error) : 'Hoạt động không khả dụng hoặc chưa được xuất bản.'} onRetry={() => void detail.refetch()} />
      </>
    );
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Link to="/student/activities" className="inline-flex items-center gap-1.5 text-sm font-semibold text-brand-700 hover:underline">
          <ArrowLeft aria-hidden className="h-4 w-4" />
          Quay lại danh sách hoạt động
        </Link>
        <StatusBadge tone="neutral">Đã thử {detail.data.myAttempts.length} lần</StatusBadge>
      </div>

      <ActivityRendererRegistry
        spec={detail.data.publicSpec}
        mode="student"
        onSubmit={async (payload) => {
          const idemKey = `stu-${id}-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
          const response = await studentInteractiveApi.submitAttempt(id, {
            idempotencyKey: idemKey,
            learningSessionId: sessionIdRef.current,
            payload
          });
          await Promise.all([
            queryClient.invalidateQueries({ queryKey: ['student', 'activity', id] }),
            queryClient.invalidateQueries({ queryKey: ['student', 'activities'] }),
            queryClient.invalidateQueries({ queryKey: ['student', 'progress'] })
          ]);
          return response.gradingResult;
        }}
      />

      {detail.data.myAttempts.length > 0 && (
        <SectionCard title="Lịch sử các lượt làm bài của bạn">
          <ul className="divide-y divide-slate-100 text-xs">
            {detail.data.myAttempts.map((att) => (
              <li key={att.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5">
                <span className="font-semibold text-slate-800">Lần thử #{att.attemptNo} · {formatDateTime(att.submittedAt)}</span>
                <StatusBadge tone={att.isPassed ? 'success' : 'warning'}>{att.score}/{att.maxScore} điểm</StatusBadge>
              </li>
            ))}
          </ul>
        </SectionCard>
      )}
    </div>
  );
};

export const StudentProgressPage: React.FC = () => {
  const progress = useQuery({
    queryKey: ['student', 'progress'],
    queryFn: studentInteractiveApi.progress
  });

  return (
    <>
      <PageHeader title="Tiến độ học tập" description="Tổng hợp lượt thực hành tương tác, mức độ làm chủ kỹ năng và chứng cứ học tập đã ghi nhận." />
      {progress.isPending ? <LoadingState label="Đang tải tiến độ học tập…" rows={3} /> : progress.isError || !progress.data ? (
        <ErrorState message={progress.isError ? toUserMessage(progress.error) : 'Không tải được tiến độ.'} onRetry={() => void progress.refetch()} />
      ) : (
        <div className="space-y-5">
          <section aria-label="Chỉ số học tập" className="grid gap-3 sm:grid-cols-3">
            <div className="rounded-xl border border-slate-200 bg-white p-4">
              <p className="text-xs text-slate-500">Tổng lượt thực hành</p>
              <p className="mt-2 text-2xl font-bold text-slate-900">{progress.data.totalAttempts}</p>
            </div>
            <div className="rounded-xl border border-slate-200 bg-white p-4">
              <p className="text-xs text-slate-500">Hoạt động đã hoàn thành</p>
              <p className="mt-2 text-2xl font-bold text-emerald-700">{progress.data.passedActivities}</p>
            </div>
            <div className="rounded-xl border border-slate-200 bg-white p-4">
              <p className="text-xs text-slate-500">Điểm trung bình</p>
              <p className="mt-2 text-2xl font-bold text-brand-800">{progress.data.averageScore}</p>
            </div>
          </section>

          <div className="grid gap-5 lg:grid-cols-2">
            <SectionCard title="Mức làm chủ kỹ năng (Mastery)">
              {!progress.data.masteryRecords.length ? (
                <p className="text-sm text-slate-500">Hoàn thành hoạt động tương tác đầu tiên để ghi nhận mức làm chủ kỹ năng.</p>
              ) : (
                <ul className="divide-y divide-slate-100 text-xs">
                  {progress.data.masteryRecords.map((m) => (
                    <li key={m.id} className="flex items-center justify-between gap-2 py-2.5">
                      <div>
                        <p className="font-mono text-slate-800">Kỹ năng {m.skillId.slice(0, 8)}…</p>
                        <p className="text-[11px] text-slate-500">Cập nhật {formatDateTime(m.updatedAt)}</p>
                      </div>
                      <StatusBadge tone={m.masteryScore >= 70 ? 'success' : 'info'}>{m.masteryScore}%</StatusBadge>
                    </li>
                  ))}
                </ul>
              )}
            </SectionCard>

            <SectionCard title="Chứng cứ học tập gần đây (Evidence)">
              {!progress.data.recentEvidence.length ? (
                <p className="text-sm text-slate-500">Chưa có chứng cứ học tập nào.</p>
              ) : (
                <ul className="divide-y divide-slate-100 text-xs">
                  {progress.data.recentEvidence.map((e) => (
                    <li key={e.id} className="flex items-center justify-between gap-2 py-2.5">
                      <span className="flex items-center gap-1.5 text-slate-800">
                        <CheckCircle2 aria-hidden className="h-3.5 w-3.5 text-emerald-600" />
                        {e.evidenceKind} · {formatDateTime(e.recordedAt)}
                      </span>
                      <StatusBadge tone={e.scoreDelta >= 0 ? 'success' : 'warning'}>
                        {e.scoreDelta >= 0 ? `+${e.scoreDelta}` : e.scoreDelta}
                      </StatusBadge>
                    </li>
                  ))}
                </ul>
              )}
            </SectionCard>
          </div>
        </div>
      )}
    </>
  );
};

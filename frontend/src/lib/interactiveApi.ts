import { ApiError, request } from './academicApi';
import type {
  AcademicInteractiveActivitySummary,
  AcademicInteractiveDetail,
  AcademicInteractiveJob,
  GradingResult,
  PublicActivitySpec,
  StudentActivityDetail,
  StudentActivitySummary,
  StudentAttemptResponse,
  StudentInfo,
  StudentProgressSummary
} from './interactiveTypes';

const STUDENT_TOKEN_KEY = 'tpai-student-token';

export function getStudentToken(): string | null {
  return sessionStorage.getItem(STUDENT_TOKEN_KEY);
}

export function setStudentToken(token: string | null): void {
  if (token) sessionStorage.setItem(STUDENT_TOKEN_KEY, token);
  else sessionStorage.removeItem(STUDENT_TOKEN_KEY);
}

export async function studentRequest<T>(path: string, init: RequestInit = {}): Promise<T> {
  const token = getStudentToken();
  const headers = new Headers(init.headers);
  if (token) headers.set('Authorization', `Bearer ${token}`);
  if (init.body && typeof init.body === 'string' && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }
  let response: Response;
  try {
    response = await fetch(path, { ...init, headers });
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error;
    throw new ApiError(0, 'Không kết nối được máy chủ TalentPrep. Vui lòng thử lại.');
  }
  const text = await response.text();
  let data: unknown = null;
  if (text) {
    try { data = JSON.parse(text); } catch { data = text; }
  }
  if (!response.ok) {
    const err = (data && typeof data === 'object' ? data : {}) as { error?: string; code?: string };
    if (response.status === 401 && path !== '/api/student/auth/login') {
      setStudentToken(null);
      window.dispatchEvent(new Event('tpai:student-unauthorized'));
    }
    throw new ApiError(response.status, err.error ?? `Lỗi hệ thống (HTTP ${response.status}).`, err.code);
  }
  return data as T;
}

const json = (method: string, body: unknown): RequestInit => ({ method, body: JSON.stringify(body) });

export const academicInteractiveApi = {
  listSubjects: () => request<Array<{ subjectCode: string; subjectName: string; defaultActivityType: string; description: string }>>('/api/academic/interactive/catalog/subjects'),
  listActivities: (params?: { subjectCode?: string; status?: string; curriculumVersionId?: string }) => {
    const qs = new URLSearchParams();
    if (params?.subjectCode) qs.set('subjectCode', params.subjectCode);
    if (params?.status) qs.set('status', params.status);
    if (params?.curriculumVersionId) qs.set('curriculumVersionId', params.curriculumVersionId);
    const suffix = qs.toString() ? `?${qs.toString()}` : '';
    return request<AcademicInteractiveActivitySummary[]>(`/api/academic/interactive/activities${suffix}`);
  },
  getActivity: (id: string) => request<AcademicInteractiveDetail>(`/api/academic/interactive/activities/${id}`),
  previewGrade: (id: string, payload: Record<string, unknown>) =>
    request<GradingResult>(`/api/academic/interactive/activities/${id}/preview-grade`, json('POST', { payload })),
  saveDraft: (id: string, spec: PublicActivitySpec, changeSummary: string) =>
    request<{ activity: AcademicInteractiveActivitySummary }>(`/api/academic/interactive/activities/${id}/draft`, json('PUT', { spec, changeSummary })),
  submitReview: (id: string, note?: string) =>
    request<AcademicInteractiveActivitySummary>(`/api/academic/interactive/activities/${id}/submit-review`, json('POST', { note })),
  approve: (id: string, note: string, confirmSkillMapping: boolean) =>
    request<AcademicInteractiveActivitySummary>(`/api/academic/interactive/activities/${id}/approve`, json('POST', { note, confirmSkillMapping })),
  reject: (id: string, note: string) =>
    request<AcademicInteractiveActivitySummary>(`/api/academic/interactive/activities/${id}/reject`, json('POST', { note })),
  publish: (id: string, note?: string) =>
    request<AcademicInteractiveActivitySummary>(`/api/academic/interactive/activities/${id}/publish`, json('POST', { note })),
  unpublish: (id: string, note?: string) =>
    request<AcademicInteractiveActivitySummary>(`/api/academic/interactive/activities/${id}/unpublish`, json('POST', { note })),
  listJobs: () => request<AcademicInteractiveJob[]>('/api/academic/interactive/jobs'),
  regenerateJob: (snapshotId: string, runImmediately = true) =>
    request<AcademicInteractiveJob>('/api/academic/interactive/jobs/regenerate', json('POST', { snapshotId, runImmediately })),
  retryJob: (id: string) => request<AcademicInteractiveJob>(`/api/academic/interactive/jobs/${id}/retry`, { method: 'POST' }),
  cancelJob: (id: string) => request<AcademicInteractiveJob>(`/api/academic/interactive/jobs/${id}/cancel`, { method: 'POST' })
};

export const studentInteractiveApi = {
  login: (email: string, password: string) =>
    studentRequest<{ accessToken: string; expiresAt: string; user: StudentInfo }>('/api/student/auth/login', json('POST', { email, password })),
  me: () => studentRequest<StudentInfo>('/api/student/me'),
  listActivities: (subjectCode?: string) =>
    studentRequest<StudentActivitySummary[]>(`/api/student/activities${subjectCode ? `?subjectCode=${encodeURIComponent(subjectCode)}` : ''}`),
  getActivity: (id: string) => studentRequest<StudentActivityDetail>(`/api/student/activities/${id}`),
  startSession: (id: string) => studentRequest<{ sessionId: string; activityId: string; startedAt: string }>(`/api/student/activities/${id}/sessions`, { method: 'POST' }),
  submitAttempt: (id: string, body: { idempotencyKey: string; learningSessionId?: string | null; payload: Record<string, unknown> }) =>
    studentRequest<StudentAttemptResponse>(`/api/student/activities/${id}/attempts`, json('POST', body)),
  progress: () => studentRequest<StudentProgressSummary>('/api/student/progress')
};

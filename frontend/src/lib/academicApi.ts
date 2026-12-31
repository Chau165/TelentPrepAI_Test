// Typed client for OWNED TalentPrep APIs only. The browser never calls 9Router or DeepTutor directly.
import type {
  ComponentSkillLink,
  ComponentCurriculumLink,
  ConfigurationSummary,
  CreateComponentBody,
  CreateQuestionBody,
  CreateSchoolBody,
  CreateTrackBody,
  CurriculumUnit,
  CurriculumVersion,
  DbReadyStatus,
  ExamComponent,
  ExamTrack,
  GenerationJob,
  HealthStatus,
  KnowledgeDomain,
  KnowledgeTopic,
  LessonDraft,
  LinkSourceResult,
  LoginResult,
  MeInfo,
  PastExamPaper,
  PatchSchoolBody,
  QuestionDetail,
  QuestionSummary,
  Readiness,
  RuleSet,
  RuleSetBody,
  School,
  SchoolOffering,
  Skill,
  SkillPrerequisite,
  StagedSource,
  Subject
} from './types';

const TOKEN_KEY = 'tpai-academic-token';

export function getToken(): string | null {
  return sessionStorage.getItem(TOKEN_KEY);
}

export function setToken(token: string | null): void {
  if (token) sessionStorage.setItem(TOKEN_KEY, token);
  else sessionStorage.removeItem(TOKEN_KEY);
}

export class ApiError extends Error {
  status: number;
  code?: string;

  constructor(status: number, message: string, code?: string) {
    super(message);
    this.status = status;
    this.code = code;
  }
}

interface ErrorPayload {
  error?: string;
  code?: string;
  status?: string;
  message?: string;
}

export async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const token = getToken();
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
    throw new ApiError(0, 'Không kết nối được máy chủ TalentPrep. Hãy kiểm tra backend đang chạy và thử lại.');
  }

  const text = await response.text();
  let data: unknown = null;
  if (text) {
    try { data = JSON.parse(text); } catch { data = text; }
  }

  if (!response.ok) {
    const err = (data && typeof data === 'object' ? data : {}) as ErrorPayload;
    if (response.status === 401 && path !== '/api/academic/auth/login') {
      setToken(null);
      window.dispatchEvent(new Event('tpai:unauthorized'));
    }
    const message = err.error ?? err.message
      ?? (response.status === 503 && err.status === 'not-ready' ? 'Cơ sở dữ liệu chưa sẵn sàng.' : undefined)
      ?? `Lỗi hệ thống (HTTP ${response.status}). Vui lòng thử lại.`;
    throw new ApiError(response.status, message, err.code);
  }
  return data as T;
}

const jsonBody = (method: string, body: unknown): RequestInit => ({ method, body: JSON.stringify(body) });

export const academicApi = {
  // Auth & system
  login: (email: string, password: string) =>
    request<LoginResult>('/api/academic/auth/login', jsonBody('POST', { email, password })),
  me: () => request<MeInfo>('/api/academic/me'),
  health: () => request<HealthStatus>('/health'),
  dbReady: () => request<DbReadyStatus>('/ready'),
  readiness: (deep = false) =>
    request<Readiness>(`/api/academic/deeptutor/readiness${deep ? '?deep=true' : ''}`),

  // Schools & offerings
  listSchools: () => request<School[]>('/api/academic/schools'),
  createSchool: (body: CreateSchoolBody) => request<School>('/api/academic/schools', jsonBody('POST', body)),
  patchSchool: (id: string, body: PatchSchoolBody) =>
    request<School>(`/api/academic/schools/${id}`, jsonBody('PATCH', body)),
  listOfferings: (schoolId: string) =>
    request<SchoolOffering[]>(`/api/academic/schools/${schoolId}/offerings`),
  createOffering: (schoolId: string, examTrackId: string) =>
    request<SchoolOffering>(`/api/academic/schools/${schoolId}/offerings`, jsonBody('POST', { examTrackId, isActive: true })),
  configurationSummary: (schoolId: string, year?: number) =>
    request<ConfigurationSummary>(
      `/api/academic/configuration-summary?schoolId=${encodeURIComponent(schoolId)}${year ? `&year=${year}` : ''}`
    ),

  // RuleSets
  listRuleSets: () => request<RuleSet[]>('/api/academic/rulesets'),
  createRuleSet: (body: RuleSetBody) => request<RuleSet>('/api/academic/rulesets', jsonBody('POST', body)),
  patchRuleSet: (id: string, body: RuleSetBody) =>
    request<RuleSet>(`/api/academic/rulesets/${id}`, jsonBody('PATCH', body)),
  publishRuleSet: (id: string) =>
    request<RuleSet>(`/api/academic/rulesets/${id}/publish`, { method: 'POST' }),

  // Tracks & components
  listTracks: () => request<ExamTrack[]>('/api/academic/tracks'),
  createTrack: (body: CreateTrackBody) => request<ExamTrack>('/api/academic/tracks', jsonBody('POST', body)),
  listCanonicalComponents: (subjectId?: string) =>
    request<ExamComponent[]>(`/api/academic/components${subjectId ? `?subjectId=${encodeURIComponent(subjectId)}` : ''}`),
  listComponents: (trackId: string) =>
    request<ExamComponent[]>(`/api/academic/tracks/${trackId}/components`),
  createComponent: (trackId: string, body: CreateComponentBody) =>
    request<ExamComponent>(`/api/academic/tracks/${trackId}/components`, jsonBody('POST', body)),
  linkComponentToTrack: (
    trackId: string,
    componentId: string,
    body: { weight: number; displayOrder: number; isRequired?: boolean; isActive?: boolean }
  ) =>
    request<ExamComponent>(
      `/api/academic/tracks/${trackId}/components/${componentId}`,
      jsonBody('POST', body)
    ),
  listComponentSkills: (trackId: string, componentId: string) =>
    request<ComponentSkillLink[]>(`/api/academic/tracks/${trackId}/components/${componentId}/skills`),
  linkComponentSkill: (
    trackId: string,
    componentId: string,
    body: { skillId: string; priorityWeight: number; isRequired?: boolean }
  ) =>
    request<ComponentSkillLink>(
      `/api/academic/tracks/${trackId}/components/${componentId}/skills`,
      jsonBody('POST', body)
    ),
  listComponentCurricula: (componentId: string) =>
    request<ComponentCurriculumLink[]>(`/api/academic/components/${componentId}/curricula`),
  linkComponentCurriculum: (
    componentId: string,
    body: { curriculumVersionId: string; isPrimary: boolean; isActive?: boolean }
  ) =>
    request<ComponentCurriculumLink>(
      `/api/academic/components/${componentId}/curricula`,
      jsonBody('POST', body)
    ),
  listHistoricalPapers: (componentId: string) =>
    request<PastExamPaper[]>(`/api/academic/components/${componentId}/historical-papers`),
  createHistoricalPaper: (
    componentId: string,
    body: {
      examYear: number;
      sessionCode?: string | null;
      paperCode?: string | null;
      authorityName?: string | null;
      examVersion?: string | null;
      sourceMaterialId?: string | null;
      sourceCitation?: string | null;
      provenanceJson?: string | null;
    }
  ) =>
    request<PastExamPaper>(`/api/academic/components/${componentId}/historical-papers`, jsonBody('POST', body)),

  // Taxonomy
  listSubjects: () => request<Subject[]>('/api/academic/subjects'),
  createSubject: (body: { code: string; name: string }) =>
    request<Subject>('/api/academic/subjects', jsonBody('POST', body)),
  listDomains: () => request<KnowledgeDomain[]>('/api/academic/domains'),
  createDomain: (body: { subjectId: string; code: string; name: string }) =>
    request<KnowledgeDomain>('/api/academic/domains', jsonBody('POST', { subjectId: body.subjectId, code: body.code, name: body.name })),
  listTopics: () => request<KnowledgeTopic[]>('/api/academic/topics'),
  createTopic: (body: { domainId: string; code: string; name: string }) =>
    request<KnowledgeTopic>('/api/academic/topics', jsonBody('POST', { domainId: body.domainId, code: body.code, name: body.name })),
  listSkills: () => request<Skill[]>('/api/academic/skills'),
  createSkill: (body: {
    topicId: string;
    code: string;
    name: string;
    gradeLevel: number;
    difficultyTier: number;
    learningObjective?: string | null;
  }) => request<Skill>('/api/academic/skills', jsonBody('POST', body)),
  listPrerequisites: () => request<SkillPrerequisite[]>('/api/academic/skill-prerequisites'),
  addPrerequisite: (skillId: string, prerequisiteSkillId: string, minMasteryThreshold: number) =>
    request<SkillPrerequisite>(
      `/api/academic/skills/${skillId}/prerequisites`,
      jsonBody('POST', { prerequisiteSkillId, minMasteryThreshold })
    ),

  // Curricula
  listCurricula: () => request<CurriculumVersion[]>('/api/academic/curricula'),
  createCurriculum: (body: { code: string; name: string; versionNo?: number }) =>
    request<CurriculumVersion>('/api/academic/curricula', jsonBody('POST', body)),
  listUnits: (curriculumId: string) =>
    request<CurriculumUnit[]>(`/api/academic/curricula/${curriculumId}/units`),
  createUnit: (
    curriculumId: string,
    body: {
      title: string;
      unitType: string;
      parentUnitId?: string | null;
      skillId?: string | null;
      sortOrder?: number;
      estimatedMinutes?: number | null;
    }
  ) =>
    request<CurriculumUnit>(`/api/academic/curricula/${curriculumId}/units`, jsonBody('POST', body)),
  publishCurriculum: (id: string) =>
    request<CurriculumVersion>(`/api/academic/curricula/${id}/publish`, { method: 'POST' }),
  cloneCurriculum: (id: string, body: { newCode: string; newName: string; newVersionNo?: number }) =>
    request<CurriculumVersion>(`/api/academic/curricula/${id}/clone`, jsonBody('POST', body)),
  listLessonDrafts: (curriculumId: string) =>
    request<LessonDraft[]>(`/api/academic/curricula/${curriculumId}/lesson-drafts`),
  patchLesson: (lessonId: string, body: { title?: string; contentJson?: string }) =>
    request<{ id: string; title: string; approvalStatus: string; versionNo: number }>(
      `/api/academic/lessons/${lessonId}`,
      jsonBody('PATCH', body)
    ),

  // Sources
  listSources: () => request<StagedSource[]>('/api/academic/sources'),
  stageSource: async (file: File, title?: string, sourceCitation?: string, flowId?: string) => {
    const form = new FormData();
    form.append('file', file);
    if (flowId) form.append('flowId',flowId);
    if (title) form.append('title', title);
    if (sourceCitation) form.append('sourceCitation', sourceCitation);
    return request<StagedSource>('/api/academic/sources/stage', { method: 'POST', body: form });
  },
  sourceStatus: (id: string) => request<StagedSource>(`/api/academic/sources/${id}/status`),
  linkSource: (
    id: string,
    body: {
      skillId?: string | null;
      curriculumUnitId?: string | null;
      title?: string | null;
      materialType?: string | null;
      sourceCitation?: string | null;
    }
  ) => request<LinkSourceResult>(`/api/academic/sources/${id}/link`, jsonBody('POST', body)),
  indexSource: (id: string) =>
    request<StagedSource>(`/api/academic/sources/${id}/index`, { method: 'POST' }),

  // AI draft generation
  generateDraft: (
    curriculumId: string,
    body: {
      sourceMaterialIds?: string[];
      knowledgeBaseNames?: string[];
      userIntent?: string;
      language?: string;
      idempotencyKey?: string;
    }
  ) =>
    request<GenerationJob>(`/api/academic/curricula/${curriculumId}/generate-draft`, jsonBody('POST', body)),
  listJobs: () => request<GenerationJob[]>('/api/academic/generation-jobs'),
  getJob: (id: string) => request<GenerationJob>(`/api/academic/generation-jobs/${id}`),
  listJobLessonDrafts: (jobId: string) =>
    request<LessonDraft[]>(`/api/academic/generation-jobs/${jobId}/lesson-drafts`),

  // Questions & review
  listQuestions: () => request<QuestionSummary[]>('/api/academic/questions'),
  getQuestion: (id: string) => request<QuestionDetail>(`/api/academic/questions/${id}`),
  createQuestion: (body: CreateQuestionBody) =>
    request<QuestionSummary>('/api/academic/questions', jsonBody('POST', body)),
  submitQuestion: (id: string) =>
    request<QuestionSummary>(`/api/academic/questions/${id}/submit-review`, { method: 'POST' }),
  approveQuestion: (id: string) =>
    request<QuestionSummary>(`/api/academic/questions/${id}/approve`, { method: 'POST' }),
  rejectQuestion: (id: string) =>
    request<QuestionSummary>(`/api/academic/questions/${id}/reject`, { method: 'POST' })
};

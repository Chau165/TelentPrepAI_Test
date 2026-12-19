export const queryKeys = {
  schools: ['schools'] as const,
  schoolOfferings: (schoolId: string) => ['schools', schoolId, 'offerings'] as const,
  configurationSummary: (schoolId: string, year?: number) =>
    ['schools', schoolId, 'summary', year ?? 'all'] as const,
  ruleSets: ['rulesets'] as const,
  tracks: ['tracks'] as const,
  components: (trackId: string) => ['tracks', trackId, 'components'] as const,
  componentSkills: (trackId: string, componentId: string) =>
    ['tracks', trackId, 'components', componentId, 'skills'] as const,
  subjects: ['subjects'] as const,
  domains: ['domains'] as const,
  topics: ['topics'] as const,
  skills: ['skills'] as const,
  prerequisites: ['skill-prerequisites'] as const,
  curricula: ['curricula'] as const,
  units: (curriculumId: string) => ['curricula', curriculumId, 'units'] as const,
  lessonDrafts: (curriculumId: string) => ['curricula', curriculumId, 'lesson-drafts'] as const,
  sources: ['sources'] as const,
  sourceStatus: (id: string) => ['sources', id, 'status'] as const,
  jobs: ['jobs'] as const,
  job: (id: string) => ['jobs', id] as const,
  jobLessonDrafts: (jobId: string) => ['jobs', jobId, 'lesson-drafts'] as const,
  questions: ['questions'] as const,
  question: (id: string) => ['questions', id] as const,
  readiness: (deep: boolean) => ['readiness', deep ? 'deep' : 'basic'] as const,
  health: ['health'] as const,
  dbReady: ['db-ready'] as const
};

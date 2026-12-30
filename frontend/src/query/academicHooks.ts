import { useQuery } from '@tanstack/react-query';
import { academicApi } from '../lib/academicApi';
import { queryKeys } from './keys';

export function useSchools() {
  return useQuery({ queryKey: queryKeys.schools, queryFn: academicApi.listSchools });
}

export function useOfferings(schoolId: string | null) {
  return useQuery({
    queryKey: queryKeys.schoolOfferings(schoolId ?? ''),
    queryFn: () => academicApi.listOfferings(schoolId!),
    enabled: !!schoolId
  });
}

export function useConfigurationSummary(schoolId: string | null, year?: number) {
  return useQuery({
    queryKey: queryKeys.configurationSummary(schoolId ?? '', year),
    queryFn: () => academicApi.configurationSummary(schoolId!, year),
    enabled: !!schoolId
  });
}

export function useRuleSets() {
  return useQuery({ queryKey: queryKeys.ruleSets, queryFn: academicApi.listRuleSets });
}

export function useTracks() {
  return useQuery({ queryKey: queryKeys.tracks, queryFn: academicApi.listTracks });
}

export function useCanonicalComponents() {
  return useQuery({ queryKey: queryKeys.canonicalComponents, queryFn: () => academicApi.listCanonicalComponents() });
}

export function useComponents(trackId: string | null) {
  return useQuery({
    queryKey: queryKeys.components(trackId ?? ''),
    queryFn: () => academicApi.listComponents(trackId!),
    enabled: !!trackId
  });
}

export function useComponentSkills(trackId: string, componentId: string, enabled = true) {
  return useQuery({
    queryKey: queryKeys.componentSkills(trackId, componentId),
    queryFn: () => academicApi.listComponentSkills(trackId, componentId),
    enabled
  });
}

export function useComponentCurricula(componentId: string, enabled = true) {
  return useQuery({
    queryKey: queryKeys.componentCurricula(componentId),
    queryFn: () => academicApi.listComponentCurricula(componentId),
    enabled
  });
}

export function useHistoricalPapers(componentId: string, enabled = true) {
  return useQuery({
    queryKey: queryKeys.componentPapers(componentId),
    queryFn: () => academicApi.listHistoricalPapers(componentId),
    enabled
  });
}

export function useSubjects() {
  return useQuery({ queryKey: queryKeys.subjects, queryFn: academicApi.listSubjects });
}

export function useDomains() {
  return useQuery({ queryKey: queryKeys.domains, queryFn: academicApi.listDomains });
}

export function useTopics() {
  return useQuery({ queryKey: queryKeys.topics, queryFn: academicApi.listTopics });
}

export function useSkills() {
  return useQuery({ queryKey: queryKeys.skills, queryFn: academicApi.listSkills });
}

export function usePrerequisites() {
  return useQuery({ queryKey: queryKeys.prerequisites, queryFn: academicApi.listPrerequisites });
}

export function useCurricula() {
  return useQuery({ queryKey: queryKeys.curricula, queryFn: academicApi.listCurricula });
}

export function useUnits(curriculumId: string | null) {
  return useQuery({
    queryKey: queryKeys.units(curriculumId ?? ''),
    queryFn: () => academicApi.listUnits(curriculumId!),
    enabled: !!curriculumId
  });
}

export function useLessonDrafts(curriculumId: string | null) {
  return useQuery({
    queryKey: queryKeys.lessonDrafts(curriculumId ?? ''),
    queryFn: () => academicApi.listLessonDrafts(curriculumId!),
    enabled: !!curriculumId
  });
}

export function useJobLessonDrafts(jobId: string | null, enabled = true) {
  return useQuery({
    queryKey: queryKeys.jobLessonDrafts(jobId ?? ''),
    queryFn: () => academicApi.listJobLessonDrafts(jobId!),
    enabled: !!jobId && enabled
  });
}

export function useSources() {
  return useQuery({
    queryKey: queryKeys.sources,
    queryFn: academicApi.listSources,
    refetchInterval: (query) => {
      const data = query.state.data;
      return Array.isArray(data) && data.some((source) => source.status === 'INDEXING') ? 5000 : false;
    }
  });
}

export function useSourceStatus(id: string | null) {
  return useQuery({
    queryKey: queryKeys.sourceStatus(id ?? ''),
    queryFn: () => academicApi.sourceStatus(id!),
    enabled: !!id,
    refetchInterval: (query) => (query.state.data?.status === 'INDEXING' ? 5000 : false)
  });
}

export function useJobs() {
  return useQuery({
    queryKey: queryKeys.jobs,
    queryFn: academicApi.listJobs,
    refetchInterval: () => sessionStorage.getItem('tpai-academic-generation-idempotency') ? 3000 : false
  });
}

function pollingIntervalForJob(createdAt: string | undefined, status: string | undefined): number | false {
  if (!status || ['COMPLETED', 'FAILED', 'BLOCKED', 'PARTIAL'].includes(status)) return false;
  const elapsed = createdAt ? Date.now() - new Date(createdAt).getTime() : 0;
  if (elapsed >= 20 * 60 * 1000) return false;
  if (elapsed < 2 * 60 * 1000) return 2000;
  if (elapsed < 10 * 60 * 1000) return 5000;
  return 10000;
}

export function useJob(id: string | null) {
  return useQuery({
    queryKey: queryKeys.job(id ?? ''),
    queryFn: () => academicApi.getJob(id!),
    enabled: !!id,
    refetchInterval: (query) => pollingIntervalForJob(query.state.data?.createdAt, query.state.data?.status)
  });
}

export function useDeepReadiness(enabled = false) {
  return useQuery({
    queryKey: queryKeys.readiness(true),
    queryFn: () => academicApi.readiness(true),
    enabled,
    staleTime: 0,
    refetchInterval: false,
    retry: false
  });
}

export function useQuestions() {
  return useQuery({ queryKey: queryKeys.questions, queryFn: academicApi.listQuestions });
}

export function useQuestion(id: string | null, enabled = true) {
  return useQuery({
    queryKey: queryKeys.question(id ?? ''),
    queryFn: () => academicApi.getQuestion(id!),
    enabled: !!id && enabled
  });
}

export function useReadiness(deep: boolean, enabled = true) {
  return useQuery({
    queryKey: queryKeys.readiness(deep),
    queryFn: () => academicApi.readiness(deep),
    enabled,
    staleTime: deep ? 0 : 30_000,
    refetchInterval: deep ? false : 60_000,
    retry: false
  });
}

export function useHealth() {
  return useQuery({
    queryKey: queryKeys.health,
    queryFn: academicApi.health,
    refetchInterval: 60_000,
    retry: false
  });
}

export function useDbReady() {
  return useQuery({
    queryKey: queryKeys.dbReady,
    queryFn: academicApi.dbReady,
    refetchInterval: 60_000,
    retry: false
  });
}

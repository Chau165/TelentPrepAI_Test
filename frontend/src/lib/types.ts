// Domain contracts derived from the actual TalentPrep Main Flow 1 API responses.
// The browser never calls DeepTutor or 9Router directly.

export interface MeInfo {
  id: string;
  email: string;
  fullName: string;
  roles: string[];
}

export interface LoginResult {
  accessToken: string;
  expiresAt: string;
  user: MeInfo;
}

export interface HealthStatus {
  status: string;
}

export interface DbReadyStatus {
  status: string;
  database: string;
}

export interface ProbeResult {
  probe: string;
  reachable: boolean;
  statusCode: number | null;
  detail: string;
  healthy: boolean;
}

export interface NineRouterReadiness {
  configured: boolean;
  reachable: boolean;
  comboAdvertised: boolean;
  baseUrl: string;
  comboModel: string;
  detail: string;
}

export interface Readiness {
  deepTutorReady: boolean;
  probes: ProbeResult[];
  status: 'READY' | 'CONNECTED' | 'BLOCKED' | string;
  blockedReason: string | null;
  nineRouter: NineRouterReadiness;
  serviceConnected: boolean;
  authValid: boolean;
  knowledgeReady: boolean;
  booksReady: boolean;
  embeddingReady: boolean | null;
  llmReady: boolean | null;
  blockedReasons: string[];
}

export type SchoolType = 'GENERAL' | 'SPECIALIZED' | 'OTHER' | 'UNKNOWN';

export interface School {
  id: string;
  code: string;
  name: string;
  provinceCode: string | null;
  address: string | null;
  schoolType: string | null;
  managingAuthority: string | null;
  levelCode?: string;
  verification?: string;
  sourceId?: string | null;
  sourceProvider?: string | null;
  sourceUrl?: string | null;
  sourceUpdatedAt?: string | null;
  sourceVersion?: string | null;
  wardCode?: string | null;
  verifiedBy?: string | null;
  verifiedAt?: string | null;
  verificationNote?: string | null;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface SchoolOffering {
  id: string;
  schoolId: string;
  examTrackId: string;
  isActive: boolean;
  createdAt: string;
}

export interface RuleSet {
  id: string;
  code: string;
  name: string;
  versionNo: number;
  academicYear: number;
  scopeType: 'NATIONAL' | 'PROVINCE' | 'SCHOOL' | string;
  provinceCode: string | null;
  targetSchoolName: string | null;
  sourceReference: string | null;
  status: 'DRAFT' | 'PUBLISHED' | 'RETIRED' | string;
  effectiveFrom: string | null;
  effectiveTo: string | null;
  isPilot: boolean;
  publishedAt: string | null;
  publishedBy: string | null;
  createdAt: string;
}

export interface ExamTrack {
  id: string;
  ruleSetId: string;
  code: string;
  name: string;
  targetSchoolGroup: string | null;
  isActive: boolean;
}

export interface ExamComponent {
  id: string;
  trackId?: string;
  code: string;
  name: string;
  subjectId: string;
  authorityScope: string;
  authorityName: string;
  examType: string;
  examVersion: string;
  maxScore: number;
  durationMinutes: number | null;
  questionCount: number | null;
  examFormatJson?: string | null;
  isActive: boolean;
  componentIsActive?: boolean;
  weight?: number;
  isRequired?: boolean;
  displayOrder?: number;
}

export interface ComponentCurriculumLink {
  id: string;
  examComponentId: string;
  curriculumVersionId: string;
  isPrimary: boolean;
  isActive: boolean;
  code: string;
  name: string;
  versionNo: number;
  status: string;
}

export interface PastExamPaper {
  id: string;
  componentId: string;
  examYear: number;
  sessionCode: string | null;
  paperCode: string | null;
  authorityName: string | null;
  examVersion: string | null;
  sourceMaterialId: string | null;
  sourceCitation: string | null;
  provenanceJson: string | null;
  approvalStatus: string;
  createdAt: string;
}

export interface ComponentSkillLink {
  id: string;
  examComponentId: string;
  skillId: string;
  priorityWeight: number;
  isRequired: boolean;
  skillCode: string | null;
  skillName: string | null;
}

export interface Subject {
  id: string;
  code: string;
  name: string;
  isActive: boolean;
}

export interface KnowledgeDomain {
  id: string;
  subjectId: string;
  code: string;
  name: string;
}

export interface KnowledgeTopic {
  id: string;
  domainId: string;
  code: string;
  name: string;
}

export interface Skill {
  id: string;
  code: string;
  name: string;
  topicId: string;
  learningObjective: string | null;
  gradeLevel: number;
  difficultyTier: number;
  isActive: boolean;
}

export interface SkillPrerequisite {
  id: string;
  skillId: string;
  prerequisiteSkillId: string;
  minMasteryThreshold: number;
  createdAt: string;
}

export interface CurriculumVersion {
  id: string;
  code: string;
  name: string;
  versionNo: number;
  status: 'DRAFT' | 'PUBLISHED' | 'ARCHIVED' | string;
  createdBy: string | null;
  publishedBy: string | null;
  publishedAt: string | null;
  createdAt: string;
}

export interface CurriculumUnit {
  id: string;
  curriculumVersionId: string;
  parentUnitId: string | null;
  skillId: string | null;
  unitType: 'CHAPTER' | 'TOPIC' | 'LESSON' | string;
  title: string;
  sortOrder: number;
  estimatedMinutes: number | null;
  isActive: boolean;
}

export interface LessonDraft {
  unitId: string;
  unitTitle: string;
  unitType: string;
  sortOrder: number;
  skillId: string | null;
  lessonId: string;
  lessonTitle: string;
  approvalStatus: string;
  sourceMaterialId: string | null;
  contentJson: string | null;
}

export type CitationStatus = 'VERIFIED_SOURCE_MATCH' | 'UNVERIFIED' | string;

export interface LessonCitation {
  value: string;
  status: CitationStatus;
}

export interface LessonProvenance {
  deepTutorBookId?: string;
  pageId?: string;
  generationJobId?: string;
  knowledgeBases?: string[];
  sourceMaterialIds?: string[];
  [key: string]: unknown;
}

export interface LessonContentData {
  title?: string;
  body?: string;
  citations?: LessonCitation[];
  sourceCitation?: string | null;
  provenance?: LessonProvenance;
  reviewNote?: string;
  [key: string]: unknown;
}

export interface StagedSource {
  id: string;
  originalFileName: string;
  sha256: string;
  sizeBytes: number;
  contentType: string;
  title: string | null;
  sourceCitation: string | null;
  status: 'STAGED' | 'LINKED' | 'INDEXING' | 'INDEXED' | 'INDEX_FAILED' | 'BLOCKED' | 'FAILED' | string;
  learningMaterialId: string | null;
  skillId: string | null;
  curriculumUnitId: string | null;
  knowledgeBaseName: string | null;
  lastError: string | null;
  upstreamUploadConfirmed: boolean;
  uploadAttempts: number;
  indexTaskId: string | null;
  indexStartedAt: string | null;
  indexUpdatedAt: string | null;
  indexEvidence: string | null;
  createdAt: string;
}

export interface LinkSourceResult {
  id: string;
  title: string;
  materialType: string;
  approvalStatus: string;
  skillId: string | null;
  curriculumUnitId: string | null;
  storageUri: string;
}

export interface GenerationJob {
  id: string;
  curriculumVersionId: string;
  idempotencyKey: string | null;
  status: 'QUEUED' | 'RUNNING' | 'COMPLETED' | 'FAILED' | 'BLOCKED' | 'PARTIAL' | string;
  stage: string;
  academicValidationStatus?: 'UNKNOWN' | 'NOT_RUN' | 'RUNNING' | 'ATTEMPTED' | 'TECHNICAL_PENDING' | 'INTERRUPTED' | string;
  knowledgeBaseName: string | null;
  externalBookId: string | null;
  pageCount: number;
  createdDraftUnits: number;
  lastError: string | null;
  createdAt: string;
  updatedAt: string;
  targetKind?: 'BLUEPRINT_FLOW' | 'CURRICULUM' | string;
  flowId?: string | null;
  targetName?: string | null;
  linkedCurriculumVersionId?: string | null;
  isBlueprintManaged?: boolean;
  flowRevision?: number | null;
  flowApproved?: boolean;
  flowPublished?: boolean;
}

export interface QuestionSummary {
  id: string;
  skillId: string;
  sourceMaterialId: string | null;
  questionCode: string | null;
  originType: string;
  questionType: string;
  difficulty: number;
  promptLatex: string;
  approvalStatus: 'DRAFT' | 'IN_REVIEW' | 'APPROVED' | 'REJECTED' | string;
  versionNo: number;
  isActive: boolean;
  createdAt: string;
}

export interface QuestionStep {
  id: string;
  questionId: string;
  stepNo: number;
  promptLatex: string;
  answerKeyJson: string;
  maxPoints: number;
}

export interface QuestionDetail extends QuestionSummary {
  skillCode: string | null;
  skillName: string | null;
  answerKeyJson: string;
  rubricJson: string | null;
  staticHintLatex: string | null;
  createdBy: string | null;
  approvedBy: string | null;
  approvedAt: string | null;
  sourceMaterialTitle: string | null;
  sourceMaterialCitation: string | null;
  sourceMaterialType: string | null;
  steps: QuestionStep[];
}

export interface ConfigurationSummary {
  school: School;
  year: number | null;
  offerings: Array<{
    offeringId: string;
    track: { id: string; code: string; name: string };
    ruleSet: {
      id: string;
      code: string;
      versionNo: number;
      academicYear: number;
      scopeType: string;
      provinceCode: string | null;
      status: string;
    } | null;
    curriculum: { id: string; code: string; name: string; versionNo: number; status: string } | null;
    components: ExamComponent[];
  }>;
}

export interface CreateSchoolBody {
  code: string;
  name: string;
  provinceCode?: string | null;
  address?: string | null;
  schoolType?: string | null;
  managingAuthority?: string | null;
  isActive?: boolean;
}

export interface PatchSchoolBody {
  name?: string;
  provinceCode?: string | null;
  address?: string | null;
  schoolType?: string | null;
  isActive?: boolean;
}

export interface RuleSetBody {
  code: string;
  name: string;
  versionNo?: number;
  academicYear: number;
  scopeType: string;
  provinceCode?: string | null;
  targetSchoolName?: string | null;
  sourceReference?: string | null;
  readinessLevelsJson?: string | null;
  effectiveFrom?: string | null;
  effectiveTo?: string | null;
  isPilot?: boolean;
}

export interface CreateTrackBody {
  ruleSetId: string;
  code: string;
  name: string;
  targetSchoolGroup?: string | null;
  isActive?: boolean;
}

export interface CreateComponentBody {
  code: string;
  name: string;
  subjectId: string;
  weight: number;
  maxScore: number;
  durationMinutes?: number | null;
  questionCount?: number | null;
  displayOrder?: number | null;
  authorityScope?: string | null;
  authorityName?: string | null;
  examType?: string | null;
  examVersion?: string | null;
  isRequired?: boolean;
}

export interface CreateQuestionStepBody {
  stepNo: number;
  promptLatex: string;
  answerKeyJson: string;
  maxPoints: number;
}

export interface CreateQuestionBody {
  skillId: string;
  sourceMaterialId?: string | null;
  questionCode?: string | null;
  originType?: 'HUMAN' | 'IMPORT';
  questionType: string;
  difficulty: number;
  promptLatex: string;
  answerKeyJson: string;
  rubricJson?: string | null;
  staticHintLatex?: string | null;
  steps?: CreateQuestionStepBody[];
}

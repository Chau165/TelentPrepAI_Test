export interface CanonicalCitationRef {
  text: string;
  status: string;
  evidence?: string | null;
}

export interface ActivityInstructions {
  title: string;
  goal: string;
  steps: string[];
  hints: string[];
}

export interface ActivityAssessmentSpec {
  maxScore: number;
  passingScore: number;
  gradingMode: 'DETERMINISTIC' | 'RUBRIC_GUIDED' | string;
  maxAttemptsPerSession: number;
}

export interface ActivityFeedbackSpec {
  onPass: string;
  onRetry: string;
  rubricNotes: string[];
}

export interface ActivityAccessibilitySpec {
  ariaLabel: string;
  keyboardMode: string;
  reducedMotionSafe: boolean;
  screenReaderSummary: string;
}

export interface ActivityAssetRef {
  id: string;
  kind: string;
  license: string;
  attribution: string;
  sourceRef: string;
}

export interface ActivityGenerationMetadata {
  generatorVersion: string;
  provider: string;
  usedFallbackTemplate: boolean;
  promptTokens: number;
  completionTokens: number;
  estimatedCostUsd: number;
  generatedAtUtc: string;
}

export interface PublicActivitySpec {
  schemaVersion: string;
  activityType: string;
  subjectId: string;
  subjectCode: string;
  grade: number;
  locale: string;
  sourceSnapshotId: string;
  curriculumVersionId: string;
  lessonContentId: string;
  lessonVersion: number;
  lessonHash: string;
  skillIds: string[];
  taxonomyConfidence: string;
  learningObjectives: string[];
  claimsAndCitations: CanonicalCitationRef[];
  instructions: ActivityInstructions;
  configuration: Record<string, unknown>;
  assessment: ActivityAssessmentSpec;
  feedback: ActivityFeedbackSpec;
  accessibility: ActivityAccessibilitySpec;
  assets: ActivityAssetRef[];
  generationMetadata: ActivityGenerationMetadata;
  state: string;
}

export interface GradingFeedbackItem {
  code: string;
  passed: boolean;
  message: string;
}

export interface GradingResult {
  score: number;
  maxScore: number;
  isPassed: boolean;
  gradingMode: string;
  summary: string;
  feedbackItems: GradingFeedbackItem[];
  rubricGuidance: string[];
  dryRun?: boolean;
}

export interface AcademicInteractiveActivitySummary {
  id: string;
  snapshotId: string;
  flowId: string;
  curriculumVersionId: string;
  lessonContentId: string;
  lessonVersion: number;
  lessonHash: string;
  subjectId: string;
  subjectCode: string;
  subjectName: string;
  grade: number;
  activityType: string;
  schemaVersion: string;
  title: string;
  status: string;
  validationState: string;
  currentVersionNo: number;
  isStale: boolean;
  staleReason: string | null;
  skillIds: string[];
  approvedBy: string | null;
  approvedAt: string | null;
  publishedBy: string | null;
  publishedAt: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface AcademicInteractiveJob {
  id: string;
  deduplicationKey: string;
  snapshotId: string;
  flowId: string;
  lessonContentId: string;
  schemaVersion: string;
  generatorVersion: string;
  triggerKind: string;
  status: string;
  attemptCount: number;
  maxAttempts: number;
  providerName: string | null;
  usedFallbackTemplate: boolean;
  promptTokens: number;
  completionTokens: number;
  estimatedCostUsd: number;
  errorCode: string | null;
  errorMessage: string | null;
  resultActivityId: string | null;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  updatedAt: string;
}

export interface AcademicInteractiveDetail {
  activity: AcademicInteractiveActivitySummary;
  snapshot: {
    snapshotId: string;
    lessonTitle: string;
    subjectName: string;
    domainName: string;
    topicName: string;
    taxonomyConfidence: string;
    requiresSkillConfirmation: boolean;
    sourceFileHash: string;
    lessonContentHash: string;
    provenance?: { deepTutorBookId?: string | null; pageId?: string | null; knowledgeBase?: string | null };
  } | null;
  currentSpec: PublicActivitySpec | null;
  previousSpec: PublicActivitySpec | null;
  validationReport: {
    state: string;
    errors: Array<{ code: string; severity: string; path: string; message: string }>;
    warnings: Array<{ code: string; severity: string; path: string; message: string }>;
  } | null;
  versions: Array<{ id: string; versionNo: number; jobId: string | null; changeSummary: string; createdBy: string; createdAt: string }>;
  reviews: Array<{ id: string; versionNo: number; reviewerId: string; decision: string; note: string; createdAt: string }>;
}

export interface StudentInfo {
  id: string;
  fullName: string;
  roles: string[];
}

export interface StudentActivitySummary {
  id: string;
  title: string;
  subjectCode: string;
  subjectName: string;
  grade: number;
  activityType: string;
  schemaVersion: string;
  curriculumVersionId: string;
  lessonContentId: string;
  currentVersionNo: number;
  publishedAt: string | null;
  attemptCount: number;
  bestScore: number | null;
  passed: boolean;
  lastAttemptAt: string | null;
}

export interface StudentActivityDetail {
  activity: {
    id: string;
    title: string;
    subjectCode: string;
    subjectName: string;
    grade: number;
    activityType: string;
    schemaVersion: string;
    currentVersionNo: number;
    publishedAt: string | null;
  };
  publicSpec: PublicActivitySpec;
  myAttempts: Array<{
    id: string;
    attemptNo: number;
    score: number;
    maxScore: number;
    isPassed: boolean;
    submittedAt: string;
    gradingResult: GradingResult;
  }>;
}

export interface StudentAttemptResponse {
  attemptId: string;
  idempotentReplay: boolean;
  attemptNo: number;
  score: number;
  maxScore: number;
  isPassed: boolean;
  learningSessionId: string | null;
  submittedAt: string;
  gradingResult: GradingResult;
}

export interface StudentProgressSummary {
  totalAttempts: number;
  passedActivities: number;
  averageScore: number;
  masteryRecords: Array<{
    id: string;
    skillId: string;
    masteryScore: number;
    verificationStatus: string;
    consecutiveFailures: number;
    updatedAt: string;
  }>;
  recentEvidence: Array<{
    id: string;
    skillId: string;
    learningSessionId: string | null;
    evidenceKind: string;
    scoreDelta: number;
    confidencePercent: number | null;
    recordedAt: string;
  }>;
  recentAttempts: Array<{
    id: string;
    activityId: string;
    attemptNo: number;
    score: number;
    maxScore: number;
    isPassed: boolean;
    submittedAt: string;
  }>;
}

export interface InteractiveRendererProps {
  spec: PublicActivitySpec;
  busy?: boolean;
  onSubmitPayload: (payload: Record<string, unknown>) => void;
}

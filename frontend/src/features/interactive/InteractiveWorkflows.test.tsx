import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import App from '../../App';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const chemPublicSpec = {
  schemaVersion: '1.0',
  activityType: 'equation_balancer',
  subjectId: 'sub-chem',
  subjectCode: 'CHEMISTRY',
  grade: 9,
  locale: 'vi-VN',
  sourceSnapshotId: 'snap-1',
  curriculumVersionId: 'cur-1',
  lessonContentId: 'les-1',
  lessonVersion: 1,
  lessonHash: 'a'.repeat(64),
  skillIds: ['skill-1'],
  taxonomyConfidence: 'OBJECTIVE_FALLBACK_NEEDS_CONFIRMATION',
  learningObjectives: ['Cân bằng phương trình hóa học bảo toàn nguyên tử'],
  claimsAndCitations: [{ text: 'SGK Hóa học 9', status: 'VERIFIED', evidence: 'Trang 31' }],
  instructions: {
    title: 'Cân bằng phản ứng sắt cháy trong oxi',
    goal: 'Tìm hệ số tối giản bảo toàn nguyên tử Fe và O',
    steps: ['Chỉnh hệ số nguyên dương', 'Kiểm tra bảng đếm nguyên tử', 'Nộp bài'],
    hints: ['Bắt đầu từ Fe3O4']
  },
  configuration: {
    equationDisplay: 'Fe + O₂ → Fe₃O₄',
    reactants: [{ formula: 'Fe', label: 'Sắt' }, { formula: 'O2', label: 'Oxi' }],
    products: [{ formula: 'Fe3O4', label: 'Oxit sắt từ' }],
    maxCoefficient: 12
  },
  assessment: { maxScore: 100, passingScore: 100, gradingMode: 'DETERMINISTIC', maxAttemptsPerSession: 6 },
  feedback: { onPass: 'Xuất sắc!', onRetry: 'Chưa cân bằng.', rubricNotes: ['Bảo toàn nguyên tử 100%'] },
  accessibility: { ariaLabel: 'Cân bằng hóa học', keyboardMode: 'Nhập số', reducedMotionSafe: true, screenReaderSummary: 'Cân bằng Fe + O2' },
  assets: [{ id: 'c1', kind: 'SVG_INLINE_DATA', license: 'CC0-1.0-TalentPrep-Vector', attribution: 'TalentPrep', sourceRef: 'asset://tpai/chem' }],
  generationMetadata: { generatorVersion: '1.0.0', provider: 'deterministic-template-fallback', usedFallbackTemplate: true, promptTokens: 0, completionTokens: 0, estimatedCostUsd: 0, generatedAtUtc: '2026-12-20T00:00:00Z' },
  state: 'DRAFT'
};

describe('Academic Interactive Builder UI & Student Learning Runtime', () => {
  beforeEach(() => {
    sessionStorage.clear();
    vi.unstubAllGlobals();
  });

  it('Academic Interactive Builder lists activities, runs dry-run preview, requires skill confirmation and approves', async () => {
    const user = userEvent.setup();
    let status = 'DRAFT';
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const path = String(input);
      if (path.endsWith('/api/academic/me')) {
        return jsonResponse({ id: 'mgr-1', email: 'manager@example.test', fullName: 'Quản lý', roles: ['ACADEMIC_MANAGER'] });
      }
      if (path.includes('/api/academic/interactive/activities/act-1/preview-grade')) {
        return jsonResponse({
          dryRun: true, score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
          summary: 'Dry-run thành công!', feedbackItems: [{ code: 'CHEMISTRY_BALANCED_MINIMAL', passed: true, message: 'Cân bằng tối giản.' }], rubricGuidance: []
        });
      }
      if (path.includes('/api/academic/interactive/activities/act-1/approve') && init?.method === 'POST') {
        status = 'APPROVED';
        return jsonResponse({ id: 'act-1', status: 'APPROVED' });
      }
      if (path.endsWith('/api/academic/interactive/activities/act-1')) {
        return jsonResponse({
          activity: {
            id: 'act-1', snapshotId: 'snap-1', flowId: 'flow-1', curriculumVersionId: 'cur-1', lessonContentId: 'les-1',
            lessonVersion: 1, lessonHash: 'a'.repeat(64), subjectId: 'sub-chem', subjectCode: 'CHEMISTRY', subjectName: 'Hóa học',
            grade: 9, activityType: 'equation_balancer', schemaVersion: '1.0', title: 'Cân bằng phản ứng sắt cháy trong oxi',
            status, validationState: 'REQUIRES_MANUAL_REVIEW', currentVersionNo: 1, isStale: false, staleReason: null,
            skillIds: ['skill-1'], approvedBy: null, approvedAt: null, publishedBy: null, publishedAt: null,
            createdAt: '2026-12-20T00:00:00Z', updatedAt: '2026-12-20T00:00:00Z'
          },
          snapshot: {
            snapshotId: 'snap-1', lessonTitle: 'Bài Hóa 9', subjectName: 'Hóa học', domainName: 'Phản ứng hóa học',
            topicName: 'Cân bằng phương trình', taxonomyConfidence: 'OBJECTIVE_FALLBACK_NEEDS_CONFIRMATION',
            requiresSkillConfirmation: true, sourceFileHash: 'b'.repeat(64), lessonContentHash: 'a'.repeat(64)
          },
          currentSpec: chemPublicSpec,
          previousSpec: null,
          validationReport: { state: 'REQUIRES_MANUAL_REVIEW', errors: [], warnings: [{ code: 'SKILL_CONFIRMATION_REQUIRED', severity: 'REVIEW', path: 'taxonomyConfidence', message: 'Cần xác nhận kỹ năng.' }] },
          versions: [{ id: 'v1', versionNo: 1, jobId: 'job-1', changeSummary: 'Sinh tự động', createdBy: 'mgr-1', createdAt: '2026-12-20T00:00:00Z' }],
          reviews: []
        });
      }
      if (path.includes('/api/academic/interactive/activities')) {
        return jsonResponse([{
          id: 'act-1', snapshotId: 'snap-1', flowId: 'flow-1', curriculumVersionId: 'cur-1', lessonContentId: 'les-1',
          lessonVersion: 1, lessonHash: 'a'.repeat(64), subjectId: 'sub-chem', subjectCode: 'CHEMISTRY', subjectName: 'Hóa học',
          grade: 9, activityType: 'equation_balancer', schemaVersion: '1.0', title: 'Cân bằng phản ứng sắt cháy trong oxi',
          status, validationState: 'REQUIRES_MANUAL_REVIEW', currentVersionNo: 1, isStale: false, staleReason: null,
          skillIds: ['skill-1'], approvedBy: null, approvedAt: null, publishedBy: null, publishedAt: null,
          createdAt: '2026-12-20T00:00:00Z', updatedAt: '2026-12-20T00:00:00Z'
        }]);
      }
      if (path.includes('/api/academic/interactive/jobs')) {
        return jsonResponse([{
          id: 'job-1', deduplicationKey: 'dk-1', snapshotId: 'snap-1', flowId: 'flow-1', lessonContentId: 'les-1',
          schemaVersion: '1.0', generatorVersion: '1.0.0', triggerKind: 'AUTO_ON_APPROVAL', status: 'COMPLETED',
          attemptCount: 1, maxAttempts: 3, providerName: 'deterministic-template-fallback', usedFallbackTemplate: true,
          promptTokens: 0, completionTokens: 0, estimatedCostUsd: 0, errorCode: null, errorMessage: null,
          resultActivityId: 'act-1', createdAt: '2026-12-20T00:00:00Z', startedAt: '2026-12-20T00:00:00Z',
          completedAt: '2026-12-20T00:00:01Z', updatedAt: '2026-12-20T00:00:01Z'
        }]);
      }
      return jsonResponse([]);
    });

    sessionStorage.setItem('tpai-academic-token', 'mgr-token');
    vi.stubGlobal('fetch', fetchMock);
    window.history.replaceState({}, '', '/academic/interactive');
    render(<App />);

    expect(await screen.findByRole('heading', { name: /Hoạt động tương tác/i })).toBeInTheDocument();
    await user.click(await screen.findByRole('button', { name: /Cân bằng phản ứng sắt cháy trong oxi/i }));

    // Dry-run preview works inside Academic without calling /api/student/*
    const feInput = await screen.findByLabelText('Hệ số Fe');
    fireEvent.change(feInput, { target: { value: '3' } });
    fireEvent.change(screen.getByLabelText('Hệ số O2'), { target: { value: '2' } });
    await user.click(screen.getByRole('button', { name: /Nộp bài & kiểm tra hệ số tối giản/i }));
    expect(await screen.findByText('Dry-run thành công!')).toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalledWith(expect.stringContaining('/api/student/'), expect.anything());

    // Approve with required note + skill confirmation checkbox
    await user.type(screen.getByLabelText(/Ghi chú kiểm duyệt/i), 'Đã kiểm tra kỹ năng và hệ số cân bằng.');
    await user.click(screen.getByLabelText(/Xác nhận ánh xạ kỹ năng chuẩn/i));
    await user.click(screen.getByRole('button', { name: 'Phê duyệt hoạt động' }));
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining('/api/academic/interactive/activities/act-1/approve'),
      expect.objectContaining({ method: 'POST' })
    ));
  });

  it('Student portal renders dedicated left sidebar, runs published chemistry activity and records attempt without exposing answerKey', async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const path = String(input);
      if (path.endsWith('/api/student/me')) {
        return jsonResponse({ id: 'stu-1', fullName: 'Nguyễn Minh An', roles: ['STUDENT'] });
      }
      if (path.endsWith('/api/student/activities')) {
        return jsonResponse([{
          id: 'act-1', title: 'Cân bằng phản ứng sắt cháy trong oxi', subjectCode: 'CHEMISTRY', subjectName: 'Hóa học',
          grade: 9, activityType: 'equation_balancer', schemaVersion: '1.0', curriculumVersionId: 'cur-1',
          lessonContentId: 'les-1', currentVersionNo: 1, publishedAt: '2026-12-20T00:00:00Z',
          attemptCount: 0, bestScore: null, passed: false, lastAttemptAt: null
        }]);
      }
      if (path.endsWith('/api/student/activities/act-1')) {
        return jsonResponse({
          activity: { id: 'act-1', title: 'Cân bằng phản ứng sắt cháy trong oxi', subjectCode: 'CHEMISTRY', subjectName: 'Hóa học', grade: 9, activityType: 'equation_balancer', schemaVersion: '1.0', currentVersionNo: 1, publishedAt: '2026-12-20T00:00:00Z' },
          publicSpec: { ...chemPublicSpec, state: 'PUBLISHED' },
          myAttempts: []
        });
      }
      if (path.endsWith('/api/student/activities/act-1/sessions') && init?.method === 'POST') {
        return jsonResponse({ sessionId: 'sess-1', activityId: 'act-1', startedAt: '2026-12-20T00:00:00Z' }, 201);
      }
      if (path.endsWith('/api/student/activities/act-1/attempts') && init?.method === 'POST') {
        return jsonResponse({
          attemptId: 'att-1', idempotentReplay: false, attemptNo: 1, score: 100, maxScore: 100, isPassed: true,
          learningSessionId: 'sess-1', submittedAt: '2026-12-20T00:01:00Z',
          gradingResult: {
            score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
            summary: 'Xuất sắc! Đã ghi nhận vào tiến độ học tập.',
            feedbackItems: [{ code: 'CHEMISTRY_BALANCED_MINIMAL', passed: true, message: 'Bảo toàn nguyên tử và tối giản.' }],
            rubricGuidance: []
          }
        });
      }
      if (path.endsWith('/api/student/progress')) {
        return jsonResponse({
          totalAttempts: 1, passedActivities: 1, averageScore: 100,
          masteryRecords: [{ id: 'm1', skillId: 'skill-1', masteryScore: 100, verificationStatus: 'UNVERIFIED', consecutiveFailures: 0, updatedAt: '2026-12-20T00:01:00Z' }],
          recentEvidence: [{ id: 'e1', skillId: 'skill-1', learningSessionId: 'sess-1', evidenceKind: 'PRACTICE', scoreDelta: 15, confidencePercent: 100, recordedAt: '2026-12-20T00:01:00Z' }],
          recentAttempts: [{ id: 'att-1', activityId: 'act-1', attemptNo: 1, score: 100, maxScore: 100, isPassed: true, submittedAt: '2026-12-20T00:01:00Z' }]
        });
      }
      return jsonResponse({ error: 'Not found' }, 404);
    });

    sessionStorage.setItem('tpai-student-token', 'stu-token');
    vi.stubGlobal('fetch', fetchMock);
    window.history.replaceState({}, '', '/student');
    render(<App />);

    // Student left sidebar has Bài học, Hoạt động, Tiến độ
    expect(await screen.findByRole('navigation', { name: /Điều hướng học sinh/i })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Bài học' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Hoạt động' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Tiến độ' })).toBeInTheDocument();

    // Open published chemistry activity and submit answer
    await user.click(await screen.findByRole('link', { name: /Bắt đầu tương tác/i }));
    const feInput = await screen.findByLabelText('Hệ số Fe');
    fireEvent.change(feInput, { target: { value: '3' } });
    fireEvent.change(screen.getByLabelText('Hệ số O2'), { target: { value: '2' } });
    await user.click(screen.getByRole('button', { name: /Nộp bài & kiểm tra hệ số tối giản/i }));

    expect(await screen.findByText(/Xuất sắc! Đã ghi nhận vào tiến độ học tập/i)).toBeInTheDocument();
    expect(document.body.textContent).not.toContain('answerKey');

    // Check progress page
    await user.click(screen.getByRole('link', { name: 'Tiến độ' }));
    expect(await screen.findByRole('heading', { name: /Tiến độ học tập/i })).toBeInTheDocument();
    expect(await screen.findByText('100%')).toBeInTheDocument();
  });
});

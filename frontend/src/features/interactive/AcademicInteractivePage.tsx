import React, { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle, CheckCircle2, Eye, GitCompare, RefreshCw, Send, Sparkles, XCircle } from 'lucide-react';
import { academicInteractiveApi } from '../../lib/interactiveApi';
import type { AcademicInteractiveActivitySummary, PublicActivitySpec } from '../../lib/interactiveTypes';
import { formatDateTime, toUserMessage } from '../../lib/format';
import { ActivityRendererRegistry, SUBJECT_LABELS } from '../../components/interactive/ActivityRendererRegistry';
import { Button, EmptyState, ErrorState, FormField, InlineAlert, LoadingState, PageHeader, SectionCard, Select, StatusBadge, Textarea, TextInput } from '../../components/ui/primitives';
import { useToast } from '../../components/ui/Toast';

const STATUS_LABELS: Record<string, string> = {
  DRAFT: 'Bản nháp',
  IN_REVIEW: 'Chờ duyệt',
  APPROVED: 'Đã duyệt',
  PUBLISHED: 'Đã xuất bản',
  UNPUBLISHED: 'Đã gỡ xuất bản',
  STALE: 'Nguồn cũ (cần rà lại)',
  BLOCKED: 'Bị chặn',
  REJECTED: 'Từ chối'
};

function statusTone(status: string): 'neutral' | 'info' | 'success' | 'warning' | 'danger' | 'brand' {
  switch (status) {
    case 'PUBLISHED': return 'success';
    case 'APPROVED': return 'brand';
    case 'IN_REVIEW': return 'info';
    case 'STALE':
    case 'DRAFT':
    case 'UNPUBLISHED': return 'warning';
    case 'BLOCKED':
    case 'REJECTED': return 'danger';
    default: return 'neutral';
  }
}

export const AcademicInteractivePage: React.FC = () => {
  const queryClient = useQueryClient();
  const toast = useToast();

  const [tab, setTab] = useState<'activities' | 'jobs'>('activities');
  const [subjectFilter, setSubjectFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detailMode, setDetailMode] = useState<'preview' | 'edit' | 'diff'>('preview');

  const [reviewNote, setReviewNote] = useState('');
  const [confirmSkillMapping, setConfirmSkillMapping] = useState(false);
  const [editTitle, setEditTitle] = useState('');
  const [editGoal, setEditGoal] = useState('');
  const [editChangeSummary, setEditChangeSummary] = useState('');

  const activities = useQuery({
    queryKey: ['academic-interactive-activities', subjectFilter, statusFilter],
    queryFn: () => academicInteractiveApi.listActivities({
      subjectCode: subjectFilter || undefined,
      status: statusFilter || undefined
    })
  });

  const jobs = useQuery({
    queryKey: ['academic-interactive-jobs'],
    queryFn: academicInteractiveApi.listJobs
  });

  const detail = useQuery({
    queryKey: ['academic-interactive-detail', selectedId],
    queryFn: () => academicInteractiveApi.getActivity(selectedId!),
    enabled: !!selectedId
  });

  const invalidateAll = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['academic-interactive-activities'] }),
      queryClient.invalidateQueries({ queryKey: ['academic-interactive-jobs'] }),
      selectedId ? queryClient.invalidateQueries({ queryKey: ['academic-interactive-detail', selectedId] }) : Promise.resolve()
    ]);
  };

  const approveMutation = useMutation({
    mutationFn: () => {
      if (!selectedId) throw new Error('Chưa chọn hoạt động.');
      if (!reviewNote.trim()) throw new Error('Vui lòng nhập ghi chú kiểm duyệt học thuật.');
      return academicInteractiveApi.approve(selectedId, reviewNote.trim(), confirmSkillMapping);
    },
    onSuccess: async () => {
      await invalidateAll();
      toast.notify('Đã phê duyệt hoạt động tương tác.');
      setReviewNote('');
    },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const rejectMutation = useMutation({
    mutationFn: () => {
      if (!selectedId) throw new Error('Chưa chọn hoạt động.');
      if (!reviewNote.trim()) throw new Error('Vui lòng nhập lý do từ chối.');
      return academicInteractiveApi.reject(selectedId, reviewNote.trim());
    },
    onSuccess: async () => {
      await invalidateAll();
      toast.notify('Đã từ chối hoạt động tương tác.');
      setReviewNote('');
    },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const publishMutation = useMutation({
    mutationFn: () => academicInteractiveApi.publish(selectedId!, reviewNote.trim() || undefined),
    onSuccess: async () => {
      await invalidateAll();
      toast.notify('Đã xuất bản hoạt động cho cổng Học sinh.');
    },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const unpublishMutation = useMutation({
    mutationFn: () => academicInteractiveApi.unpublish(selectedId!, reviewNote.trim() || 'Gỡ xuất bản tạm thời'),
    onSuccess: async () => {
      await invalidateAll();
      toast.notify('Đã gỡ xuất bản hoạt động khỏi cổng Học sinh.');
    },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const submitReviewMutation = useMutation({
    mutationFn: () => academicInteractiveApi.submitReview(selectedId!, reviewNote.trim() || undefined),
    onSuccess: async () => {
      await invalidateAll();
      toast.notify('Đã chuyển hoạt động vào hàng đợi kiểm duyệt.');
    },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const saveEditMutation = useMutation({
    mutationFn: () => {
      if (!selectedId || !detail.data?.currentSpec) throw new Error('Chưa có bản đặc tả để chỉnh sửa.');
      if (!editTitle.trim() || !editGoal.trim() || !editChangeSummary.trim())
        throw new Error('Nhập đầy đủ tiêu đề, mục tiêu và tóm tắt thay đổi.');
      const nextSpec: PublicActivitySpec = {
        ...detail.data.currentSpec,
        instructions: {
          ...detail.data.currentSpec.instructions,
          title: editTitle.trim(),
          goal: editGoal.trim()
        }
      };
      return academicInteractiveApi.saveDraft(selectedId, nextSpec, editChangeSummary.trim());
    },
    onSuccess: async () => {
      await invalidateAll();
      toast.notify('Đã lưu phiên bản nháp mới.');
      setDetailMode('preview');
      setEditChangeSummary('');
    },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const retryJobMutation = useMutation({
    mutationFn: (jobId: string) => academicInteractiveApi.retryJob(jobId),
    onSuccess: async () => { await invalidateAll(); toast.notify('Đã thử chạy lại tác vụ.'); },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const cancelJobMutation = useMutation({
    mutationFn: (jobId: string) => academicInteractiveApi.cancelJob(jobId),
    onSuccess: async () => { await invalidateAll(); toast.notify('Đã hủy tác vụ.'); },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const regenMutation = useMutation({
    mutationFn: (snapshotId: string) => academicInteractiveApi.regenerateJob(snapshotId, true),
    onSuccess: async () => { await invalidateAll(); toast.notify('Đã tạo phiên bản tái sinh nháp mới.'); },
    onError: (e) => toast.notify(toUserMessage(e), 'error')
  });

  const openActivity = (item: AcademicInteractiveActivitySummary) => {
    setSelectedId(item.id);
    setDetailMode('preview');
    setReviewNote('');
    setConfirmSkillMapping(false);
  };

  const openEditTab = () => {
    if (detail.data?.currentSpec) {
      setEditTitle(detail.data.currentSpec.instructions.title);
      setEditGoal(detail.data.currentSpec.instructions.goal);
    }
    setDetailMode('edit');
  };

  const diffRows = useMemo(() => {
    const cur = detail.data?.currentSpec;
    const prev = detail.data?.previousSpec;
    if (!cur || !prev) return [];
    const pairs: Array<{ field: string; before: string; after: string }> = [
      { field: 'Tiêu đề', before: prev.instructions.title, after: cur.instructions.title },
      { field: 'Mục tiêu', before: prev.instructions.goal, after: cur.instructions.goal },
      { field: 'Trạng thái', before: prev.state, after: cur.state },
      { field: 'Mã băm bài học', before: prev.lessonHash.slice(0, 12), after: cur.lessonHash.slice(0, 12) }
    ];
    return pairs;
  }, [detail.data]);

  const currentActivity = detail.data?.activity;
  const requiresSkillConfirm = detail.data?.snapshot?.requiresSkillConfirmation === true;

  return (
    <>
      <PageHeader
        title="Hoạt động tương tác"
        description="Quản lý bản thảo hoạt động đa môn sinh tự động sau khi phê duyệt học liệu SQL. Mọi hoạt động đều cần xem trước, duyệt và xuất bản có chủ đích."
        secondaryActions={
          <div className="flex flex-wrap gap-2">
            <Button variant={tab === 'activities' ? 'primary' : 'secondary'} size="sm" onClick={() => setTab('activities')}>
              Danh sách hoạt động ({activities.data?.length ?? 0})
            </Button>
            <Button variant={tab === 'jobs' ? 'primary' : 'secondary'} size="sm" onClick={() => setTab('jobs')}>
              Hàng đợi tác vụ ({jobs.data?.length ?? 0})
            </Button>
          </div>
        }
      />

      {tab === 'jobs' ? (
        <SectionCard
          title="Hàng đợi Outbox Interactive Builder"
          description="Tác vụ bất đồng bộ sau khi phê duyệt bài học. Lỗi tại đây không ảnh hưởng hay hoàn tác bài học đã duyệt."
          actions={<Button size="sm" variant="secondary" onClick={() => void jobs.refetch()} leftIcon={<RefreshCw aria-hidden className="h-3.5 w-3.5" />}>Làm mới</Button>}
        >
          {jobs.isPending ? <LoadingState label="Đang tải hàng đợi tác vụ…" rows={3} /> : jobs.isError ? (
            <ErrorState message={toUserMessage(jobs.error)} onRetry={() => void jobs.refetch()} />
          ) : !jobs.data?.length ? (
            <EmptyState title="Chưa có tác vụ Interactive Builder" description="Khi bạn phê duyệt bài học trong Biên soạn học liệu, tác vụ sinh hoạt động DRAFT sẽ tự động xếp hàng tại đây." />
          ) : (
            <div className="space-y-2.5">
              {jobs.data.map((job) => (
                <article key={job.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-200 p-3.5 text-sm">
                  <div className="min-w-0">
                    <div className="flex flex-wrap items-center gap-2">
                      <StatusBadge tone={job.status === 'COMPLETED' ? 'success' : job.status === 'BLOCKED' ? 'warning' : job.status === 'FAILED' ? 'danger' : 'info'}>
                        {job.status}
                      </StatusBadge>
                      <span className="text-xs font-semibold text-slate-700">{job.triggerKind}</span>
                      {job.usedFallbackTemplate && <StatusBadge tone="warning">Mẫu sư phạm dự phòng</StatusBadge>}
                    </div>
                    <p className="mt-1 text-xs text-slate-600">
                      Provider: <strong>{job.providerName ?? 'Chưa chạy'}</strong> · Thử {job.attemptCount}/{job.maxAttempts} · Cập nhật {formatDateTime(job.updatedAt)}
                    </p>
                    {job.errorMessage && <p className="mt-1 text-xs text-amber-800">{job.errorMessage}</p>}
                  </div>
                  <div className="flex flex-wrap gap-2">
                    {job.resultActivityId && (
                      <Button size="sm" variant="secondary" onClick={() => { setTab('activities'); setSelectedId(job.resultActivityId); }}>
                        Mở hoạt động
                      </Button>
                    )}
                    {['FAILED', 'BLOCKED'].includes(job.status) && (
                      <Button size="sm" variant="secondary" loading={retryJobMutation.isPending} onClick={() => retryJobMutation.mutate(job.id)}>
                        Thử lại
                      </Button>
                    )}
                    {['QUEUED', 'RUNNING'].includes(job.status) && (
                      <Button size="sm" variant="ghost" loading={cancelJobMutation.isPending} onClick={() => cancelJobMutation.mutate(job.id)}>
                        Hủy
                      </Button>
                    )}
                  </div>
                </article>
              ))}
            </div>
          )}
        </SectionCard>
      ) : (
        <div className="grid gap-5 xl:grid-cols-[.75fr_1.25fr]">
          <SectionCard
            title="Hoạt động theo 8 môn học"
            description="Chọn một hoạt động để xem trước tương tác (dry-run), chỉnh sửa hoặc duyệt xuất bản."
          >
            <div className="mb-3 grid gap-2 sm:grid-cols-2">
              <Select aria-label="Lọc môn học" value={subjectFilter} onChange={(e) => setSubjectFilter(e.target.value)}>
                <option value="">Tất cả 8 môn học</option>
                {Object.entries(SUBJECT_LABELS).map(([code, label]) => (
                  <option key={code} value={code}>{label}</option>
                ))}
              </Select>
              <Select aria-label="Lọc trạng thái hoạt động" value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
                <option value="">Mọi trạng thái</option>
                {Object.entries(STATUS_LABELS).map(([code, label]) => (
                  <option key={code} value={code}>{label}</option>
                ))}
              </Select>
            </div>

            {activities.isPending ? <LoadingState label="Đang tải hoạt động tương tác…" rows={3} /> : activities.isError ? (
              <ErrorState message={toUserMessage(activities.error)} onRetry={() => void activities.refetch()} />
            ) : !activities.data?.length ? (
              <EmptyState icon={<Sparkles aria-hidden className="h-5 w-5" />} title="Chưa có hoạt động tương tác" description="Các bản nháp tương tác sẽ xuất hiện sau khi hồ sơ bài học được phê duyệt ở mục Biên soạn học liệu." />
            ) : (
              <ul className="space-y-2">
                {activities.data.map((item) => (
                  <li key={item.id}>
                    <button
                      type="button"
                      onClick={() => openActivity(item)}
                      className={`w-full rounded-xl border p-3 text-left transition-colors ${selectedId === item.id ? 'border-brand-400 bg-brand-50/50' : 'border-slate-200 hover:bg-slate-50'}`}
                    >
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <StatusBadge tone="brand">{SUBJECT_LABELS[item.subjectCode] ?? item.subjectName}</StatusBadge>
                        <StatusBadge tone={statusTone(item.status)}>{STATUS_LABELS[item.status] ?? item.status}</StatusBadge>
                      </div>
                      <p className="mt-2 text-sm font-semibold text-slate-900">{item.title}</p>
                      <p className="mt-1 text-xs text-slate-500">
                        Loại: <code className="font-mono">{item.activityType}</code> · v{item.currentVersionNo} · Lớp {item.grade}
                      </p>
                      {item.isStale && (
                        <p className="mt-1.5 flex items-center gap-1 text-xs font-semibold text-amber-800">
                          <AlertTriangle aria-hidden className="h-3.5 w-3.5" />
                          Nguồn bài học/trích dẫn đã thay đổi
                        </p>
                      )}
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </SectionCard>

          <div className="space-y-5">
            {!selectedId ? (
              <SectionCard title="Chi tiết & Xem trước tương tác">
                <EmptyState icon={<Eye aria-hidden className="h-5 w-5" />} title="Chọn một hoạt động bên trái" description="Tại đây bạn có thể tương tác thử (Dry-Run Preview), chỉnh sửa phiên bản, so sánh diff và thực hiện cổng phê duyệt/xuất bản độc lập." />
              </SectionCard>
            ) : detail.isPending ? (
              <LoadingState label="Đang tải chi tiết hoạt động…" rows={4} />
            ) : detail.isError || !detail.data || !currentActivity ? (
              <ErrorState message={detail.isError ? toUserMessage(detail.error) : 'Không tìm thấy hoạt động.'} onRetry={() => void detail.refetch()} />
            ) : (
              <>
                <SectionCard
                  title={currentActivity.title}
                  description={`Phiên bản v${currentActivity.currentVersionNo} · ${SUBJECT_LABELS[currentActivity.subjectCode] ?? currentActivity.subjectName} · Kiểm định: ${currentActivity.validationState}`}
                  actions={
                    <div className="flex flex-wrap gap-1.5">
                      <Button size="sm" variant={detailMode === 'preview' ? 'primary' : 'secondary'} onClick={() => setDetailMode('preview')}>
                        Xem trước
                      </Button>
                      <Button size="sm" variant={detailMode === 'edit' ? 'primary' : 'secondary'} disabled={currentActivity.status === 'PUBLISHED'} onClick={openEditTab}>
                        Chỉnh sửa nháp
                      </Button>
                      <Button size="sm" variant={detailMode === 'diff' ? 'primary' : 'secondary'} leftIcon={<GitCompare aria-hidden className="h-3.5 w-3.5" />} onClick={() => setDetailMode('diff')}>
                        So sánh ({detail.data.versions.length})
                      </Button>
                    </div>
                  }
                >
                  {currentActivity.isStale && (
                    <div className="mb-4">
                      <InlineAlert tone="warning" title="Cảnh báo nguồn cũ (STALE)">
                        {currentActivity.staleReason ?? 'Bài học hoặc trích dẫn nguồn đã thay đổi.'} Bạn cần tái sinh hoặc cập nhật bản nháp và duyệt lại trước khi xuất bản.
                        <div className="mt-2">
                          <Button size="sm" variant="secondary" loading={regenMutation.isPending} onClick={() => regenMutation.mutate(currentActivity.snapshotId)}>
                            Tái sinh bản nháp từ nguồn mới
                          </Button>
                        </div>
                      </InlineAlert>
                    </div>
                  )}

                  {detail.data.snapshot && (
                    <div className="mb-4 grid gap-2 rounded-lg bg-slate-50 p-3 text-xs text-slate-700 sm:grid-cols-3">
                      <div><span className="text-slate-500">Bài học SQL:</span> <strong className="block text-slate-900">{detail.data.snapshot.lessonTitle}</strong></div>
                      <div><span className="text-slate-500">Mạch / Chủ đề:</span> <strong className="block text-slate-900">{detail.data.snapshot.domainName} · {detail.data.snapshot.topicName}</strong></div>
                      <div><span className="text-slate-500">Độ tin cậy Skill:</span> <strong className="block text-slate-900">{detail.data.snapshot.taxonomyConfidence}</strong></div>
                    </div>
                  )}

                  {detailMode === 'preview' && detail.data.currentSpec && (
                    <ActivityRendererRegistry
                      spec={detail.data.currentSpec}
                      mode="academic-preview"
                      onSubmit={(payload) => academicInteractiveApi.previewGrade(currentActivity.id, payload)}
                    />
                  )}

                  {detailMode === 'edit' && (
                    <div className="space-y-3 rounded-xl border border-slate-200 p-4">
                      <FormField id="edit-act-title" label="Tiêu đề hoạt động" required>
                        <TextInput id="edit-act-title" value={editTitle} onChange={(e) => setEditTitle(e.target.value)} />
                      </FormField>
                      <FormField id="edit-act-goal" label="Mục tiêu học tập hiển thị cho học sinh" required>
                        <Textarea id="edit-act-goal" rows={3} value={editGoal} onChange={(e) => setEditGoal(e.target.value)} />
                      </FormField>
                      <FormField id="edit-act-summary" label="Tóm tắt lý do chỉnh sửa" required>
                        <TextInput id="edit-act-summary" value={editChangeSummary} onChange={(e) => setEditChangeSummary(e.target.value)} placeholder="Ví dụ: Làm rõ gợi ý công thức đỉnh parabol" />
                      </FormField>
                      <Button loading={saveEditMutation.isPending} onClick={() => saveEditMutation.mutate()}>
                        Lưu thành phiên bản mới (v{currentActivity.currentVersionNo + 1})
                      </Button>
                    </div>
                  )}

                  {detailMode === 'diff' && (
                    <div className="space-y-3">
                      {!diffRows.length ? (
                        <p className="text-sm text-slate-600">Hoạt động mới chỉ có 1 phiên bản (v1). Sau khi chỉnh sửa hoặc tái sinh, bảng so sánh sẽ hiển thị tại đây.</p>
                      ) : (
                        <table className="w-full text-left text-xs">
                          <thead>
                            <tr className="border-b border-slate-200 text-slate-500">
                              <th className="py-2">Trường</th>
                              <th className="py-2">Phiên bản trước (v{currentActivity.currentVersionNo - 1})</th>
                              <th className="py-2">Phiên bản hiện tại (v{currentActivity.currentVersionNo})</th>
                            </tr>
                          </thead>
                          <tbody className="divide-y divide-slate-100">
                            {diffRows.map((row) => (
                              <tr key={row.field}>
                                <td className="py-2 font-semibold text-slate-800">{row.field}</td>
                                <td className="py-2 text-slate-600">{row.before}</td>
                                <td className="py-2 font-medium text-brand-800">{row.after}</td>
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      )}
                    </div>
                  )}
                </SectionCard>

                <SectionCard
                  title="Cổng kiểm duyệt & Xuất bản độc lập"
                  description="Phê duyệt hoạt động tách biệt hoàn toàn với xuất bản; cổng Học sinh chỉ nhận bản PUBLISHED khi bài học và trích dẫn nguồn đã công bố."
                >
                  <div className="space-y-3">
                    <FormField id="interactive-review-note" label="Ghi chú kiểm duyệt học thuật" required>
                      <Textarea
                        id="interactive-review-note"
                        rows={2}
                        value={reviewNote}
                        onChange={(e) => setReviewNote(e.target.value)}
                        placeholder="Ghi rõ kết quả kiểm tra độ chính xác chuyên môn, đơn vị đo, trích dẫn và tính phù hợp lớp học…"
                      />
                    </FormField>

                    {requiresSkillConfirm && (
                      <label className="flex items-start gap-2.5 rounded-lg border border-amber-200 bg-amber-50 p-3 text-xs text-amber-950">
                        <input
                          type="checkbox"
                          checked={confirmSkillMapping}
                          onChange={(e) => setConfirmSkillMapping(e.target.checked)}
                          className="mt-0.5 h-4 w-4"
                        />
                        <span>Xác nhận ánh xạ kỹ năng chuẩn (bắt buộc vì kỹ năng xuất phát từ fallback mục tiêu DeepTutor).</span>
                      </label>
                    )}

                    <div className="flex flex-wrap gap-2">
                      {currentActivity.status === 'DRAFT' && (
                        <Button variant="secondary" loading={submitReviewMutation.isPending} onClick={() => submitReviewMutation.mutate()}>
                          Gửi vào hàng đợi duyệt
                        </Button>
                      )}
                      {['DRAFT', 'IN_REVIEW'].includes(currentActivity.status) && !currentActivity.isStale && (
                        <Button
                          variant="primary"
                          loading={approveMutation.isPending}
                          onClick={() => approveMutation.mutate()}
                          leftIcon={<CheckCircle2 aria-hidden className="h-4 w-4" />}
                        >
                          Phê duyệt hoạt động
                        </Button>
                      )}
                      {['DRAFT', 'IN_REVIEW'].includes(currentActivity.status) && (
                        <Button
                          variant="danger"
                          loading={rejectMutation.isPending}
                          onClick={() => rejectMutation.mutate()}
                          leftIcon={<XCircle aria-hidden className="h-4 w-4" />}
                        >
                          Từ chối
                        </Button>
                      )}
                      {['APPROVED', 'UNPUBLISHED'].includes(currentActivity.status) && !currentActivity.isStale && (
                        <Button
                          variant="warning"
                          loading={publishMutation.isPending}
                          onClick={() => publishMutation.mutate()}
                          leftIcon={<Send aria-hidden className="h-4 w-4" />}
                        >
                          Xuất bản cho học sinh
                        </Button>
                      )}
                      {currentActivity.status === 'PUBLISHED' && (
                        <Button variant="secondary" loading={unpublishMutation.isPending} onClick={() => unpublishMutation.mutate()}>
                          Gỡ xuất bản
                        </Button>
                      )}
                    </div>

                    {detail.data.reviews.length > 0 && (
                      <div className="border-t border-slate-100 pt-3">
                        <p className="text-xs font-semibold text-slate-700">Lịch sử quyết định kiểm duyệt</p>
                        <ul className="mt-2 space-y-1.5 text-xs text-slate-600">
                          {detail.data.reviews.map((rev) => (
                            <li key={rev.id}>
                              <strong>{rev.decision}</strong> (v{rev.versionNo}) · {formatDateTime(rev.createdAt)} — {rev.note}
                            </li>
                          ))}
                        </ul>
                      </div>
                    )}
                  </div>
                </SectionCard>
              </>
            )}
          </div>
        </div>
      )}
    </>
  );
};

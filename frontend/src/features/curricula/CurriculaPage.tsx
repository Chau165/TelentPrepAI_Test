import React, { useMemo, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useNavigate, useParams, Link } from 'react-router-dom';
import { BookOpen, Copy, Plus, Search, Send, WandSparkles } from 'lucide-react';
import { academicApi } from '../../lib/academicApi';
import type { CurriculumUnit, CurriculumVersion, LessonContentData, LessonDraft } from '../../lib/types';
import { CODE_PATTERN, curriculumStatusLabel, curriculumStatusTone, formatDate, parseLessonContent, toUserMessage, unitTypeLabel } from '../../lib/format';
import { useCurricula, useLessonDrafts, useSkills, useUnits } from '../../query/academicHooks';
import { queryKeys } from '../../query/keys';
import { useToast } from '../../components/ui/Toast';
import { Button, EmptyState, ErrorState, FormField, InlineAlert, LoadingState, PageHeader, SectionCard, Select, StatusBadge, TableWrapper, Td, TextInput, Textarea, Th } from '../../components/ui/primitives';
import { Modal } from '../../components/ui/Modal';
import { JsonDisclosure } from '../../components/ui/JsonDisclosure';
import { LessonPreview } from '../../components/LessonPreview';

export const CurriculaPage: React.FC = () => {
  const curricula = useCurricula();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const toast = useToast();
  const [search, setSearch] = useState('');
  const [createOpen, setCreateOpen] = useState(false);
  const [cloneTarget, setCloneTarget] = useState<CurriculumVersion | null>(null);
  const [form, setForm] = useState({ code: '', name: '' });
  const [cloneForm, setCloneForm] = useState({ code: '', name: '', versionNo: '' });
  const [formError, setFormError] = useState<string | null>(null);

  const create = useMutation({
    mutationFn: () => {
      if (!CODE_PATTERN.test(form.code.trim()) || !form.name.trim()) throw new Error('Nhập mã hợp lệ và tên chương trình.');
      return academicApi.createCurriculum({ code: form.code.trim(), name: form.name.trim() });
    },
    onSuccess: async (curriculum) => { await queryClient.invalidateQueries({ queryKey: queryKeys.curricula }); toast.notify('Đã tạo chương trình nháp.'); setCreateOpen(false); navigate(`/academic/curricula/${curriculum.id}`); },
    onError: (error) => setFormError(toUserMessage(error))
  });

  const clone = useMutation({
    mutationFn: () => {
      if (!cloneTarget || !CODE_PATTERN.test(cloneForm.code.trim()) || !cloneForm.name.trim()) throw new Error('Nhập mã và tên phiên bản mới hợp lệ.');
      const versionNo = cloneForm.versionNo ? Number(cloneForm.versionNo) : undefined;
      if (versionNo !== undefined && (!Number.isInteger(versionNo) || versionNo < 1)) throw new Error('Phiên bản phải là số nguyên dương.');
      return academicApi.cloneCurriculum(cloneTarget.id, { newCode: cloneForm.code.trim(), newName: cloneForm.name.trim(), newVersionNo: versionNo });
    },
    onSuccess: async (curriculum) => { await queryClient.invalidateQueries({ queryKey: queryKeys.curricula }); toast.notify('Đã tạo bản sao DRAFT để tiếp tục chỉnh sửa.'); setCloneTarget(null); navigate(`/academic/curricula/${curriculum.id}`); },
    onError: (error) => setFormError(toUserMessage(error))
  });

  const filtered = useMemo(() => (curricula.data ?? []).filter((curriculum) => `${curriculum.code} ${curriculum.name} ${curriculum.status}`.toLocaleLowerCase('vi-VN').includes(search.trim().toLocaleLowerCase('vi-VN'))), [curricula.data, search]);

  const openClone = (curriculum: CurriculumVersion) => {
    setCloneTarget(curriculum);
    setCloneForm({ code: `${curriculum.code}-V2`, name: `${curriculum.name} — phiên bản mới`, versionNo: String(curriculum.versionNo + 1) });
    setFormError(null);
  };

  return (
    <>
      <PageHeader title="Chương trình học" description="Quản lý cấu trúc chương trình theo phiên bản. Bản đã xuất bản là bất biến; hãy tạo bản sao DRAFT để chỉnh sửa tiếp." primaryAction={<Button onClick={() => { setCreateOpen(true); setFormError(null); }} leftIcon={<Plus aria-hidden className="h-4 w-4" />}>Tạo chương trình</Button>} />
      <SectionCard title="Danh sách chương trình" description={`${filtered.length} chương trình`} actions={<div className="relative w-full sm:w-64"><Search aria-hidden className="absolute left-3 top-2.5 h-4 w-4 text-slate-400" /><TextInput aria-label="Tìm chương trình" className="pl-9" placeholder="Tìm mã hoặc tên…" value={search} onChange={(event) => setSearch(event.target.value)} /></div>}>
        {curricula.isPending ? <LoadingState label="Đang tải chương trình…" /> : curricula.isError ? <ErrorState message={toUserMessage(curricula.error)} onRetry={() => void curricula.refetch()} /> : !filtered.length ? <EmptyState icon={<BookOpen aria-hidden className="h-5 w-5" />} title={curricula.data?.length ? 'Không có chương trình phù hợp' : 'Chưa có chương trình học'} description={curricula.data?.length ? 'Thử thay đổi từ khóa.' : 'Tạo chương trình nháp để bắt đầu xây dựng cấu trúc học tập.'} action={!curricula.data?.length ? <Button onClick={() => setCreateOpen(true)}>Tạo chương trình đầu tiên</Button> : undefined} /> : <TableWrapper><table className="min-w-full divide-y divide-slate-200"><thead><tr><Th>Mã chương trình</Th><Th>Tên</Th><Th>Phiên bản</Th><Th>Trạng thái</Th><Th>Ngày tạo</Th><Th>Xuất bản</Th><Th>Thao tác</Th></tr></thead><tbody className="divide-y divide-slate-100">{filtered.map((curriculum) => <tr key={curriculum.id}><Td><Link to={`/academic/curricula/${curriculum.id}`} className="font-mono text-xs font-semibold text-brand-700 hover:underline">{curriculum.code}</Link></Td><Td className="font-medium text-slate-900">{curriculum.name}</Td><Td>v{curriculum.versionNo}</Td><Td><StatusBadge tone={curriculumStatusTone(curriculum.status)}>{curriculumStatusLabel(curriculum.status)}</StatusBadge></Td><Td>{formatDate(curriculum.createdAt)}</Td><Td>{formatDate(curriculum.publishedAt)}</Td><Td><div className="flex flex-wrap gap-1"><Button size="sm" variant="ghost" onClick={() => navigate(`/academic/curricula/${curriculum.id}`)}>Mở</Button><Button size="sm" variant="secondary" leftIcon={<Copy aria-hidden className="h-3.5 w-3.5" />} onClick={() => openClone(curriculum)}>Sao chép</Button></div></Td></tr>)}</tbody></table></TableWrapper>}
      </SectionCard>

      <Modal open={createOpen} onClose={() => setCreateOpen(false)} title="Tạo chương trình học" description="Chương trình mới được tạo ở trạng thái DRAFT." footer={<><Button variant="secondary" onClick={() => setCreateOpen(false)}>Hủy</Button><Button loading={create.isPending} onClick={() => create.mutate()}>Tạo chương trình</Button></>}>
        <form className="space-y-4" onSubmit={(event) => { event.preventDefault(); create.mutate(); }}><FormField id="curriculum-code" label="Mã chương trình" required><TextInput id="curriculum-code" value={form.code} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField><FormField id="curriculum-name" label="Tên chương trình" required><TextInput id="curriculum-name" value={form.name} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField>{formError && <p role="alert" className="text-sm text-red-700">{formError}</p>}</form>
      </Modal>

      <Modal open={!!cloneTarget} onClose={() => setCloneTarget(null)} title="Tạo phiên bản DRAFT mới" description={`Sao chép cấu trúc từ ${cloneTarget?.code ?? ''}. Bản nguồn không thay đổi.`} footer={<><Button variant="secondary" onClick={() => setCloneTarget(null)}>Hủy</Button><Button loading={clone.isPending} onClick={() => clone.mutate()}>Tạo bản sao</Button></>}>
        <form className="space-y-4" onSubmit={(event) => { event.preventDefault(); clone.mutate(); }}><FormField id="clone-code" label="Mã mới" required><TextInput id="clone-code" value={cloneForm.code} onChange={(event) => setCloneForm({ ...cloneForm, code: event.target.value })} /></FormField><FormField id="clone-name" label="Tên phiên bản" required><TextInput id="clone-name" value={cloneForm.name} onChange={(event) => setCloneForm({ ...cloneForm, name: event.target.value })} /></FormField><FormField id="clone-version" label="Số phiên bản" hint="Để trống để máy chủ tự chọn số phiên bản tiếp theo."><TextInput id="clone-version" type="number" min="1" value={cloneForm.versionNo} onChange={(event) => setCloneForm({ ...cloneForm, versionNo: event.target.value })} /></FormField>{formError && <p role="alert" className="text-sm text-red-700">{formError}</p>}</form>
      </Modal>
    </>
  );
};

export const CurriculumDetailPage: React.FC = () => {
  const { id = '' } = useParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const toast = useToast();
  const curricula = useCurricula();
  const skills = useSkills();
  const curriculum = curricula.data?.find((item) => item.id === id);
  const units = useUnits(id || null);
  const lessons = useLessonDrafts(id || null);
  const [unitOpen, setUnitOpen] = useState(false);
  const [unitForm, setUnitForm] = useState({ title: '', unitType: 'CHAPTER', parentUnitId: '', skillId: '', estimatedMinutes: '' });
  const [unitError, setUnitError] = useState<string | null>(null);
  const [editingLesson, setEditingLesson] = useState<LessonDraft | null>(null);
  const [lessonTitle, setLessonTitle] = useState('');
  const [lessonBody, setLessonBody] = useState('');
  const [lessonFormError, setLessonFormError] = useState<string | null>(null);
  const [publishOpen, setPublishOpen] = useState(false);

  const createUnit = useMutation({
    mutationFn: () => {
      if (!unitForm.title.trim()) throw new Error('Nhập tiêu đề đơn vị chương trình.');
      const estimatedMinutes = unitForm.estimatedMinutes ? Number(unitForm.estimatedMinutes) : null;
      if (estimatedMinutes !== null && (!Number.isInteger(estimatedMinutes) || estimatedMinutes < 1)) throw new Error('Thời lượng phải là số nguyên dương.');
      return academicApi.createUnit(id, { title: unitForm.title.trim(), unitType: unitForm.unitType, parentUnitId: unitForm.parentUnitId || null, skillId: unitForm.skillId || null, estimatedMinutes });
    },
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: queryKeys.units(id) }); toast.notify('Đã thêm đơn vị chương trình.'); setUnitOpen(false); },
    onError: (error) => setUnitError(toUserMessage(error))
  });

  const updateLesson = useMutation({
    mutationFn: () => {
      if (!editingLesson) throw new Error('Chưa chọn bài học.');
      if (!lessonTitle.trim() || !lessonBody.trim()) throw new Error('Tiêu đề và nội dung bài học không được để trống.');
      let parsed: unknown;
      try { parsed = JSON.parse(lessonBody); } catch { throw new Error('Nội dung phải là JSON hợp lệ.'); }
      if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed) || typeof (parsed as LessonContentData).body !== 'string') throw new Error('Nội dung cần là đối tượng có trường body dạng văn bản.');
      return academicApi.patchLesson(editingLesson.lessonId, { title: lessonTitle.trim(), contentJson: JSON.stringify({ ...parsed as LessonContentData, title: lessonTitle.trim() }) });
    },
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: queryKeys.lessonDrafts(id) }); toast.notify('Đã lưu bài học DRAFT.'); setEditingLesson(null); },
    onError: (error) => setLessonFormError(toUserMessage(error))
  });

  const publish = useMutation({
    mutationFn: () => academicApi.publishCurriculum(id),
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: queryKeys.curricula }); toast.notify('Chương trình đã xuất bản.'); setPublishOpen(false); },
    onError: (error) => toast.notify(toUserMessage(error), 'error')
  });

  if (curricula.isPending) return <LoadingState label="Đang tải chương trình…" />;
  if (curricula.isError) return <ErrorState message={toUserMessage(curricula.error)} onRetry={() => void curricula.refetch()} />;
  if (!curriculum) return <EmptyState title="Không tìm thấy chương trình" description="Chương trình có thể đã bị chuyển hoặc đường dẫn không chính xác." action={<Button variant="secondary" onClick={() => navigate('/academic/curricula')}>Về danh sách chương trình</Button>} />;

  const openLessonEdit = (lesson: LessonDraft) => {
    const parsed = parseLessonContent(lesson.contentJson);
    setEditingLesson(lesson);
    setLessonTitle(lesson.lessonTitle);
    setLessonBody(JSON.stringify(parsed.data ?? { title: lesson.lessonTitle, body: parsed.body, citations: [] }, null, 2));
    setLessonFormError(parsed.error);
  };

  return (
    <>
      <PageHeader breadcrumbs={[{ label: 'Chương trình học', to: '/academic/curricula' }, { label: curriculum.code }]} title={curriculum.name} description={`${curriculum.code} · Phiên bản ${curriculum.versionNo} · Tạo ${formatDate(curriculum.createdAt)}`} primaryAction={curriculum.status === 'DRAFT' ? <Button variant="warning" disabled={!units.data?.length} onClick={() => setPublishOpen(true)} leftIcon={<Send aria-hidden className="h-4 w-4" />}>Xuất bản</Button> : undefined} secondaryActions={<Link to="/academic/ai-studio" className="button-link-primary inline-flex items-center gap-2"><WandSparkles aria-hidden className="h-4 w-4" />AI Studio</Link>} />
      {curriculum.status !== 'DRAFT' && <InlineAlert tone="info" title="Chương trình đã xuất bản">Cấu trúc và bài học của bản này không thể chỉnh sửa. Tạo bản sao DRAFT nếu cần cập nhật.</InlineAlert>}
      <div className="mt-5 grid gap-5 xl:grid-cols-[.8fr_1.2fr]">
        <SectionCard title="Cấu trúc chương trình" description="Thêm chương, chủ đề hoặc bài học theo thứ tự." actions={curriculum.status === 'DRAFT' ? <Button size="sm" onClick={() => { setUnitError(null); setUnitOpen(true); }} leftIcon={<Plus aria-hidden className="h-3.5 w-3.5" />}>Thêm đơn vị</Button> : undefined}>
          {units.isPending ? <LoadingState label="Đang tải cấu trúc…" rows={3} /> : units.isError ? <ErrorState message={toUserMessage(units.error)} onRetry={() => void units.refetch()} /> : !units.data?.length ? <EmptyState title="Chưa có cấu trúc" description="Thêm chương đầu tiên để tạo chương trình học." action={curriculum.status === 'DRAFT' ? <Button onClick={() => setUnitOpen(true)}>Thêm đơn vị đầu tiên</Button> : undefined} /> : <UnitTree units={units.data} lessons={lessons.data ?? []} />}
        </SectionCard>
        <SectionCard title="Bài học nháp & nội dung" description="Nội dung sinh bởi AI là DRAFT và cần người biên tập. Chỉ chỉnh sửa được khi chương trình còn DRAFT.">
          {lessons.isPending ? <LoadingState label="Đang tải bài học…" rows={3} /> : lessons.isError ? <ErrorState message={toUserMessage(lessons.error)} onRetry={() => void lessons.refetch()} /> : !lessons.data?.length ? <EmptyState title="Chưa có bài học nội dung" description="Thêm đơn vị LESSON hoặc dùng AI Studio để tạo bản nháp từ tài liệu đã lập chỉ mục." action={<Link to="/academic/ai-studio" className="button-link-primary inline-flex items-center gap-2"><WandSparkles aria-hidden className="h-4 w-4" />Mở AI Studio</Link>} /> : <div className="space-y-3">{lessons.data.map((lesson) => <LessonCard key={lesson.lessonId} lesson={lesson} editable={curriculum.status === 'DRAFT'} onEdit={() => openLessonEdit(lesson)} />)}</div>}
        </SectionCard>
      </div>

      <Modal open={unitOpen} onClose={() => setUnitOpen(false)} title="Thêm đơn vị chương trình" description="Đơn vị được tạo dưới chương trình DRAFT." footer={<><Button variant="secondary" onClick={() => setUnitOpen(false)}>Hủy</Button><Button loading={createUnit.isPending} onClick={() => createUnit.mutate()}>Thêm đơn vị</Button></>}>
        <form className="grid gap-4 sm:grid-cols-2" onSubmit={(event) => { event.preventDefault(); createUnit.mutate(); }}><FormField id="unit-title" label="Tiêu đề" required><TextInput id="unit-title" value={unitForm.title} onChange={(event) => setUnitForm({ ...unitForm, title: event.target.value })} /></FormField><FormField id="unit-type" label="Loại đơn vị" required><Select id="unit-type" value={unitForm.unitType} onChange={(event) => setUnitForm({ ...unitForm, unitType: event.target.value })}><option value="CHAPTER">Chương</option><option value="TOPIC">Chủ đề</option><option value="LESSON">Bài học</option></Select></FormField><FormField id="unit-parent" label="Đơn vị cha"><Select id="unit-parent" value={unitForm.parentUnitId} onChange={(event) => setUnitForm({ ...unitForm, parentUnitId: event.target.value })}><option value="">Không có</option>{units.data?.map((unit) => <option key={unit.id} value={unit.id}>{unit.title}</option>)}</Select></FormField><FormField id="unit-skill" label="Kỹ năng liên kết"><Select id="unit-skill" value={unitForm.skillId} onChange={(event) => setUnitForm({ ...unitForm, skillId: event.target.value })}><option value="">Chưa gán</option>{skills.data?.map((skill) => <option key={skill.id} value={skill.id}>{skill.code} · {skill.name}</option>)}</Select></FormField><FormField id="unit-minutes" label="Thời lượng (phút)"><TextInput id="unit-minutes" type="number" min="1" value={unitForm.estimatedMinutes} onChange={(event) => setUnitForm({ ...unitForm, estimatedMinutes: event.target.value })} /></FormField>{unitError && <p role="alert" className="sm:col-span-2 text-sm text-red-700">{unitError}</p>}</form>
      </Modal>

      <Modal open={!!editingLesson} onClose={() => setEditingLesson(null)} title="Biên tập bài học DRAFT" description="Chỉnh sửa tiêu đề và trường body. Mọi thay đổi được lưu qua API; không có thao tác duyệt hoặc xuất bản tự động." size="xl" footer={<><Button variant="secondary" onClick={() => setEditingLesson(null)}>Hủy</Button><Button loading={updateLesson.isPending} onClick={() => updateLesson.mutate()}>Lưu bản nháp</Button></>}>
        <div className="space-y-4"><FormField id="lesson-edit-title" label="Tiêu đề bài học" required><TextInput id="lesson-edit-title" value={lessonTitle} onChange={(event) => setLessonTitle(event.target.value)} /></FormField><FormField id="lesson-edit-content" label="Nội dung bài học (JSON có trường body)" required hint="Dữ liệu được lưu theo hợp đồng contentJson hiện tại của backend."><Textarea id="lesson-edit-content" rows={14} className="font-mono text-xs" value={lessonBody} onChange={(event) => setLessonBody(event.target.value)} /></FormField>{lessonFormError && <p role="alert" className="text-sm text-red-700">{lessonFormError}</p>}</div>
      </Modal>

      <Modal open={publishOpen} onClose={() => setPublishOpen(false)} title="Xuất bản chương trình?" description="Đây là thao tác có chủ đích. Sau khi xuất bản, chương trình và các đơn vị của bản này không thể chỉnh sửa; hãy kiểm tra cấu trúc trước khi tiếp tục." footer={<><Button variant="secondary" onClick={() => setPublishOpen(false)}>Quay lại rà soát</Button><Button variant="warning" loading={publish.isPending} onClick={() => publish.mutate()}>Xác nhận xuất bản</Button></>}>
        <p className="text-sm text-slate-700">Chương trình <strong>{curriculum.code}</strong> hiện có {units.data?.length ?? 0} đơn vị và {lessons.data?.length ?? 0} nội dung bài học.</p>
      </Modal>
    </>
  );
};

const UnitTree: React.FC<{ units: CurriculumUnit[]; lessons: LessonDraft[] }> = ({ units, lessons }) => {
  const sorted = [...units].sort((a, b) => a.sortOrder - b.sortOrder || a.title.localeCompare(b.title, 'vi'));
  const childrenByParent = new Map<string | null, CurriculumUnit[]>();
  for (const unit of sorted) {
    const bucket = childrenByParent.get(unit.parentUnitId) ?? [];
    bucket.push(unit);
    childrenByParent.set(unit.parentUnitId, bucket);
  }
  const lessonByUnit = new Map(lessons.map((lesson) => [lesson.unitId, lesson]));
  const visited = new Set<string>();

  const renderNode = (unit: CurriculumUnit, depth: number): React.ReactNode => {
    if (visited.has(unit.id)) return null;
    visited.add(unit.id);
    const children = childrenByParent.get(unit.id) ?? [];
    const lesson = lessonByUnit.get(unit.id);
    return <li key={unit.id} className="relative" style={{ marginLeft: depth ? `${Math.min(depth, 4) * 16}px` : undefined }}><div className="flex items-start gap-2 rounded-lg px-2 py-2 hover:bg-slate-50"><span className="mt-0.5 rounded border border-slate-200 bg-white px-1.5 py-0.5 text-[10px] font-semibold text-slate-600">{unitTypeLabel(unit.unitType)}</span><span className="min-w-0 flex-1"><span className="block text-sm font-medium text-slate-800">{unit.title}</span><span className="mt-0.5 block text-xs text-slate-500">Thứ tự {unit.sortOrder}{unit.estimatedMinutes ? ` · ${unit.estimatedMinutes} phút` : ''}</span></span>{lesson && <StatusBadge tone={lesson.approvalStatus === 'DRAFT' ? 'warning' : 'neutral'}>{lesson.approvalStatus === 'DRAFT' ? 'Bài nháp' : lesson.approvalStatus}</StatusBadge>}</div>{children.length > 0 && <ul className="border-l border-slate-200">{children.map((child) => renderNode(child, depth + 1))}</ul>}</li>;
  };
  const roots = childrenByParent.get(null) ?? [];
  const orphaned = sorted.filter((unit) => !visited.has(unit.id));
  return <ul className="space-y-1">{roots.map((unit) => renderNode(unit, 0))}{orphaned.map((unit) => renderNode(unit, 0))}</ul>;
};

const LessonCard: React.FC<{ lesson: LessonDraft; editable: boolean; onEdit: () => void }> = ({ lesson, editable, onEdit }) => {
  const parsed = parseLessonContent(lesson.contentJson);
  const content = parsed.data;
  return <article className="rounded-xl border border-slate-200 p-4">
    <div className="flex flex-wrap items-start justify-between gap-3"><div><p className="text-xs font-medium uppercase tracking-wide text-slate-500">{unitTypeLabel(lesson.unitType)} · {lesson.unitTitle}</p><h3 className="mt-1 text-sm font-semibold text-slate-900">{lesson.lessonTitle}</h3></div><div className="flex items-center gap-2"><StatusBadge tone={lesson.approvalStatus === 'DRAFT' ? 'warning' : 'neutral'}>{lesson.approvalStatus === 'DRAFT' ? 'Bản nháp' : lesson.approvalStatus}</StatusBadge>{editable && lesson.approvalStatus === 'DRAFT' && <Button size="sm" variant="secondary" onClick={onEdit}>Biên tập</Button>}</div></div>
    {content && (content.body || Array.isArray(content.blocks)) ? <div className="mt-3 max-h-64 overflow-auto rounded-lg bg-slate-50 p-3"><LessonPreview body={content.body} blocks={content.blocks} /></div> : <p className="mt-3 text-sm text-slate-500">{parsed.error ?? 'Bài học chưa có nội dung văn bản.'}</p>}
    {content?.citations?.length ? <div className="mt-3"><p className="text-xs font-semibold text-slate-600">Trích dẫn nguồn</p><ul className="mt-1 list-disc pl-5 text-xs leading-relaxed text-slate-600">{content.citations.map((citation, index) => <li key={index}>{citation.value} <span className={citation.status === 'VERIFIED_SOURCE_MATCH' ? 'font-medium text-emerald-700' : 'font-medium text-amber-700'}>({citation.status === 'VERIFIED_SOURCE_MATCH' ? 'đã đối chiếu nguồn' : 'chưa xác minh'})</span></li>)}</ul></div> : null}
    {lesson.contentJson && <div className="mt-3"><JsonDisclosure value={content?.provenance ?? parsed.data ?? lesson.contentJson} label="Thông tin nguồn và cấu trúc nội dung" /></div>}
  </article>;
};

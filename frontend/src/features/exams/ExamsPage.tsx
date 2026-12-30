import React, { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link2, Plus } from 'lucide-react';
import { academicApi } from '../../lib/academicApi';
import { CODE_PATTERN, formatDate, rulesetStatusLabel, rulesetStatusTone, scopeTypeLabel, toUserMessage } from '../../lib/format';
import { useCanonicalComponents, useComponents, useComponentCurricula, useCurricula, useHistoricalPapers, useRuleSets, useSchools, useSkills, useSources, useSubjects, useTracks } from '../../query/academicHooks';
import { queryKeys } from '../../query/keys';
import { useToast } from '../../components/ui/Toast';
import { Button, EmptyState, ErrorState, FormField, LoadingState, PageHeader, SectionCard, Select, StatusBadge, TableWrapper, Td, TextInput, Th } from '../../components/ui/primitives';
import { Modal } from '../../components/ui/Modal';
import type { ExamComponent } from '../../lib/types';

type SetupKind = 'ruleset' | 'track' | 'component' | 'component-link' | 'component-curriculum' | 'offering' | 'component-skill' | null;
const currentYear = new Date().getFullYear();

export const ExamsPage: React.FC = () => {
  const rulesets = useRuleSets();
  const tracks = useTracks();
  const canonicalComponents = useCanonicalComponents();
  const subjects = useSubjects();
  const curricula = useCurricula();
  const schools = useSchools();
  const skills = useSkills();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [kind, setKind] = useState<SetupKind>(null);
  const [selectedTrackId, setSelectedTrackId] = useState('');
  const [selectedSchoolId, setSelectedSchoolId] = useState('');
  const [selectedComponentId, setSelectedComponentId] = useState('');
  const components = useComponents(selectedTrackId || null);
  const [form, setForm] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);

  const invalidateSetup = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: queryKeys.ruleSets }),
      queryClient.invalidateQueries({ queryKey: queryKeys.tracks }),
      queryClient.invalidateQueries({ queryKey: queryKeys.canonicalComponents }),
      queryClient.invalidateQueries({ queryKey: queryKeys.curricula }),
      queryClient.invalidateQueries({ queryKey: queryKeys.schools }),
      queryClient.invalidateQueries({ queryKey: ['tracks'] }),
      queryClient.invalidateQueries({ queryKey: ['schools'] })
    ]);
  };

  const save = useMutation({
    mutationFn: async () => {
      if (kind === 'ruleset') {
        if (!CODE_PATTERN.test(form.code?.trim() ?? '') || !form.name?.trim()) throw new Error('Nhập mã hợp lệ và tên RuleSet.');
        const year = Number(form.academicYear);
        if (!Number.isInteger(year) || year < 2020 || year > 2100) throw new Error('Năm học phải trong khoảng 2020–2100.');
        return academicApi.createRuleSet({ code: form.code.trim(), name: form.name.trim(), academicYear: year, scopeType: form.scopeType, provinceCode: form.provinceCode?.trim() || null, targetSchoolName: form.targetSchoolName?.trim() || null, sourceReference: form.sourceReference?.trim() || null, isPilot: form.isPilot === 'true' });
      }
      if (kind === 'track') {
        if (!form.ruleSetId || !CODE_PATTERN.test(form.code?.trim() ?? '') || !form.name?.trim()) throw new Error('Chọn RuleSet và nhập mã, tên track hợp lệ.');
        return academicApi.createTrack({ ruleSetId: form.ruleSetId, code: form.code.trim(), name: form.name.trim(), targetSchoolGroup: form.targetSchoolGroup.trim() || null });
      }
      if (kind === 'component') {
        const weight = Number(form.weight), maxScore = Number(form.maxScore), displayOrder = Number(form.displayOrder), subjectId = form.subjectId;
        if (!selectedTrackId || !subjectId || !form.code?.trim() || !form.name?.trim() || !form.authorityName?.trim() || !form.examVersion?.trim() || !(weight > 0) || !(maxScore > 0) || !Number.isInteger(displayOrder) || displayOrder <= 0) throw new Error('Chọn track, môn thi và nhập đầy đủ thuộc tính canonical, trọng số, thứ tự hợp lệ.');
        return academicApi.createComponent(selectedTrackId, {
          code: form.code.trim(), name: form.name.trim(), subjectId, weight, maxScore,
          durationMinutes: form.durationMinutes ? Number(form.durationMinutes) : null,
          questionCount: form.questionCount ? Number(form.questionCount) : null,
          displayOrder, isRequired: form.isRequired !== 'false',
          examType: form.examType || 'COMMON', authorityScope: form.authorityScope || 'UNSPECIFIED',
          authorityName: form.authorityName.trim(), examVersion: form.examVersion.trim()
        });
      }
      if (kind === 'component-link') {
        const weight = Number(form.weight), displayOrder = Number(form.displayOrder);
        if (!selectedTrackId || !form.componentId || !(weight > 0) || !(displayOrder > 0)) throw new Error('Chọn component có sẵn và nhập trọng số, thứ tự hợp lệ.');
        return academicApi.linkComponentToTrack(selectedTrackId, form.componentId, {
          weight, displayOrder, isRequired: form.isRequired !== 'false'
        });
      }
      if (kind === 'component-curriculum') {
        if (!selectedComponentId || !form.curriculumVersionId) throw new Error('Chọn component và curriculum đã có trong danh mục.');
        return academicApi.linkComponentCurriculum(selectedComponentId, {
          curriculumVersionId: form.curriculumVersionId,
          isPrimary: form.isPrimary !== 'false'
        });
      }
      if (kind === 'offering') {
        if (!selectedSchoolId || !form.examTrackId) throw new Error('Chọn trường và track kỳ thi.');
        return academicApi.createOffering(selectedSchoolId, form.examTrackId);
      }
      if (kind === 'component-skill') {
        if (!selectedTrackId || !selectedComponentId || !form.skillId) throw new Error('Chọn kỹ năng cần gán.');
        return academicApi.linkComponentSkill(selectedTrackId, selectedComponentId, { skillId: form.skillId, priorityWeight: Number(form.priorityWeight || 1), isRequired: form.isRequired !== 'false' });
      }
      return null;
    },
    onSuccess: async () => {
      const finishedKind = kind;
      await invalidateSetup();
      if (finishedKind === 'component') await queryClient.invalidateQueries({ queryKey: queryKeys.components(selectedTrackId) });
      if (finishedKind === 'component-link') await queryClient.invalidateQueries({ queryKey: queryKeys.components(selectedTrackId) });
      if (finishedKind === 'component-curriculum') {
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: queryKeys.components(selectedTrackId) }),
          queryClient.invalidateQueries({ queryKey: queryKeys.componentCurricula(selectedComponentId) })
        ]);
      }
      toast.notify(finishedKind === 'ruleset' ? 'Đã tạo RuleSet nháp.' : finishedKind === 'track' ? 'Đã tạo track kỳ thi.' : finishedKind === 'component' ? 'Đã tạo môn thi.' : finishedKind === 'component-link' ? 'Đã gắn component có sẵn.' : finishedKind === 'component-curriculum' ? 'Đã gắn curriculum cho component.' : finishedKind === 'offering' ? 'Đã gán track cho trường.' : 'Đã gán kỹ năng cho môn thi.');
      setKind(null); setError(null); setForm({});
    },
    onError: (cause) => setError(toUserMessage(cause))
  });

  const publish = useMutation({
    mutationFn: async (id: string) => {
      if (!window.confirm('Công bố tất cả các hướng của quy chế này cho học sinh?')) throw new Error('Đã hủy xuất bản.');
      return academicApi.publishRuleSet(id);
    },
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: queryKeys.ruleSets }); toast.notify('RuleSet đã xuất bản.'); },
    onError: (cause) => toast.notify(toUserMessage(cause), 'error')
  });

  const open = (nextKind: Exclude<SetupKind, null>) => { setKind(nextKind); setForm({ academicYear: String(currentYear), scopeType: 'NATIONAL', isPilot: 'false', weight: '1', maxScore: '100', priorityWeight: '1', displayOrder: '1', isRequired: 'true', isPrimary: 'true', examType: 'COMMON', authorityScope: 'UNSPECIFIED', examVersion: '1' }); setError(null); };
  const requiredDataLoading = [rulesets, tracks, canonicalComponents, subjects, schools, skills, curricula].some((query) => query.isPending);
  const failed = [rulesets, tracks, canonicalComponents, subjects, schools, skills, curricula].some((query) => query.isError);
  const selectedTrack = tracks.data?.find((track) => track.id === selectedTrackId);
  const selectedSchool = schools.data?.find((school) => school.id === selectedSchoolId);
  const relatedRuleSet = useMemo(() => new Map((rulesets.data ?? []).map((rule) => [rule.id, rule])), [rulesets.data]);

  return (
    <>
      <PageHeader title="Kỳ thi & cấu hình" description="Thiết lập RuleSet, track, môn thi và cấu hình áp dụng cho từng trường. RuleSet và track được giữ ở trạng thái nháp cho đến khi quản lý xuất bản." primaryAction={<Button onClick={() => open('ruleset')} leftIcon={<Plus aria-hidden className="h-4 w-4" />}>Tạo RuleSet</Button>} secondaryActions={<Button variant="secondary" onClick={() => open('offering')} leftIcon={<Link2 aria-hidden className="h-4 w-4" />}>Gán kỳ thi cho trường</Button>} />
        {requiredDataLoading ? <LoadingState label="Đang tải cấu hình kỳ thi…" rows={5} /> : failed ? <ErrorState message="Không tải được danh mục cấu hình. Kiểm tra quyền truy cập hoặc thử tải lại." onRetry={() => void Promise.all([rulesets.refetch(), tracks.refetch(), canonicalComponents.refetch(), subjects.refetch(), schools.refetch(), skills.refetch(), curricula.refetch()])} /> : <div className="space-y-5">
        <SectionCard title="RuleSet tuyển sinh" description="Mỗi RuleSet mới bắt đầu ở trạng thái nháp. Xuất bản là thao tác riêng và không thể hoàn tác qua giao diện này." actions={<Button size="sm" variant="secondary" onClick={() => open('ruleset')}>Thêm RuleSet</Button>}>
          {!rulesets.data?.length ? <EmptyState title="Chưa có RuleSet" description="Tạo bộ quy tắc tuyển sinh để bắt đầu cấu hình track kỳ thi." action={<Button onClick={() => open('ruleset')}>Tạo RuleSet đầu tiên</Button>} /> : <TableWrapper><table className="min-w-full divide-y divide-slate-200"><thead><tr><Th>Mã</Th><Th>Tên</Th><Th>Năm</Th><Th>Phạm vi</Th><Th>Phiên bản</Th><Th>Trạng thái</Th><Th>Ngày tạo</Th><Th>Thao tác</Th></tr></thead><tbody className="divide-y divide-slate-100">{rulesets.data?.map((rule) => <tr key={rule.id}><Td><span className="font-mono text-xs font-semibold">{rule.code}</span></Td><Td className="font-medium text-slate-900">{rule.name}</Td><Td>{rule.academicYear}</Td><Td>{scopeTypeLabel(rule.scopeType)}</Td><Td>v{rule.versionNo}</Td><Td><StatusBadge tone={rulesetStatusTone(rule.status)}>{rulesetStatusLabel(rule.status)}</StatusBadge></Td><Td>{formatDate(rule.createdAt)}</Td><Td>{rule.status === 'DRAFT' && <Button size="sm" variant="warning" loading={publish.isPending && publish.variables === rule.id} onClick={() => publish.mutate(rule.id)}>Xuất bản</Button>}</Td></tr>)}</tbody></table></TableWrapper>}
        </SectionCard>

         <SectionCard title="Track kỳ thi" description="Track thuộc một RuleSet; curriculum được gắn ở cấp exam component dùng chung." actions={<Button size="sm" variant="secondary" onClick={() => open('track')}>Thêm track</Button>}>
           {!tracks.data?.length ? <EmptyState title="Chưa có track" description="Tạo RuleSet trước, sau đó thêm một hoặc nhiều track thi." action={<Button onClick={() => open('track')}>Tạo track</Button>} /> : <TableWrapper><table className="min-w-full divide-y divide-slate-200"><thead><tr><Th>Mã track</Th><Th>Tên track</Th><Th>RuleSet</Th><Th>Nhóm trường</Th><Th>Trạng thái</Th><Th>Thao tác</Th></tr></thead><tbody className="divide-y divide-slate-100">{tracks.data?.map((track) => <tr key={track.id}><Td><span className="font-mono text-xs font-semibold">{track.code}</span></Td><Td className="font-medium text-slate-900">{track.name}</Td><Td>{relatedRuleSet.get(track.ruleSetId)?.code ?? '—'}</Td><Td>{track.targetSchoolGroup || '—'}</Td><Td><StatusBadge tone={track.isActive ? 'success' : 'neutral'}>{track.isActive ? 'Đang hoạt động' : 'Đã tạm dừng'}</StatusBadge></Td><Td><div className="flex gap-1"><Button size="sm" variant="ghost" onClick={() => { setSelectedTrackId(track.id); open('component'); }}>Tạo component</Button><Button size="sm" variant="ghost" onClick={() => { setSelectedTrackId(track.id); open('component-link'); }}>Gắn component có sẵn</Button></div></Td></tr>)}</tbody></table></TableWrapper>}
        </SectionCard>

        <div className="grid gap-5 xl:grid-cols-2">
          <SectionCard title="Môn thi theo track" description="Chọn track để xem môn thi, trọng số và năng lực được gán.">
            <div className="mb-4 max-w-sm"><FormField id="component-track" label="Track kỳ thi"><Select id="component-track" value={selectedTrackId} onChange={(event) => { setSelectedTrackId(event.target.value); setSelectedComponentId(''); }}><option value="">Chọn track…</option>{tracks.data?.map((track) => <option key={track.id} value={track.id}>{track.code} · {track.name}</option>)}</Select></FormField></div>
             {!selectedTrack ? <p className="text-sm text-slate-500">Chọn track để xem các môn thi.</p> : components.isPending ? <LoadingState label="Đang tải môn thi…" rows={2} /> : components.isError ? <ErrorState message={toUserMessage(components.error)} onRetry={() => void components.refetch()} /> : !components.data?.length ? <EmptyState title="Track chưa có môn thi" description="Tạo hoặc gắn một component canonical để hoàn thiện cấu hình." action={<div className="flex gap-2"><Button onClick={() => open('component')}>Tạo component</Button><Button variant="secondary" onClick={() => open('component-link')}>Gắn component có sẵn</Button></div>} /> : <div className="space-y-2">{components.data?.map((component) => <ComponentRow key={component.id} component={component} trackId={selectedTrack.id} subjectName={subjects.data?.find((subject) => subject.id === component.subjectId)?.name} onLinkSkill={() => { setSelectedComponentId(component.id); open('component-skill'); }} onLinkCurriculum={() => { setSelectedComponentId(component.id); open('component-curriculum'); }} />)}<div className="flex gap-2"><Button size="sm" variant="secondary" onClick={() => open('component')}>Tạo component</Button><Button size="sm" variant="secondary" onClick={() => open('component-link')}>Gắn component có sẵn</Button></div></div>}
          </SectionCard>
          <SectionCard title="Kỳ thi áp dụng tại trường" description="Tạo offering để gắn track vào một trường cụ thể.">
            <div className="mb-4 max-w-sm"><FormField id="offering-school" label="Trường học"><Select id="offering-school" value={selectedSchoolId} onChange={(event) => setSelectedSchoolId(event.target.value)}><option value="">Chọn trường…</option>{schools.data?.map((school) => <option key={school.id} value={school.id}>{school.code} · {school.name}</option>)}</Select></FormField></div>
            {!selectedSchool ? <p className="text-sm text-slate-500">Chọn trường để tạo kỳ thi áp dụng.</p> : <div className="rounded-lg border border-slate-200 bg-slate-50 p-4"><p className="text-sm font-semibold text-slate-900">{selectedSchool.name}</p><p className="mt-1 text-xs text-slate-500">{selectedSchool.code} · {selectedSchool.provinceCode || 'Chưa có địa bàn'}</p><Button className="mt-3" size="sm" onClick={() => open('offering')}>Gán track cho trường</Button></div>}
            <div className="mt-4 border-t border-slate-100 pt-4"><p className="text-xs leading-relaxed text-slate-500">Trạng thái và quan hệ của cấu hình được máy chủ kiểm tra. Không có thao tác xóa dữ liệu trong giao diện.</p></div>
          </SectionCard>
        </div>
      </div>}

      <Modal open={!!kind} onClose={() => setKind(null)} title={kind === 'ruleset' ? 'Tạo RuleSet nháp' : kind === 'track' ? 'Tạo track kỳ thi' : kind === 'component' ? `Tạo component${selectedTrack ? ` · ${selectedTrack.code}` : ''}` : kind === 'component-link' ? `Gắn component có sẵn${selectedTrack ? ` · ${selectedTrack.code}` : ''}` : kind === 'component-curriculum' ? 'Gắn curriculum cho component' : kind === 'offering' ? 'Gán kỳ thi cho trường' : 'Gán kỹ năng cho môn thi'} description="Các trường có dấu * là bắt buộc." footer={<><Button variant="secondary" onClick={() => setKind(null)}>Hủy</Button><Button loading={save.isPending} onClick={() => { setError(null); save.mutate(); }}>Lưu cấu hình</Button></>}>
        <form className="grid gap-4 sm:grid-cols-2" onSubmit={(event) => { event.preventDefault(); setError(null); save.mutate(); }}>
          {kind === 'ruleset' && <>
            <FormField id="rule-code" label="Mã RuleSet" required><TextInput id="rule-code" value={form.code ?? ''} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField>
            <FormField id="rule-name" label="Tên RuleSet" required><TextInput id="rule-name" value={form.name ?? ''} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField>
            <FormField id="rule-year" label="Năm học" required><TextInput id="rule-year" type="number" min="2020" max="2100" value={form.academicYear ?? String(currentYear)} onChange={(event) => setForm({ ...form, academicYear: event.target.value })} /></FormField>
            <FormField id="rule-scope" label="Phạm vi" required><Select id="rule-scope" value={form.scopeType ?? 'NATIONAL'} onChange={(event) => setForm({ ...form, scopeType: event.target.value })}><option value="NATIONAL">Toàn quốc</option><option value="PROVINCE">Cấp tỉnh/thành phố</option><option value="SCHOOL">Cấp trường</option></Select></FormField>
            {form.scopeType === 'PROVINCE' && <FormField id="rule-province" label="Mã tỉnh/thành phố" required><TextInput id="rule-province" value={form.provinceCode ?? ''} onChange={(event) => setForm({ ...form, provinceCode: event.target.value })} /></FormField>}
            {form.scopeType === 'SCHOOL' && <FormField id="rule-target" label="Tên trường áp dụng" required><TextInput id="rule-target" value={form.targetSchoolName ?? ''} onChange={(event) => setForm({ ...form, targetSchoolName: event.target.value })} /></FormField>}
            <FormField id="rule-source" label="Căn cứ / nguồn tham chiếu" className="sm:col-span-2"><TextInput id="rule-source" value={form.sourceReference ?? ''} onChange={(event) => setForm({ ...form, sourceReference: event.target.value })} /></FormField>
          </>}
           {kind === 'track' && <>
            <FormField id="track-ruleset" label="RuleSet" required className="sm:col-span-2"><Select id="track-ruleset" value={form.ruleSetId ?? ''} onChange={(event) => setForm({ ...form, ruleSetId: event.target.value })}><option value="">Chọn RuleSet…</option>{rulesets.data?.map((rule) => <option key={rule.id} value={rule.id}>{rule.code} · {rule.name} ({rule.status})</option>)}</Select></FormField>
            <FormField id="track-code" label="Mã track" required><TextInput id="track-code" value={form.code ?? ''} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField>
            <FormField id="track-name" label="Tên track" required><TextInput id="track-name" value={form.name ?? ''} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField>
            <FormField id="track-group" label="Nhóm trường"><TextInput id="track-group" value={form.targetSchoolGroup ?? ''} onChange={(event) => setForm({ ...form, targetSchoolGroup: event.target.value })} /></FormField>
           </>}
           {kind === 'component' && <>
            <FormField id="component-code" label="Mã môn thi" required><TextInput id="component-code" value={form.code ?? ''} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField>
            <FormField id="component-name" label="Tên môn thi" required><TextInput id="component-name" value={form.name ?? ''} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField>
            <FormField id="component-subject" label="Môn học" required><Select id="component-subject" value={form.subjectId ?? ''} onChange={(event) => setForm({ ...form, subjectId: event.target.value })}><option value="">Chọn môn…</option>{subjects.data?.map((subject) => <option key={subject.id} value={subject.id}>{subject.code} · {subject.name}</option>)}</Select></FormField>
            <FormField id="component-type" label="Loại kỳ thi của component" required><Select id="component-type" value={form.examType ?? 'COMMON'} onChange={(event) => setForm({ ...form, examType: event.target.value })}><option value="COMMON">Chung</option><option value="SPECIALIZED">Chuyên biệt</option><option value="SCHOOL_SPECIFIC">Riêng của trường</option><option value="OTHER">Khác</option></Select></FormField>
             <FormField id="component-authority-scope" label="Phạm vi cơ quan ra đề" required><Select id="component-authority-scope" value={form.authorityScope ?? 'UNSPECIFIED'} onChange={(event) => setForm({ ...form, authorityScope: event.target.value })}><option value="UNSPECIFIED">Chưa xác định</option><option value="NATIONAL">Toàn quốc</option><option value="PROVINCE">Cấp tỉnh/thành phố</option><option value="SCHOOL">Cấp trường</option><option value="OTHER">Khác</option></Select></FormField>
             <FormField id="component-authority-name" label="Cơ quan ra đề" required><TextInput id="component-authority-name" value={form.authorityName ?? ''} onChange={(event) => setForm({ ...form, authorityName: event.target.value })} placeholder="Ví dụ: Sở GDĐT / Bộ GDĐT" /></FormField>
             <FormField id="component-version" label="Phiên bản kỳ thi" required><TextInput id="component-version" value={form.examVersion ?? '1'} onChange={(event) => setForm({ ...form, examVersion: event.target.value })} /></FormField>
             <FormField id="component-weight" label="Trọng số trong track" required><TextInput id="component-weight" type="number" min="0.01" step="0.01" value={form.weight ?? '1'} onChange={(event) => setForm({ ...form, weight: event.target.value })} /></FormField>
             <FormField id="component-order" label="Thứ tự trong track" required><TextInput id="component-order" type="number" min="1" step="1" value={form.displayOrder ?? '1'} onChange={(event) => setForm({ ...form, displayOrder: event.target.value })} /></FormField>
             <FormField id="component-required" label="Bắt buộc trong track"><Select id="component-required" value={form.isRequired ?? 'true'} onChange={(event) => setForm({ ...form, isRequired: event.target.value })}><option value="true">Bắt buộc</option><option value="false">Tùy chọn</option></Select></FormField>
            <FormField id="component-score" label="Điểm tối đa" required><TextInput id="component-score" type="number" min="0.01" step="0.01" value={form.maxScore ?? '100'} onChange={(event) => setForm({ ...form, maxScore: event.target.value })} /></FormField>
            <FormField id="component-duration" label="Thời lượng (phút)"><TextInput id="component-duration" type="number" min="1" value={form.durationMinutes ?? ''} onChange={(event) => setForm({ ...form, durationMinutes: event.target.value })} /></FormField>
             <FormField id="component-count" label="Số câu dự kiến"><TextInput id="component-count" type="number" min="1" value={form.questionCount ?? ''} onChange={(event) => setForm({ ...form, questionCount: event.target.value })} /></FormField>
           </>}
           {kind === 'component-link' && <>
             <p className="sm:col-span-2 text-sm text-slate-600">Chọn một component intrinsic đã có; trọng số và thứ tự chỉ thuộc track này.</p>
             <FormField id="component-link-existing" label="Component canonical" required className="sm:col-span-2"><Select id="component-link-existing" value={form.componentId ?? ''} onChange={(event) => setForm({ ...form, componentId: event.target.value })}><option value="">Chọn component…</option>{canonicalComponents.data?.map((component) => <option key={component.id} value={component.id}>{component.code} · {component.name} · {component.examType} · {component.authorityName} · v{component.examVersion}</option>)}</Select></FormField>
             <FormField id="component-link-weight" label="Trọng số của track" required><TextInput id="component-link-weight" type="number" min="0.01" step="0.01" value={form.weight ?? '1'} onChange={(event) => setForm({ ...form, weight: event.target.value })} /></FormField>
             <FormField id="component-link-order" label="Thứ tự hiển thị" required><TextInput id="component-link-order" type="number" min="1" step="1" value={form.displayOrder ?? '1'} onChange={(event) => setForm({ ...form, displayOrder: event.target.value })} /></FormField>
             <FormField id="component-link-required" label="Bắt buộc"><Select id="component-link-required" value={form.isRequired ?? 'true'} onChange={(event) => setForm({ ...form, isRequired: event.target.value })}><option value="true">Bắt buộc</option><option value="false">Tùy chọn</option></Select></FormField>
           </>}
           {kind === 'component-curriculum' && <>
             <p className="sm:col-span-2 text-sm text-slate-600">Curriculum được gắn ở component để có thể dùng lại qua nhiều track.</p>
             <FormField id="component-curriculum-select" label="Curriculum version" required className="sm:col-span-2"><Select id="component-curriculum-select" value={form.curriculumVersionId ?? ''} onChange={(event) => setForm({ ...form, curriculumVersionId: event.target.value })}><option value="">Chọn curriculum…</option>{curricula.data?.map((curriculum) => <option key={curriculum.id} value={curriculum.id}>{curriculum.code} · {curriculum.name} (v{curriculum.versionNo}, {curriculum.status})</option>)}</Select></FormField>
             <FormField id="component-curriculum-primary" label="Curriculum chính"><Select id="component-curriculum-primary" value={form.isPrimary ?? 'true'} onChange={(event) => setForm({ ...form, isPrimary: event.target.value })}><option value="true">Đặt làm chính</option><option value="false">Không đặt làm chính</option></Select></FormField>
           </>}
          {kind === 'offering' && <>
            <FormField id="offering-modal-school" label="Trường" required className="sm:col-span-2"><Select id="offering-modal-school" value={selectedSchoolId} onChange={(event) => setSelectedSchoolId(event.target.value)}><option value="">Chọn trường…</option>{schools.data?.map((school) => <option key={school.id} value={school.id}>{school.code} · {school.name}</option>)}</Select></FormField>
            <FormField id="offering-modal-track" label="Track kỳ thi" required className="sm:col-span-2"><Select id="offering-modal-track" value={form.examTrackId ?? ''} onChange={(event) => setForm({ ...form, examTrackId: event.target.value })}><option value="">Chọn track…</option>{tracks.data?.map((track) => <option key={track.id} value={track.id}>{track.code} · {track.name}</option>)}</Select></FormField>
          </>}
          {kind === 'component-skill' && <>
            <p className="sm:col-span-2 text-sm text-slate-600">Track <strong>{selectedTrack?.code}</strong>; chọn kỹ năng thuộc kho kiến thức.</p>
            <FormField id="component-skill-select" label="Kỹ năng" required className="sm:col-span-2"><Select id="component-skill-select" value={form.skillId ?? ''} onChange={(event) => setForm({ ...form, skillId: event.target.value })}><option value="">Chọn kỹ năng…</option>{skills.data?.map((skill) => <option key={skill.id} value={skill.id}>{skill.code} · {skill.name}</option>)}</Select></FormField>
            <FormField id="component-skill-weight" label="Trọng số ưu tiên"><TextInput id="component-skill-weight" type="number" min="0.01" step="0.01" value={form.priorityWeight ?? '1'} onChange={(event) => setForm({ ...form, priorityWeight: event.target.value })} /></FormField>
            <FormField id="component-skill-required" label="Yêu cầu bắt buộc"><Select id="component-skill-required" value={form.isRequired ?? 'true'} onChange={(event) => setForm({ ...form, isRequired: event.target.value })}><option value="true">Bắt buộc</option><option value="false">Không bắt buộc</option></Select></FormField>
          </>}
          {error && <p role="alert" className="sm:col-span-2 text-sm text-red-700">{error}</p>}
        </form>
      </Modal>
    </>
  );
};

const ComponentRow: React.FC<{ component: ExamComponent; trackId: string; subjectName?: string; onLinkSkill: () => void; onLinkCurriculum: () => void }> = ({ component, trackId, subjectName, onLinkSkill, onLinkCurriculum }) => {
  const [expanded, setExpanded] = useState(false);
  const [paperYear, setPaperYear] = useState(String(new Date().getFullYear()));
  const [paperSession, setPaperSession] = useState('');
  const [paperCode, setPaperCode] = useState('');
  const [paperCitation, setPaperCitation] = useState('');
  const [paperMaterialId, setPaperMaterialId] = useState('');
  const [paperError, setPaperError] = useState<string | null>(null);
  const queryClient = useQueryClient();
  const toast = useToast();
  const links = useQuery({ queryKey: queryKeys.componentSkills(trackId, component.id), queryFn: () => academicApi.listComponentSkills(trackId, component.id), enabled: expanded });
  const curricula = useComponentCurricula(component.id, expanded);
  const papers = useHistoricalPapers(component.id, expanded);
  const sources = useSources();
  const linkedSources = (sources.data ?? []).filter((source) => !!source.learningMaterialId);
  const savePaper = useMutation({
    mutationFn: async () => {
      const examYear = Number(paperYear);
      if (!Number.isInteger(examYear) || examYear < 2000 || examYear > 2100 || (!paperCode.trim() && !paperSession.trim()))
        throw new Error('Nhập năm thi 2000–2100 và mã đề hoặc mã đợt thi.');
      return academicApi.createHistoricalPaper(component.id, {
        examYear,
        sessionCode: paperSession.trim() || null,
        paperCode: paperCode.trim() || null,
        authorityName: component.authorityName,
        examVersion: component.examVersion,
        sourceMaterialId: paperMaterialId || null,
        sourceCitation: paperCitation.trim() || null
      });
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.componentPapers(component.id) });
      setPaperSession(''); setPaperCode(''); setPaperCitation(''); setPaperMaterialId(''); setPaperError(null);
      toast.notify('Đã đăng ký đề thi cũ cho component.');
    },
    onError: (cause) => setPaperError(toUserMessage(cause))
  });
  return <div className="rounded-lg border border-slate-200">
    <div className="flex flex-wrap items-center justify-between gap-2 p-3">
      <button type="button" className="min-w-0 text-left" aria-expanded={expanded} onClick={() => setExpanded((value) => !value)}>
        <span className="block text-sm font-semibold text-slate-900">{component.name}</span>
        <span className="mt-0.5 block text-xs text-slate-500">{component.code} · {subjectName ?? 'Chưa rõ môn'} · {component.examType} · {component.authorityName} ({component.authorityScope}) · v{component.examVersion} · {component.weight ?? '—'}× trọng số · {component.maxScore} điểm · thứ tự {component.displayOrder ?? '—'} · {component.isRequired ? 'Bắt buộc' : 'Tùy chọn'}</span>
      </button>
      <div className="flex gap-1">
        <Button size="sm" variant="ghost" onClick={onLinkCurriculum}>Gắn curriculum</Button>
        <Button size="sm" variant="ghost" onClick={onLinkSkill}>Gán kỹ năng</Button>
      </div>
    </div>
    {expanded && <div className="space-y-3 border-t border-slate-100 px-3 py-3">
      <div>
        <p className="mb-1 text-xs font-semibold uppercase tracking-wide text-slate-500">Curriculum mapping</p>
        {curricula.isPending ? <p className="text-xs text-slate-500">Đang tải curriculum…</p> : curricula.isError ? <p className="text-xs text-red-700">{toUserMessage(curricula.error)}</p> : !curricula.data?.length ? <p className="text-xs text-slate-500">Chưa gắn curriculum.</p> : <ul className="space-y-1">{curricula.data.map((curriculum) => <li key={curriculum.id} className="flex items-center justify-between gap-2 text-xs"><span className="truncate font-medium text-slate-700">{curriculum.code} · {curriculum.name} ({curriculum.status})</span><StatusBadge tone={curriculum.isPrimary ? 'info' : 'neutral'}>{curriculum.isPrimary ? 'Chính' : `v${curriculum.versionNo}`}</StatusBadge></li>)}</ul>}
      </div>
      <div>
        <p className="mb-1 text-xs font-semibold uppercase tracking-wide text-slate-500">Kỹ năng</p>
        {links.isPending ? <p className="text-xs text-slate-500">Đang tải kỹ năng…</p> : links.isError ? <p className="text-xs text-red-700">{toUserMessage(links.error)}</p> : !links.data?.length ? <p className="text-xs text-slate-500">Chưa gán kỹ năng.</p> : <ul className="space-y-1">{links.data.map((link) => <li key={link.id} className="flex items-center justify-between gap-2 text-xs"><span className="truncate font-medium text-slate-700">{link.skillCode} · {link.skillName}</span><StatusBadge tone={link.isRequired ? 'info' : 'neutral'}>{link.isRequired ? 'Bắt buộc' : 'Tùy chọn'}</StatusBadge></li>)}</ul>}
      </div>
      <div>
        <p className="mb-1 text-xs font-semibold uppercase tracking-wide text-slate-500">Đề thi cũ của component</p>
        {papers.isPending ? <p className="text-xs text-slate-500">Đang tải đề thi cũ…</p> : papers.isError ? <p className="text-xs text-red-700">{toUserMessage(papers.error)}</p> : !papers.data?.length ? <p className="text-xs text-slate-500">Chưa đăng ký đề thi cũ.</p> : <ul className="space-y-1">{papers.data.map((paper) => <li key={paper.id} className="flex items-center justify-between gap-2 text-xs"><span className="truncate font-medium text-slate-700">{paper.examYear} · {paper.paperCode ?? paper.sessionCode ?? 'Không mã'} · {paper.authorityName ?? '—'}</span><StatusBadge tone="neutral">{paper.approvalStatus}</StatusBadge></li>)}</ul>}
        <form className="mt-3 grid gap-2 sm:grid-cols-2" onSubmit={(event) => { event.preventDefault(); setPaperError(null); savePaper.mutate(); }}>
          <FormField id={`paper-year-${component.id}`} label="Năm thi" required><TextInput id={`paper-year-${component.id}`} type="number" min="2000" max="2100" value={paperYear} onChange={(event) => setPaperYear(event.target.value)} /></FormField>
          <FormField id={`paper-code-${component.id}`} label="Mã đề"><TextInput id={`paper-code-${component.id}`} value={paperCode} onChange={(event) => setPaperCode(event.target.value)} /></FormField>
          <FormField id={`paper-session-${component.id}`} label="Mã đợt thi"><TextInput id={`paper-session-${component.id}`} value={paperSession} onChange={(event) => setPaperSession(event.target.value)} /></FormField>
          <FormField id={`paper-material-${component.id}`} label="Học liệu nguồn"><Select id={`paper-material-${component.id}`} value={paperMaterialId} onChange={(event) => setPaperMaterialId(event.target.value)}><option value="">Không gắn học liệu</option>{linkedSources.map((source) => <option key={source.id} value={source.learningMaterialId!}>{source.title || source.originalFileName}</option>)}</Select></FormField>
          <FormField id={`paper-citation-${component.id}`} label="Trích dẫn nguồn" className="sm:col-span-2"><TextInput id={`paper-citation-${component.id}`} value={paperCitation} onChange={(event) => setPaperCitation(event.target.value)} /></FormField>
          {paperError && <p role="alert" className="text-sm text-red-700 sm:col-span-2">{paperError}</p>}
          <div className="sm:col-span-2"><Button size="sm" variant="secondary" loading={savePaper.isPending} onClick={() => { setPaperError(null); savePaper.mutate(); }}>Đăng ký đề thi cũ</Button></div>
        </form>
      </div>
    </div>}
  </div>;
};

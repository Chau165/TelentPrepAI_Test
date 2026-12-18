import React, { useMemo, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { BookOpen, ChevronRight, Plus, Search } from 'lucide-react';
import { academicApi } from '../../lib/academicApi';
import { CODE_PATTERN, toUserMessage } from '../../lib/format';
import { useDomains, usePrerequisites, useSkills, useSubjects, useTopics } from '../../query/academicHooks';
import { queryKeys } from '../../query/keys';
import { useToast } from '../../components/ui/Toast';
import { Button, EmptyState, ErrorState, FormField, LoadingState, PageHeader, SectionCard, Select, TableWrapper, Td, TextInput, Th } from '../../components/ui/primitives';
import { Modal } from '../../components/ui/Modal';
import type { KnowledgeDomain, KnowledgeTopic, Skill, Subject } from '../../lib/types';

type Kind = 'subject' | 'domain' | 'topic' | 'skill' | 'prerequisite' | null;

export const KnowledgePage: React.FC = () => {
  const subjects = useSubjects();
  const domains = useDomains();
  const topics = useTopics();
  const skills = useSkills();
  const prerequisites = usePrerequisites();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [kind, setKind] = useState<Kind>(null);
  const [form, setForm] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  const [activeSubjectId, setActiveSubjectId] = useState('');
  const [activeDomainId, setActiveDomainId] = useState('');
  const [activeTopicId, setActiveTopicId] = useState('');

  const save = useMutation<unknown, unknown, void>({
    mutationFn: async () => {
      if (kind === 'subject') {
        if (!CODE_PATTERN.test(form.code?.trim() ?? '') || !form.name?.trim()) throw new Error('Nhập mã và tên môn học hợp lệ.');
        return await academicApi.createSubject({ code: form.code.trim(), name: form.name.trim() });
      }
      if (kind === 'domain') {
        if (!form.subjectId || !CODE_PATTERN.test(form.code?.trim() ?? '') || !form.name?.trim()) throw new Error('Chọn môn học và nhập mã, tên miền kiến thức.');
        return await academicApi.createDomain({ subjectId: form.subjectId, code: form.code.trim(), name: form.name.trim() });
      }
      if (kind === 'topic') {
        if (!form.domainId || !CODE_PATTERN.test(form.code?.trim() ?? '') || !form.name?.trim()) throw new Error('Chọn miền kiến thức và nhập mã, tên chủ đề.');
        return await academicApi.createTopic({ domainId: form.domainId, code: form.code.trim(), name: form.name.trim() });
      }
      if (kind === 'skill') {
        const grade = Number(form.gradeLevel), tier = Number(form.difficultyTier);
        if (!form.topicId || !CODE_PATTERN.test(form.code?.trim() ?? '') || !form.name?.trim() || !Number.isInteger(grade) || grade < 1 || grade > 12 || !Number.isInteger(tier) || tier < 1 || tier > 5) throw new Error('Chọn chủ đề và kiểm tra mã, tên, khối lớp 1–12, độ khó 1–5.');
        return await academicApi.createSkill({ topicId: form.topicId, code: form.code.trim(), name: form.name.trim(), gradeLevel: grade, difficultyTier: tier, learningObjective: form.learningObjective?.trim() || null });
      }
      if (kind === 'prerequisite') {
        if (!form.skillId || !form.prerequisiteSkillId || form.skillId === form.prerequisiteSkillId) throw new Error('Chọn hai kỹ năng khác nhau.');
        const threshold = Number(form.minMasteryThreshold);
        if (!Number.isFinite(threshold) || threshold < 0 || threshold > 100) throw new Error('Ngưỡng thành thạo phải trong khoảng 0–100%.');
        return await academicApi.addPrerequisite(form.skillId, form.prerequisiteSkillId, threshold);
      }
      return null;
    },
    onSuccess: async () => {
      await Promise.all([queryClient.invalidateQueries({ queryKey: queryKeys.subjects }), queryClient.invalidateQueries({ queryKey: queryKeys.domains }), queryClient.invalidateQueries({ queryKey: queryKeys.topics }), queryClient.invalidateQueries({ queryKey: queryKeys.skills }), queryClient.invalidateQueries({ queryKey: queryKeys.prerequisites })]);
      toast.notify(kind === 'subject' ? 'Đã thêm môn học.' : kind === 'domain' ? 'Đã thêm miền kiến thức.' : kind === 'topic' ? 'Đã thêm chủ đề.' : kind === 'skill' ? 'Đã thêm kỹ năng.' : 'Đã thêm quan hệ tiên quyết.');
      setKind(null); setForm({}); setError(null);
    },
    onError: (cause) => setError(toUserMessage(cause))
  });

  const loading = [subjects, domains, topics, skills, prerequisites].some((query) => query.isPending);
  const failed = [subjects, domains, topics, skills, prerequisites].some((query) => query.isError);
  const filteredSkills = useMemo(() => (skills.data ?? []).filter((skill) => {
    const inTopic = !activeTopicId || skill.topicId === activeTopicId;
    const needle = search.trim().toLocaleLowerCase('vi-VN');
    return inTopic && (!needle || `${skill.code} ${skill.name} ${skill.learningObjective ?? ''}`.toLocaleLowerCase('vi-VN').includes(needle));
  }), [skills.data, activeTopicId, search]);
  const domainsForSubject = domains.data?.filter((domain) => domain.subjectId === activeSubjectId) ?? [];
  const topicsForDomain = topics.data?.filter((topic) => topic.domainId === activeDomainId) ?? [];

  const open = (next: Exclude<Kind, null>) => {
    setKind(next);
    setError(null);
    setForm({ subjectId: activeSubjectId, domainId: activeDomainId, topicId: activeTopicId, gradeLevel: '9', difficultyTier: '1', minMasteryThreshold: '70' });
  };

  return (
    <>
      <PageHeader title="Kho kiến thức" description="Xây dựng hệ phân cấp môn học → miền kiến thức → chủ đề → kỹ năng, sau đó khai báo kỹ năng tiên quyết." primaryAction={<Button onClick={() => open('subject')} leftIcon={<Plus aria-hidden className="h-4 w-4" />}>Thêm môn học</Button>} />
      {loading ? <LoadingState label="Đang tải kho kiến thức…" rows={5} /> : failed ? <ErrorState message="Không tải được taxonomy học thuật." onRetry={() => void Promise.all([subjects.refetch(), domains.refetch(), topics.refetch(), skills.refetch(), prerequisites.refetch()])} /> : <div className="space-y-5">
        <SectionCard title="Cấu trúc kiến thức" description="Lọc theo cấp phân cấp để xem các kỹ năng liên quan.">
          <div className="grid gap-3 md:grid-cols-3">
            <FormField id="filter-subject" label="Môn học"><Select id="filter-subject" value={activeSubjectId} onChange={(event) => { setActiveSubjectId(event.target.value); setActiveDomainId(''); setActiveTopicId(''); }}><option value="">Tất cả môn học</option>{subjects.data?.map((subject) => <option key={subject.id} value={subject.id}>{subject.code} · {subject.name}</option>)}</Select></FormField>
            <FormField id="filter-domain" label="Miền kiến thức"><Select id="filter-domain" value={activeDomainId} disabled={!activeSubjectId} onChange={(event) => { setActiveDomainId(event.target.value); setActiveTopicId(''); }}><option value="">Tất cả miền</option>{domainsForSubject.map((domain) => <option key={domain.id} value={domain.id}>{domain.code} · {domain.name}</option>)}</Select></FormField>
            <FormField id="filter-topic" label="Chủ đề"><Select id="filter-topic" value={activeTopicId} disabled={!activeDomainId} onChange={(event) => setActiveTopicId(event.target.value)}><option value="">Tất cả chủ đề</option>{topicsForDomain.map((topic) => <option key={topic.id} value={topic.id}>{topic.code} · {topic.name}</option>)}</Select></FormField>
          </div>
          <div className="mt-4 flex flex-wrap items-center gap-2 rounded-lg bg-slate-50 p-3 text-xs text-slate-600" aria-label="Các bước phân cấp">
            <span>Môn học</span><ChevronRight aria-hidden className="h-3.5 w-3.5" /><span>Miền kiến thức</span><ChevronRight aria-hidden className="h-3.5 w-3.5" /><span>Chủ đề</span><ChevronRight aria-hidden className="h-3.5 w-3.5" /><span>Kỹ năng</span>
          </div>
          <div className="mt-4 flex flex-wrap gap-2">
            <Button size="sm" variant="secondary" onClick={() => open('domain')}>Thêm miền kiến thức</Button>
            <Button size="sm" variant="secondary" onClick={() => open('topic')}>Thêm chủ đề</Button>
            <Button size="sm" variant="secondary" onClick={() => open('skill')}>Thêm kỹ năng</Button>
          </div>
        </SectionCard>

        <SectionCard title="Danh sách kỹ năng" description={`${filteredSkills.length} kỹ năng trong bộ lọc hiện tại.`} actions={<div className="relative w-full sm:w-64"><Search aria-hidden className="absolute left-3 top-2.5 h-4 w-4 text-slate-400" /><TextInput aria-label="Tìm kỹ năng" className="pl-9" placeholder="Tìm mã, tên, mục tiêu…" value={search} onChange={(event) => setSearch(event.target.value)} /></div>}>
          {!filteredSkills.length ? <EmptyState icon={<BookOpen aria-hidden className="h-5 w-5" />} title={skills.data?.length ? 'Không có kỹ năng phù hợp' : 'Chưa có kỹ năng'} description={skills.data?.length ? 'Thử thay đổi bộ lọc hoặc từ khóa.' : 'Thêm môn học và chủ đề trước khi tạo kỹ năng.'} action={!skills.data?.length ? <Button onClick={() => open('skill')}>Thêm kỹ năng</Button> : undefined} /> : <TableWrapper><table className="min-w-full divide-y divide-slate-200"><thead><tr><Th>Mã kỹ năng</Th><Th>Tên kỹ năng</Th><Th>Chủ đề</Th><Th>Khối lớp</Th><Th>Độ khó</Th><Th>Mục tiêu</Th></tr></thead><tbody className="divide-y divide-slate-100">{filteredSkills.map((skill) => <SkillRow key={skill.id} skill={skill} topics={topics.data ?? []} domains={domains.data ?? []} subjects={subjects.data ?? []} />)}</tbody></table></TableWrapper>}
        </SectionCard>

        <SectionCard title="Quan hệ tiên quyết" description="Một kỹ năng có thể yêu cầu đạt ngưỡng thành thạo ở kỹ năng nền trước đó." actions={<Button size="sm" variant="secondary" onClick={() => open('prerequisite')}>Thêm tiên quyết</Button>}>
          {!prerequisites.data?.length ? <EmptyState title="Chưa có quan hệ tiên quyết" description="Định nghĩa kỹ năng nền để hỗ trợ lộ trình học tập." action={<Button onClick={() => open('prerequisite')}>Thêm quan hệ</Button>} /> : <TableWrapper><table className="min-w-full divide-y divide-slate-200"><thead><tr><Th>Kỹ năng cần học</Th><Th>Kỹ năng tiên quyết</Th><Th>Ngưỡng thành thạo</Th></tr></thead><tbody className="divide-y divide-slate-100">{prerequisites.data?.map((edge) => <tr key={edge.id}><Td>{skills.data?.find((skill) => skill.id === edge.skillId)?.code ?? '—'} · {skills.data?.find((skill) => skill.id === edge.skillId)?.name ?? 'Không còn trong danh mục'}</Td><Td>{skills.data?.find((skill) => skill.id === edge.prerequisiteSkillId)?.code ?? '—'} · {skills.data?.find((skill) => skill.id === edge.prerequisiteSkillId)?.name ?? 'Không còn trong danh mục'}</Td><Td>{Math.round(edge.minMasteryThreshold)}%</Td></tr>)}</tbody></table></TableWrapper>}
        </SectionCard>
      </div>}

      <Modal open={!!kind} onClose={() => setKind(null)} title={kind === 'subject' ? 'Thêm môn học' : kind === 'domain' ? 'Thêm miền kiến thức' : kind === 'topic' ? 'Thêm chủ đề' : kind === 'skill' ? 'Thêm kỹ năng' : 'Thêm kỹ năng tiên quyết'} description="Thông tin được lưu trong kho kiến thức học thuật." footer={<><Button variant="secondary" onClick={() => setKind(null)}>Hủy</Button><Button loading={save.isPending} onClick={() => { setError(null); save.mutate(); }}>Lưu</Button></>}>
        <form className="grid gap-4 sm:grid-cols-2" onSubmit={(event) => { event.preventDefault(); setError(null); save.mutate(); }}>
          {kind === 'subject' && <><FormField id="subject-code" label="Mã môn học" required><TextInput id="subject-code" value={form.code ?? ''} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField><FormField id="subject-name" label="Tên môn học" required><TextInput id="subject-name" value={form.name ?? ''} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField></>}
          {kind === 'domain' && <><FormField id="domain-subject" label="Môn học" required className="sm:col-span-2"><Select id="domain-subject" value={form.subjectId ?? ''} onChange={(event) => setForm({ ...form, subjectId: event.target.value })}><option value="">Chọn môn học…</option>{subjects.data?.map((subject) => <option key={subject.id} value={subject.id}>{subject.code} · {subject.name}</option>)}</Select></FormField><FormField id="domain-code" label="Mã miền" required><TextInput id="domain-code" value={form.code ?? ''} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField><FormField id="domain-name" label="Tên miền kiến thức" required><TextInput id="domain-name" value={form.name ?? ''} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField></>}
          {kind === 'topic' && <><FormField id="topic-domain" label="Miền kiến thức" required className="sm:col-span-2"><Select id="topic-domain" value={form.domainId ?? ''} onChange={(event) => setForm({ ...form, domainId: event.target.value })}><option value="">Chọn miền…</option>{domains.data?.map((domain) => <option key={domain.id} value={domain.id}>{domain.code} · {domain.name}</option>)}</Select></FormField><FormField id="topic-code" label="Mã chủ đề" required><TextInput id="topic-code" value={form.code ?? ''} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField><FormField id="topic-name" label="Tên chủ đề" required><TextInput id="topic-name" value={form.name ?? ''} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField></>}
          {kind === 'skill' && <><FormField id="skill-topic" label="Chủ đề" required className="sm:col-span-2"><Select id="skill-topic" value={form.topicId ?? ''} onChange={(event) => setForm({ ...form, topicId: event.target.value })}><option value="">Chọn chủ đề…</option>{topics.data?.map((topic) => <option key={topic.id} value={topic.id}>{topic.code} · {topic.name}</option>)}</Select></FormField><FormField id="skill-code" label="Mã kỹ năng" required><TextInput id="skill-code" value={form.code ?? ''} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField><FormField id="skill-name" label="Tên kỹ năng" required><TextInput id="skill-name" value={form.name ?? ''} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField><FormField id="skill-grade" label="Khối lớp" required><TextInput id="skill-grade" type="number" min="1" max="12" value={form.gradeLevel ?? '9'} onChange={(event) => setForm({ ...form, gradeLevel: event.target.value })} /></FormField><FormField id="skill-difficulty" label="Độ khó (1–5)" required><TextInput id="skill-difficulty" type="number" min="1" max="5" value={form.difficultyTier ?? '1'} onChange={(event) => setForm({ ...form, difficultyTier: event.target.value })} /></FormField><FormField id="skill-objective" label="Mục tiêu học tập" className="sm:col-span-2"><TextInput id="skill-objective" value={form.learningObjective ?? ''} onChange={(event) => setForm({ ...form, learningObjective: event.target.value })} /></FormField></>}
          {kind === 'prerequisite' && <><FormField id="prerequisite-skill" label="Kỹ năng cần học" required className="sm:col-span-2"><Select id="prerequisite-skill" value={form.skillId ?? ''} onChange={(event) => setForm({ ...form, skillId: event.target.value })}><option value="">Chọn kỹ năng…</option>{skills.data?.map((skill) => <option key={skill.id} value={skill.id}>{skill.code} · {skill.name}</option>)}</Select></FormField><FormField id="prerequisite-base" label="Kỹ năng tiên quyết" required className="sm:col-span-2"><Select id="prerequisite-base" value={form.prerequisiteSkillId ?? ''} onChange={(event) => setForm({ ...form, prerequisiteSkillId: event.target.value })}><option value="">Chọn kỹ năng nền…</option>{skills.data?.filter((skill) => skill.id !== form.skillId).map((skill) => <option key={skill.id} value={skill.id}>{skill.code} · {skill.name}</option>)}</Select></FormField><FormField id="prerequisite-threshold" label="Ngưỡng thành thạo (%)" required hint="Máy chủ chấp nhận giá trị 0–100 và tự kiểm tra chu trình tiên quyết."><TextInput id="prerequisite-threshold" type="number" min="0" max="100" step="1" value={form.minMasteryThreshold ?? '70'} onChange={(event) => setForm({ ...form, minMasteryThreshold: event.target.value })} /></FormField></>}
          {error && <p role="alert" className="sm:col-span-2 text-sm text-red-700">{error}</p>}
        </form>
      </Modal>
    </>
  );
};

const SkillRow: React.FC<{ skill: Skill; topics: KnowledgeTopic[]; domains: KnowledgeDomain[]; subjects: Subject[] }> = ({ skill, topics, domains, subjects }) => {
  const topic = topics.find((item) => item.id === skill.topicId);
  const domain = domains.find((item) => item.id === topic?.domainId);
  const subject = subjects.find((item) => item.id === domain?.subjectId);
  return <tr><Td><span className="font-mono text-xs font-semibold">{skill.code}</span></Td><Td><span className="font-medium text-slate-900">{skill.name}</span>{!skill.isActive && <span className="ml-2 text-xs text-slate-500">(đã tạm dừng)</span>}</Td><Td><span>{subject?.code ?? '—'}</span><span className="mt-0.5 block text-xs text-slate-500">{domain?.name ?? 'Miền chưa xác định'} / {topic?.name ?? 'Chủ đề chưa xác định'}</span></Td><Td>{skill.gradeLevel}</Td><Td>{skill.difficultyTier}/5</Td><Td className="max-w-sm whitespace-normal">{skill.learningObjective || '—'}</Td></tr>;
};

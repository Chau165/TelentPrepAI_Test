import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, SectionCard, Select } from '../../components/ui/primitives';
import { studentRequest } from '../../lib/interactiveApi';
import { toUserMessage } from '../../lib/format';
import { scoring, type Program } from './workflow';

export function ProgramView({ program, preview = false }: { program: Program; preview?: boolean }) {
  const [version, select] = useState('');
  const lessons = useQuery({
    queryKey: ['student', 'program', program.id, version],
    queryFn: () => studentRequest<{ title: string; body: string }[]>(`/api/student/programs?offeringId=${program.id}&curriculumId=${version}`),
    enabled: !preview && !!version
  });
  return <SectionCard title={`${program.school} · ${program.year} · ${program.name}`} description={program.reference}>
    {program.papers.map(p => <div className="border-t py-3" key={p.id}>
      <strong>{p.name}</strong> · {scoring(p)} · {p.durationMinutes ?? '—'} phút · {p.maxScore} điểm
      <p>{p.curriculum ? `${p.curriculum} · v${p.version}` : 'Thiếu học liệu'} {preview && (p.ready ? '· Đã duyệt và xuất bản' : '· Chưa sẵn sàng')}</p>
      {!preview && p.curriculumId && <Button variant="secondary" onClick={() => select(p.curriculumId!)}>Mở học liệu {p.name}</Button>}
      {version && version === p.curriculumId && <>
        {lessons.isLoading && <p>Đang mở bài học…</p>}
        {lessons.error && <p role="alert">{toUserMessage(lessons.error)}</p>}
        {lessons.data?.map((l, i) => <details className="my-3" key={i}><summary className="cursor-pointer text-blue-700">{l.title}</summary>
          <p className="whitespace-pre-wrap break-words">{l.body}</p></details>)}
      </>}
    </div>)}
  </SectionCard>;
}

export function StudentPrograms() {
  const cache = useQueryClient();
  const list = useQuery({ queryKey: ['student', 'programs'], queryFn: () => studentRequest<Program[]>('/api/student/programs') });
  const [id, select] = useState<string>();
  const program = list.data?.find(p => id == null ? p.selected : p.id === id);
  const save = useMutation({
    mutationFn: (offering: string) => studentRequest(`/api/student/programs/${offering}/select`, { method: 'POST' }),
    onSuccess: async () => {
      cache.removeQueries({ queryKey: ['student', 'program'] });
      await cache.invalidateQueries({ queryKey: ['student'] });
    }
  });
  return <SectionCard title="Chương trình tuyển sinh" className="mb-5">
    {list.isPending ? 'Đang tải chương trình…' : list.error ? <p role="alert">{toUserMessage(list.error)}</p> :
      !list.data?.length ? 'Chưa có chương trình được công bố.' : <>
        <Select aria-label="Trường, năm và hướng tuyển sinh" value={program?.id ?? ''} disabled={save.isPending} onChange={e => select(e.target.value)}>
          <option value="">Chọn trường, năm và hướng tuyển sinh</option>
          {list.data.map(p => <option key={p.id} value={p.id}>{p.school} · {p.year} · {p.name}</option>)}
        </Select>
        {program && <ProgramView key={program.id} program={program} preview={!program.selected} />}
        {program && !program.selected && <Button loading={save.isPending} onClick={() => {
          if (window.confirm('Đặt hướng này làm mục tiêu học tập hiện tại? Các hoạt động sẽ được lọc theo hướng bạn chọn.')) save.mutate(program.id);
        }}>Chọn hướng này để học</Button>}
        {save.error && <p role="alert">{toUserMessage(save.error)}</p>}
      </>}
  </SectionCard>;
}

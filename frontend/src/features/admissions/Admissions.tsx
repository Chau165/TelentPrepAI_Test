import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { Button, ErrorState, LinkButton, LoadingState, PageHeader, SectionCard, Select } from '../../components/ui/primitives';
import { academicApi, request } from '../../lib/academicApi';
import { toUserMessage } from '../../lib/format';
import { CatalogAdd, Field, SetupWizard } from './SetupWizard';
import { ProgramView } from './ProgramView';
import { storageKey, targets, type Report, type Workspace } from './workflow';

const titles = { home: 'Tổng quan học thuật', setup: 'Thiết lập tuyển sinh', materials: 'Biên soạn học liệu',
  release: 'Duyệt và xuất bản', papers: 'Đề thi các năm', subjects: 'Danh mục môn học' };
const path = '/api/academic/admissions';
const status = (r: Report) => r.rule.status === 'PUBLISHED' ? 'Đã công bố' : r.blockers.length ? 'Bản nháp' : 'Sẵn sàng công bố';
const jobs: Record<string, string> = { QUEUED: 'Chờ xử lý', RUNNING: 'Đang tạo', FAILED: 'Tạo thất bại · mở hồ sơ để thử lại',
  BLOCKED: 'Cần xử lý lỗi', COMPLETED: 'Đã tạo', PARTIAL: 'Đã tạo một phần' };

export function Admissions({ mode }: { mode: keyof typeof titles }) {
  const [params, change] = useSearchParams();
  const query = useQuery({ queryKey: ['admissions'], queryFn: () => request<Workspace>(path), refetchOnMount: 'always',
    refetchInterval: q => mode === 'materials' && q.state.data?.progress.some(f => f.job === 'RUNNING' || f.job === 'QUEUED') ? 15000 : false });
  if (query.isPending) return <LoadingState label="Đang tải cấu hình tuyển sinh…" />;
  if (query.error) return <ErrorState message={toUserMessage(query.error)} onRetry={() => void query.refetch()} />;
  const data = query.data;
  const id = params.get('id');
  const selected = id ? data.reports.find(r => r.rule.id === id) : mode === 'setup' ? undefined : data.reports[0];
  if (mode === 'setup') return id && (!selected || selected.managed || selected.rule.status !== 'DRAFT')
    ? <LinkButton to="/academic">Cấu hình đã khóa · Về tổng quan</LinkButton>
    : <SetupWizard key={id || 'new'} data={data} existing={selected} />;
  if (mode === 'subjects' || mode === 'papers') return <Catalog data={data} subjects={mode === 'subjects'} />;
  const resume = !!window.localStorage?.getItem(storageKey(data.userId));
  return <div className="space-y-4 text-sm">
    <PageHeader title={titles[mode]} description="Thiết lập tuyển sinh → Chuẩn bị học liệu → Công bố cho học sinh"
      primaryAction={<LinkButton to="/academic/setup">{resume ? 'Tiếp tục bản nháp trên máy' : 'Thiết lập tuyển sinh'}</LinkButton>}
      secondaryActions={mode === 'materials' ? <LinkButton variant="secondary" to="/academic/materials/author">Mở hồ sơ độc lập</LinkButton> :
        <LinkButton variant="secondary" to="/academic/review">Hàng đợi kiểm duyệt</LinkButton>} />
    {!data.reports.length && <SectionCard title="Chưa có kỳ thi">Bắt đầu bằng tên kỳ thi và căn cứ tuyển sinh. Bạn có thể thêm môn và trường ngay trong quá trình thiết lập.</SectionCard>}
    {mode === 'home' ? data.reports.map(r => {
      const all = targets(r.programs);
      const pending = all.filter(t => !r.programs.some(d => d.papers.some(p => p.curriculumId === t.id && p.ready)));
      const exceptions = data.progress.filter(f => pending.some(t => t.id === f.curriculumId)).reduce((n, f) => n + f.exceptions, 0);
      return <SectionCard key={r.rule.id} title={`${r.rule.name} · ${r.rule.academicYear} · v${r.rule.versionNo}`} description={status(r)}>
        <p>{r.programs.length} lựa chọn trường và hướng · {!!r.unassigned?.length && `${r.unassigned.length} hướng chưa chọn trường · `}
          {all.length ? `${pending.length}/${all.length} học liệu chưa sẵn sàng` : 'Chưa có học liệu'} · {exceptions} ngoại lệ trong hồ sơ của bạn</p>
        {r.blockers[0] && <p className="mt-2 text-amber-800">{r.blockers[0]}</p>}
        <div className="mt-4 flex flex-wrap gap-2">
          {!r.managed && r.rule.status === 'DRAFT' && <LinkButton variant="secondary" to={`/academic/setup?id=${r.rule.id}`}>Tiếp tục thiết lập</LinkButton>}
          <LinkButton variant={pending.length ? 'primary' : 'secondary'} to={`/academic/materials?id=${r.rule.id}`}>Học liệu</LinkButton>
          <LinkButton variant={pending.length ? 'secondary' : 'primary'} to={`/academic/release?id=${r.rule.id}`}>Kiểm tra và công bố</LinkButton>
        </div>
      </SectionCard>;
    }) : !!data.reports.length && <>
      <label>Kỳ thi<Select value={selected?.rule.id || ''} onChange={e => change({ id: e.target.value })}>
        <option value="" disabled>Chọn kỳ thi</option>
        {data.reports.map(r => <option key={r.rule.id} value={r.rule.id}>{r.rule.name} · {r.rule.academicYear} · v{r.rule.versionNo} · {status(r)}</option>)}
      </Select></label>
      {params.has('saved') && selected && <p role="status" className="rounded-lg bg-blue-50 p-3 text-blue-900">Đã lưu cấu hình tuyển sinh. Hãy chuẩn bị từng học liệu dùng chung một lần.</p>}
      {selected && (mode === 'materials' ? <Materials key={selected.rule.id} data={data} report={selected} /> :
        <Release key={selected.rule.id} report={selected} />)}
    </>}
  </div>;
}

function Materials({ report, data }: { report: Report; data: Workspace }) {
  const navigate = useNavigate();
  useEffect(() => {
    const hash = window.location.hash.slice(1);
    if (hash.startsWith('paper-')) document.getElementById(hash)?.scrollIntoView({ block: 'center' });
  }, []);
  const [grade, setGrade] = useState('9');
  const all = targets(report.programs).map(t => ({ ...t, paper: t.directions[0].papers.find(p => (p.curriculumId ?? p.id) === t.id)! }));
  const open = useMutation({
    mutationFn: async (target: typeof all[number]) => {
      const d = target.directions[0];
      const p = target.paper;
      const component = data.components.find(x => x.id === p.id);
      const subject = data.subjects.find(x => x.id === component?.subjectId);
      const school = data.schools.find(x => x.id === d.schoolId);
      if (!school || !subject || !p.curriculumId) throw new Error('Kiểm tra lại trường, môn học và phiên bản học liệu.');
      return request<{ id: string }>('/api/academic/flow/', { method: 'POST', body: JSON.stringify({
        schoolId: d.schoolId, name: d.school, year: d.year, exam: d.name, trackId: d.trackId, reference: d.reference,
        address: school.address ?? '', province: school.provinceCode, ward: school.wardCode ?? '', level: school.levelCode,
        componentId: p.id, curriculumVersionId: p.curriculumId, subject: subject.name, grade: +grade
      }) });
    },
    onSuccess: ({ id }) => navigate(`/academic/materials/author?flowId=${id}&admission=${report.rule.id}`)
  });
  return <>
    <div className="flex flex-wrap items-end justify-between gap-3">
      <Field numeric label="Khối lớp biên soạn cho hồ sơ mới" value={grade} change={setGrade} />
      <LinkButton to={`/academic/release?id=${report.rule.id}`}>Kiểm tra xuất bản →</LinkButton>
    </div>
    <p>{all.length} học liệu riêng biệt. Duyệt đủ các bài bắt buộc của cùng trường và hướng trước khi xuất bản nhóm học liệu. Ưu tiên nhóm có bài dùng chung.</p>
    {!all.length && <LinkButton to={`/academic/setup?id=${report.rule.id}`}>Bổ sung trường và bài thi</LinkButton>}
    {open.error && <p role="alert">{toUserMessage(open.error)}</p>}
    {[true, false].map(common => {
      const rows = all.filter(t => (t.paper.examType === 'COMMON') === common);
      return !!rows.length && <section key={String(common)} className="space-y-3">
        <h2 className="text-lg font-bold">{common ? 'Bài thi chung' : 'Bài thi chuyên và riêng'} · {rows.length}</h2>
        {rows.map(target => {
          const p = target.paper;
          const flow = data.progress.find(x => x.curriculumId === target.id);
          const version = data.curricula.find(v => v.id === p.curriculumId);
          return <SectionCard key={target.id} id={`paper-${target.id}`} title={p.name}
            description={target.directions.map(d => `${d.school} · ${d.name}`).join(' / ')}
            actions={p.ready ? <strong className="text-green-800">Đã xuất bản · dùng lại</strong> :
              !version ? <LinkButton to={`/academic/setup?id=${report.rule.id}`}>Gắn học liệu</LinkButton> :
              flow?.id ? <LinkButton to={`/academic/materials/author?flowId=${flow.id}&admission=${report.rule.id}`}>
                {flow.approvedAt ? 'Hoàn tất xuất bản học liệu' : flow.revision ? 'Rà soát' : 'Tiếp tục'}</LinkButton> :
              flow ? 'Quản lý khác đang biên soạn' : version.status === 'DRAFT' ?
                <Button disabled={open.isPending || !(+grade >= 1 && +grade <= 12 && Number.isInteger(+grade))} onClick={() => open.mutate(target)}>Biên soạn</Button> :
                'Cần kiểm tra nội dung đã duyệt'}>
            <p>{p.curriculum ? `${p.curriculum} · v${p.version}` : 'Chưa có phiên bản'} · {p.ready ? 'Đã duyệt' :
              `${flow?.sources ?? 0} nguồn · ${flow?.approvedAt ? 'Đã duyệt' : flow?.revision ? `Bản ${flow.revision}` : 'Bản nháp'} · ${flow?.exceptions ?? 0} ngoại lệ`}</p>
            {flow?.job && <p>{jobs[flow.job] ?? 'Mở hồ sơ để xem tiến độ'}</p>}
          </SectionCard>;
        })}
      </section>;
    })}
  </>;
}

function Release({ report: r }: { report: Report }) {
  const [evidence, setEvidence] = useState('');
  const [note, setNote] = useState('');
  const cache = useQueryClient();
  const action = useMutation({
    mutationFn: async (publish: boolean) => publish ? academicApi.publishRuleSet(r.rule.id) :
      request(`${path}/${r.rule.id}/source`, { method: 'POST', body: JSON.stringify({ sourceType: /^https?:\/\//i.test(evidence) ?
        'OFFICIAL_URL' : 'OFFICIAL_DOCUMENT', evidence, note, decision: 'VERIFIED' }) }),
    onSuccess: () => cache.invalidateQueries({ queryKey: ['admissions'] })
  });
  return <>
    <SectionCard title={status(r)} description="Công bố đồng thời tất cả trường và hướng trong quy chế. Học liệu đã xuất bản riêng vẫn cần bước xác nhận này.">
      <p>Căn cứ: {r.rule.sourceReference ?? 'Chưa có căn cứ'}</p>
      {[...new Set(r.blockers)].map(x => <p className="my-2 text-amber-800" key={x}>{x}</p>)}
      {r.rule.status === 'DRAFT' && <>
        <details className="my-3 space-y-3"><summary className="cursor-pointer text-blue-700">Xác minh căn cứ quy chế cho tất cả trường</summary>
          <Field label="Đường dẫn hoặc thông tin văn bản chính thức" value={evidence} change={setEvidence} />
          <Field label="Ghi chú đối chiếu phạm vi và năm áp dụng" value={note} change={setNote} />
          <Button disabled={!note.trim() || !evidence.trim() || action.isPending} onClick={() => action.mutate(false)}>Tôi đã đối chiếu và xác minh</Button>
        </details>
        <div className="flex flex-wrap gap-2">
          {!r.managed && <LinkButton variant="secondary" to={`/academic/setup?id=${r.rule.id}`}>Kiểm tra cấu hình</LinkButton>}
          <LinkButton variant="secondary" to={`/academic/materials?id=${r.rule.id}`}>Xử lý học liệu</LinkButton>
          <Button disabled={!!r.blockers.length || action.isPending} onClick={() => {
            if (window.confirm(`Công bố ${r.rule.name} cho học sinh tại tất cả trường đã chọn?`)) action.mutate(true);
          }}>Công bố cho học sinh</Button>
        </div>
      </>}
      {action.error && <p role="alert">{toUserMessage(action.error)}</p>}
      {action.isSuccess && <p role="status">{action.variables ? 'Đã công bố chương trình.' : 'Đã lưu quyết định xác minh.'}</p>}
    </SectionCard>
    <h2 className="text-lg font-bold">Xem trước dành cho học sinh</h2>
    {r.programs.map(p => <div key={p.id}>
      <ProgramView program={p} preview />
      {p.papers.filter(x => !x.ready).map(x => <LinkButton key={x.id} variant="ghost" to={x.curriculumId ?
        `/academic/materials?id=${r.rule.id}#paper-${x.curriculumId}` : `/academic/setup?id=${r.rule.id}`}>Xử lý {x.name} →</LinkButton>)}
    </div>)}
  </>;
}

function Catalog({ data, subjects }: { data: Workspace; subjects: boolean }) {
  const [search, filter] = useState('');
  const [id, select] = useState('');
  const papers = useQuery({ queryKey: ['historical', id], queryFn: () => academicApi.listHistoricalPapers(id), enabled: !!id });
  return <SectionCard title={subjects ? titles.subjects : titles.papers}>
    <Field label={subjects ? 'Tìm môn học' : 'Tìm bài thi'} value={search} change={filter} />
    {subjects && <CatalogAdd />}
    {(subjects ? data.subjects : data.components).filter(x => x.name.toLowerCase().includes(search.toLowerCase())).map(x =>
      <div className="border-b py-2" key={x.id}>{subjects ? `${x.name} · ${x.code}` :
        <Button variant="ghost" onClick={() => select(x.id)}>{x.name} · {x.code}</Button>}
        {id === x.id && (papers.isPending ? 'Đang tải…' : papers.error ? toUserMessage(papers.error) : !papers.data?.length ? 'Chưa có đề.' :
          papers.data.map(p => <p key={p.id}>{p.examYear} · {p.paperCode} · {p.sourceCitation}</p>))}</div>)}
  </SectionCard>;
}

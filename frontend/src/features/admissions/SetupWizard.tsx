import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { Button, PageHeader, SectionCard, Select, TextInput } from '../../components/ui/primitives';
import { academicApi, request } from '../../lib/academicApi';
import { toUserMessage } from '../../lib/format';
import { draftFor, issues, score, scoring, storageKey, type Draft, type Paper, type Report, type Workspace } from './workflow';

const labels = ['Thông tin kỳ thi', 'Môn thi chung', 'Trường và lớp chuyên', 'Kiểm tra và xác nhận'];
const grid = 'grid gap-4 sm:grid-cols-2 lg:grid-cols-3';
const code = (prefix: string, id = crypto.randomUUID()) => `${prefix}-${id.replace(/-/g, '')}`;

export function Field({ label, value, change, numeric, disabled, date }: {
  label: string; value?: string | number | null; change: (value: string) => void; numeric?: boolean; disabled?: boolean; date?: boolean
}) {
  return <label className="block min-w-0 text-sm font-medium">{label}
    <TextInput className="mt-1"
      disabled={disabled} type={numeric ? 'number' : date ? 'date' : 'text'} step={numeric ? 'any' : undefined}
      value={value ?? ''} onChange={e => change(e.target.value)} />
  </label>;
}

export function CatalogAdd({ province, onAdded }: { province?: string; onAdded?: (id: string) => void }) {
  const [name, setName] = useState('');
  const [address, setAddress] = useState('');
  const cache = useQueryClient();
  const create = useMutation({
    mutationFn: async () => province !== undefined
      ? academicApi.createSchool({ code: code('TR'), name: name.trim(), address: address.trim(), provinceCode: province, schoolType: 'UNKNOWN' })
      : academicApi.createSubject({ code: code('M'), name: name.trim() }),
    onSuccess: async row => {
      await cache.invalidateQueries({ queryKey: ['admissions'] });
      onAdded?.(row.id);
      setName(''); setAddress('');
    }
  });
  return <details className="my-3 rounded-lg bg-slate-50 p-3">
    <summary className="cursor-pointer text-blue-700">+ Thêm {province !== undefined ? `trường tại tỉnh/thành ${province}` : 'môn học'} vào danh mục</summary>
    <div className={`${grid} mt-3 items-end`}>
      <Field label={province !== undefined ? 'Tên trường' : 'Tên môn học'} value={name} change={setName} />
      {province !== undefined && <Field label="Địa chỉ" value={address} change={setAddress} />}
      <Button loading={create.isPending} disabled={!name.trim() || (province !== undefined && !address.trim())} onClick={() => create.mutate()}>Lưu vào danh mục</Button>
    </div>
    {create.error && <p role="alert">{toUserMessage(create.error)}</p>}
    {create.isSuccess && <p role="status">Đã thêm {create.data.name}.</p>}
  </details>;
}

function PaperForm({ paper: p, data, update, remove }: {
  paper: Paper; data: Workspace; update: (patch: Partial<Paper>) => void; remove: () => void
}) {
  const fixed = data.components.some(c => c.id === p.id);
  const [search, setSearch] = useState('');
  return <div className="my-4 space-y-3 rounded-xl border border-slate-200 p-4">
    <fieldset disabled={fixed} className={grid}>
      {!fixed && <Field label="Tìm môn học" value={search} change={setSearch} />}
      <label>Môn học<Select value={p.subjectId} onChange={e => update({ subjectId: e.target.value })}>
        <option value="">Chọn môn</option>
        {data.subjects.filter(s => s.id === p.subjectId || s.name.toLowerCase().includes(search.toLowerCase())).map(s =>
          <option key={s.id} value={s.id}>{s.name}</option>)}
      </Select></label>
      <Field label="Tên bài thi" value={p.name} change={name => update({ name })} />
      <Field label="Đơn vị ra đề" value={p.authorityName} change={authorityName => update({ authorityName })} />
      <label>Phạm vi ra đề<Select value={p.authorityScope} onChange={e => update({ authorityScope: e.target.value })}>
        <option value="PROVINCE">Tỉnh/thành</option><option value="SCHOOL">Trường</option>
        <option value="NATIONAL">Toàn quốc</option><option value="OTHER">Khác</option>
      </Select></label>
      <Field label="Phiên bản đề" value={p.examVersion} change={examVersion => update({ examVersion })} />
      <Field numeric label="Thời gian (phút)" value={p.durationMinutes} change={v => update({ durationMinutes: +v })} />
      <Field numeric label="Điểm tối đa" value={p.maxScore || ''} change={v => update({ maxScore: +v })} />
      <Field numeric label="Số câu (nếu có)" value={p.questionCount} change={v => update({ questionCount: v ? +v : null })} />
    </fieldset>
    <div className={`${grid} items-end`}>
      <Field numeric label="Hệ số" value={p.weight || ''} change={v => update({ weight: +v })} />
      <label><input type="checkbox" checked={!!p.isRequired} onChange={e => update({ isRequired: e.target.checked })} /> Bắt buộc</label>
      <Button variant="ghost" onClick={remove}>Bỏ bài thi khỏi mọi hướng</Button>
    </div>
    {fixed && <small>Thông tin đề dùng chung được giữ nguyên. Hệ số và yêu cầu áp dụng theo từng hướng.</small>}
  </div>;
}

export function SetupWizard({ data, existing }: { data: Workspace; existing?: Report }) {
  const key = storageKey(data.userId, existing?.rule.id);
  const navigate = useNavigate();
  const cache = useQueryClient();
  const [saved, setSaved] = useState(() => window.localStorage?.getItem(key));
  const [draft, set] = useState<Draft>(() => saved ? JSON.parse(saved).draft : draftFor(data, existing));
  const [step, go] = useState<number>(() => saved ? JSON.parse(saved).step : 0);
  const [search, setSearch] = useState('');
  const [school, choose] = useState('');
  const [showErrors, show] = useState(false);
  const { rule, papers, directions } = draft;
  const errors = issues(draft, data);
  const current = JSON.stringify({ draft, step });
  const update = (patch: Partial<Draft>) => set({ ...draft, ...patch });
  const edit = (patch: Partial<Draft['rule']>) => update({ rule: { ...rule, ...patch } });
  const move = (index: number) => { show(false); go(index); window.scrollTo(0, 0); };
  const confirm = useMutation({
    mutationFn: () => request<{ id: string }>('/api/academic/admissions', { method: 'POST',
      body: JSON.stringify({ ...draft, papers: papers.map(paper => ({ id: paper.id, paper, curriculumId: paper.curriculumId })) }) }),
    onSuccess: async result => {
      window.localStorage?.removeItem(key);
      await cache.invalidateQueries({ queryKey: ['admissions'] });
      navigate(`/academic/materials?id=${result.id}&saved=1`);
    }
  });
  function addPaper(index?: number, source?: Paper) {
    const id = crypto.randomUUID();
    const versions = data.curricula.filter(x => x.examComponentId === source?.id);
    const paper: Paper = { id, code: code('BT', id), name: '', subjectId: '', examType: index == null ? 'COMMON' : 'SPECIALIZED',
      authorityName: draft.authority, authorityScope: rule.scopeType, examVersion: String(rule.academicYear),
      maxScore: 0, durationMinutes: null, questionCount: null, isActive: true, isRequired: true, weight: 0,
      ...source, curriculumId: (versions.find(x => x.isPrimary) ?? (versions.length === 1 ? versions[0] : undefined))?.id };
    update({ papers: [...papers, paper], directions: directions.map((d, i) => index == null || index === i
      ? { ...d, papers: [...d.papers, score(paper)] } : d) });
  }
  function paperEditor(p: Paper) {
    return <PaperForm key={p.id} paper={p} data={data} update={patch => {
      const next = { ...p, ...patch };
      update({ papers: papers.map(x => x === p ? next : x), directions: directions.map(d => ({
        ...d, papers: d.papers.map(s => s.id === p.id ? { ...s,
          weight: s.weight === p.weight ? next.weight! : s.weight,
          isRequired: s.isRequired === p.isRequired ? next.isRequired! : s.isRequired } : s)
      })) });
    }} remove={() => update({ papers: papers.filter(x => x !== p), directions: directions.map(d =>
      ({ ...d, papers: d.papers.filter(s => s.id !== p.id) })) })} />;
  }
  function addControls(index?: number) {
    const common = index == null;
    return <div className="flex flex-wrap items-center gap-3">
      <Button variant="secondary" onClick={() => addPaper(index)}>+ Bài thi {common ? 'chung' : 'chuyên'}</Button>
      <div className="min-w-0 flex-1"><Select aria-label="Dùng bài thi có sẵn" value="" onChange={e => addPaper(index, data.components.find(c => c.id === e.target.value))}>
        <option value="" disabled>Dùng bài thi có sẵn…</option>
        {data.components.filter(c => (c.examType === 'COMMON') === common && !papers.some(p => p.id === c.id)).map(c =>
          <option key={c.id} value={c.id}>{c.name} · {c.authorityName} · {c.examVersion} · {c.code}</option>)}
      </Select></div>
    </div>;
  }
  return <>
    <PageHeader title="Thiết lập tuyển sinh" description="Lưu nháp trên trình duyệt này để tiếp tục sau. Khi xác nhận, cấu hình được lưu vào hệ thống và chưa hiển thị cho học sinh." />
    <nav aria-label="Tiến độ thiết lập" className="mb-5 grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
      {labels.map((s, i) => <Button key={s} aria-current={step === i ? 'step' : undefined} variant={step === i ? 'primary' : 'secondary'}
        disabled={i > step} onClick={() => move(i)}>{i + 1}. {s}</Button>)}
    </nav>
    <SectionCard className="space-y-4 text-sm" title={`${step + 1}/4 · ${labels[step]}`}>
      {step === 0 && <>
        <label>Cấu hình<Select value={existing?.rule.id ?? ''} onChange={e => navigate(`/academic/setup?id=${e.target.value}`)}>
          <option value="">Kỳ thi mới</option>
          {data.reports.filter(x => !x.managed && x.rule.status === 'DRAFT').map(x =>
            <option key={x.rule.id} value={x.rule.id}>{x.rule.name} · {x.rule.academicYear}</option>)}
        </Select></label>
        <div className={grid}>
          <Field label="Tên kỳ thi" value={rule.name} change={name => edit({ name })} />
          <Field numeric label="Năm tuyển sinh" value={rule.academicYear || ''} change={v => edit({ academicYear: +v })} />
          <label>Phạm vi quy chế<Select value={rule.scopeType} onChange={e => edit({ scopeType: e.target.value, targetSchoolName: null })}>
            <option value="">Chọn phạm vi</option><option value="PROVINCE">Tỉnh/thành</option><option value="SCHOOL">Một trường</option>
          </Select></label>
          <Field label="Mã tỉnh/thành theo danh mục trường" value={rule.provinceCode} change={provinceCode => edit({ provinceCode })} />
          {rule.scopeType === 'SCHOOL' && <Field label="Tên trường áp dụng" value={rule.targetSchoolName} change={targetSchoolName => edit({ targetSchoolName })} />}
          <Field label="Đơn vị ra đề (có thể đổi theo bài)" value={draft.authority} change={authority => update({ authority })} />
          <Field label="Căn cứ quy chế hoặc đường dẫn (không bắt buộc)" value={rule.sourceReference} change={sourceReference => edit({ sourceReference })} />
        </div>
        <p>Căn cứ sẽ được rà soát riêng trước khi công bố. Mã tỉnh hiện có: {[...new Set(data.schools.map(s => s.provinceCode).filter(Boolean))].join(', ') || 'chưa có trường'}.</p>
        <details><summary className="cursor-pointer text-blue-700">Thời hạn, mức độ sẵn sàng và thí điểm</summary>
          <div className={grid}>
            <Field date label="Hiệu lực từ" value={rule.effectiveFrom} change={v => edit({ effectiveFrom: v || null })} />
            <Field date label="Đến ngày" value={rule.effectiveTo} change={v => edit({ effectiveTo: v || null })} />
            <Field label="Các mức độ sẵn sàng (JSON nếu có)" value={rule.readinessLevelsJson} change={v => edit({ readinessLevelsJson: v || null })} />
            <label><input type="checkbox" checked={!!rule.isPilot} onChange={e => edit({ isPilot: e.target.checked })} /> Áp dụng thí điểm</label>
          </div>
        </details>
      </>}
      {(step === 1 || step === 2) && <CatalogAdd />}
      {step === 1 && <>
        <p>Có thể tiếp tục mà không thêm bài chung. Kiểm tra phạm vi, phiên bản theo năm và lựa chọn bắt buộc trước khi xác nhận.</p>
        {papers.filter(p => p.examType === 'COMMON').map(paperEditor)}
        {addControls()}
      </>}
      {step === 2 && <>
        <CatalogAdd province={rule.provinceCode ?? ''} onAdded={choose} />
        <div className={`${grid} items-end`}>
          <Field label="Tìm trường" value={search} change={setSearch} />
          <label>Trường<Select value={school} onChange={e => choose(e.target.value)}>
            <option value="">Chọn trường</option>
            {data.schools.filter(s => s.id === school || s.name.toLowerCase().includes(search.toLowerCase())).map(s =>
              <option key={s.id} value={s.id}>{s.name} · {s.provinceCode}</option>)}
          </Select></label>
          <Button disabled={!school} onClick={() => update({ directions: [...directions, { schoolId: school, name: '',
            papers: papers.filter(p => p.examType === 'COMMON').map(score) }] })}>+ Thêm hướng tuyển sinh</Button>
        </div>
        {directions.map((d, index) => {
          const change = (patch: Partial<typeof d>) => update({ directions: directions.map(x => x === d ? { ...x, ...patch } : x) });
          return <SectionCard key={index} title={data.schools.find(s => s.id === d.schoolId)?.name}
            actions={!d.trackId && <Button variant="ghost" onClick={() => {
              const remaining = directions.filter(x => x !== d);
              update({ directions: remaining, papers: papers.filter(p => p.examType === 'COMMON' || remaining.some(x => x.papers.some(s => s.id === p.id))) });
            }}>Bỏ hướng</Button>}>
            {existing?.unassigned?.some(x => x.trackId === d.trackId) && <label>Chọn trường cho {d.name}
              <Select value={d.schoolId} onChange={e => change({ schoolId: e.target.value })}>
                <option value="00000000-0000-0000-0000-000000000000">Chọn trường</option>
                {data.schools.map(s => <option key={s.id} value={s.id}>{s.name} · {s.provinceCode}</option>)}
              </Select></label>}
            <Field label="Tên lớp chuyên hoặc hướng không chuyên" value={d.name} change={name => change({ name })} />
            <p className="my-3">Chọn bài áp dụng. Giữ cùng tên hướng giữa các trường khi các bài thi và cách tính điểm giống nhau.</p>
            {papers.map(p => {
              const link = d.papers.find(s => s.id === p.id);
              const modify = (patch: Partial<typeof link>) => change({ papers: d.papers.map(s => s === link ? { ...s, ...patch } : s) });
              return <div key={p.id} className={`${grid} my-3 items-center border-b pb-3`}>
                <label><input type="checkbox" checked={!!link} onChange={e => change({ papers: e.target.checked ? [...d.papers, score(p)] : d.papers.filter(s => s !== link) })} /> {p.name} · {p.authorityName} · {p.examVersion}</label>
                {link && <><Field numeric label="Hệ số của hướng" value={link.weight || ''} change={v => modify({ weight: +v })} />
                  <label><input type="checkbox" checked={link.isRequired} onChange={e => modify({ isRequired: e.target.checked })} /> Bắt buộc</label></>}
              </div>;
            })}
            {papers.filter(p => p.examType !== 'COMMON' && directions.find(x => x.papers.some(s => s.id === p.id)) === d).map(paperEditor)}
            {addControls(index)}
          </SectionCard>;
        })}
        {papers.filter(p => p.examType !== 'COMMON' && !directions.some(d => d.papers.some(s => s.id === p.id))).map(paperEditor)}
      </>}
      {step === 3 && <>
        <h3 className="font-bold">{rule.name} · {rule.academicYear} · {rule.targetSchoolName || `Tỉnh/thành ${rule.provinceCode}`} · {rule.sourceReference}</h3>
        <p>{rule.effectiveFrom || 'Chưa ghi ngày bắt đầu'} – {rule.effectiveTo || 'Chưa ghi ngày kết thúc'} {rule.isPilot && '· Thí điểm'}</p>
        {directions.map((d, i) => <SectionCard key={i} title={`${data.schools.find(s => s.id === d.schoolId)?.name} · ${d.name}`}>
          {d.papers.map(s => {
            const p = papers.find(x => x.id === s.id)!;
            return <p className="py-1" key={s.id}>{p.name} ({p.examType === 'COMMON' ? 'chung' : 'riêng'}) · {p.authorityName} · {p.examVersion} · {p.durationMinutes} phút · {p.maxScore} điểm · {scoring(s)}</p>;
          })}
        </SectionCard>)}
        <h3 className="font-bold">Học liệu cần chuẩn bị</h3>
        {papers.map(p => {
          const versions = data.curricula.filter(x => x.examComponentId === p.id);
          return <div key={p.id}>{p.name} · {p.authorityName} · {p.examVersion}: {versions.length ?
            <Select aria-label={`Học liệu ${p.name}`} value={p.curriculumId ?? ''} disabled={versions.some(x => x.isPrimary)}
              onChange={e => update({ papers: papers.map(x => x === p ? { ...p, curriculumId: e.target.value } : x) })}>
              <option value="">Chọn phiên bản</option>
              {versions.map(v => <option key={v.id} value={v.id}>{v.name} · v{v.versionNo} · {v.status === 'PUBLISHED' ? 'Đã xuất bản, cần kiểm tra điều kiện dùng lại' : 'Tiếp tục bản nháp'}</option>)}
            </Select> : 'Sẽ tạo bản nháp mới'}</div>;
        })}
      </>}
      {(showErrors || step === 3) && errors.filter(x => x.step === step || step === 3).map((x, i) =>
        <button key={i} className="block text-left text-red-700 underline" onClick={() => move(x.step)}>Bước {x.step + 1}: {x.message}</button>)}
      {confirm.error && <p role="alert" className="text-red-700">{toUserMessage(confirm.error)}</p>}
      <div className="flex flex-wrap items-center gap-3 border-t pt-4">
        <Button variant="secondary" disabled={!step || confirm.isPending} onClick={() => move(step - 1)}>Quay lại</Button>
        <Button variant="secondary" onClick={() => { window.localStorage.setItem(key, current); setSaved(current); }}>Lưu nháp</Button>
        <span role="status">{saved === current ? 'Đã lưu trên máy này' : 'Chưa lưu thay đổi'}</span>
        {saved && <Button variant="ghost" onClick={() => {
          if (window.confirm('Bỏ nháp trên máy và tải lại dữ liệu hệ thống?')) {
            window.localStorage.removeItem(key); setSaved(null); set(draftFor(data, existing)); move(0);
          }
        }}>Bỏ nháp trên máy</Button>}
        {step < 3 ? <Button onClick={() => errors.some(x => x.step === step) ? show(true) : move(step + 1)}>Tiếp tục</Button> :
          <Button loading={confirm.isPending} disabled={!!errors.length} onClick={() => confirm.mutate()}>Xác nhận quy chế, hệ số và tạo học liệu</Button>}
      </div>
    </SectionCard>
  </>;
}

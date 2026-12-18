import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { academicApi, request } from '../../lib/academicApi';
import { toUserMessage } from '../../lib/format';
import { Button } from '../../components/ui/primitives';
import { MathPreview } from '../../components/ui/StructuredValue';
import { Setup } from './Setup';
import './blueprint.css';

const steps = ['Cấu hình', 'Tài liệu', 'Bản thiết kế AI', 'Rà soát bài học', 'Duyệt và xuất bản'];
const fields = {
  domain: 'Mạch kiến thức',
  topic: 'Chủ đề',
  skill: 'Kỹ năng',
  objective: 'Mục tiêu',
  chapter: 'Chương',
  title: 'Tên bài',
  body: 'Nội dung bài học'
};
type Field = keyof typeof fields;
type Lesson = Record<Field, string> & {
  id: string;
  locked: boolean;
  requires: string[];
  sourceId: string;
  file: string;
  page: string;
  citation: string;
};
type Summary = {
  id: string;
  school: string;
  exam: string;
  revision: number;
  approvedAt: string | null;
  publishedAt: string | null;
};
type Flow = Summary & {
  subject: string;
  grade: number;
  academicYear: number;
  sourceReference: string;
  history: { note: string; lessons: Lesson[] }[];
};
const base = '/api/academic/flow/';
const post = (path: string, body: object) =>
  request<{ id: string }>(base + path, { method: 'POST', body: JSON.stringify(body) });
const states: Record<string, string> = {
  INDEXED: 'Sẵn sàng',
  INDEXING: 'Đang lập chỉ mục',
  STAGED: 'Đã tải lên',
  INDEX_FAILED: 'Lập chỉ mục thất bại',
  BLOCKED: 'Dịch vụ bị chặn',
  FAILED: 'Lỗi'
};
const status = (s: Summary) =>
  s.publishedAt ? 'Đã xuất bản' : s.approvedAt ? 'Đã duyệt' : s.revision ? 'Chờ duyệt' : 'Nháp';

export function BlueprintPage() {
  const cache = useQueryClient();
  const [id, setId] = useState('');
  const [step, setStep] = useState(0);
  function go(n: number) {
    setStep(n);
    document.querySelector('.bp')?.scrollIntoView?.({ block: 'start' });
  }
  const [busy, setBusy] = useState('');
  const [error, fail] = useState('');
  const [edits, edit] = useState<Lesson[]>();
  const [feedback, say] = useState('');
  const [selected, pick] = useState(0);
  const [compare, setCompare] = useState(-1);
  const [score, setScore] = useState(10);
  const list = useQuery({ queryKey: ['flow-list'], queryFn: () => request<Summary[]>(base) });
  const detail = useQuery({
    queryKey: ['flow', id],
    enabled: !!id,
    queryFn: () => request<Flow>(base + id),
    refetchOnWindowFocus: false
  });
  const sources = useQuery({
    queryKey: ['flow-sources', id],
    enabled: !!id && step === 1,
    queryFn: () => request<Awaited<ReturnType<typeof academicApi.listSources>>>(base + id + '/sources'),
    refetchInterval: (q) => (q.state.data?.some((m) => m.status === 'INDEXING') ? 4000 : false)
  });
  const flow = detail.data;
  const rows = edits ?? flow?.history[flow.revision - 1]?.lessons ?? [];
  const row = rows[selected];
  const old = flow?.history[compare < 0 ? flow.revision - 2 : compare]?.lessons.find((l) => l.id === row?.id);
  const approved = !!flow?.approvedAt;
  const max = flow?.revision ? 4 : id ? 1 : 0;
  function open(key: string, n: number) {
    setId(key);
    go(n);
    edit(undefined);
    pick(0);
    say('');
    fail('');
    setCompare(-1);
  }
  async function run(label: string, fn: () => Promise<void>) {
    setBusy(label);
    fail('');
    document.querySelector('.bp')?.scrollIntoView?.({ block: 'start' });
    try {
      await fn();
    } catch (e) {
      fail(toUserMessage(e));
    } finally {
      setBusy('');
    }
  }
  function mutate(action: string, body: object, n: number, label: string) {
    return run(label, async () => {
      const result = await post(action, { ...body, revision: flow?.revision });
      await Promise.all([
        cache.invalidateQueries({ queryKey: ['flow', result.id] }),
        cache.invalidateQueries({ queryKey: ['flow-list'] })
      ]);
      setId(result.id);
      go(n);
      edit(undefined);
      say('');
      setCompare(-1);
      if (!action) pick(0);
      if (action.endsWith('/approve') || action.endsWith('/publish')) await cache.invalidateQueries();
    });
  }
  function change(patch: Partial<Lesson>) {
    edit(rows.map((r, i) => (i === selected ? { ...r, ...patch } : r)));
  }
  const queryError = list.error || detail.error || (step === 1 ? sources.error : null);
  return (
    <div className="bp scroll-mt-24">
      <div className="bp-bar">
        <div>
          <small>HỌC THUẬT / BIÊN SOẠN</small>
          <h1>{flow?.exam || 'Biên soạn chương trình'}</h1>
          <p>
            {flow
              ? flow.school + ' · ' + flow.subject + ' lớp ' + flow.grade + ' · ' + flow.academicYear
              : 'Từ tài liệu nguồn đến bài học sẵn sàng xuất bản.'}
          </p>
        </div>
        <select
          aria-label="Mở hồ sơ"
          disabled={!!busy || !!edits}
          value={id}
          onChange={(e) => {
            const next = list.data?.find((s) => s.id === e.target.value);
            open(e.target.value, next?.approvedAt ? 4 : next?.revision ? 2 : next ? 1 : 0);
          }}
        >
          <option value="">+ Hồ sơ mới</option>
          {list.data?.map((s) => (
            <option key={s.id} value={s.id}>
              {s.school} · {s.exam} · {status(s)}
            </option>
          ))}
        </select>
      </div>
      <nav aria-label="Tiến độ">
        {steps.map((title, i) => (
          <button
            key={i}
            aria-current={step === i ? 'step' : undefined}
            disabled={i > max || !!busy || !!edits || !!feedback.trim() || (approved && i === 1)}
            onClick={() => go(i)}
          >
            <span>{step > i ? '✓' : i + 1}</span>
            {title}
          </button>
        ))}
      </nav>
      {(busy || detail.isLoading) && <p role="status">{busy || 'Đang mở hồ sơ…'}</p>}
      {(error || queryError) && <p role="alert">{error || toUserMessage(queryError)}</p>}
      <fieldset disabled={!!busy}>
        {step === 0 &&
          (!id ? (
            <Setup create={(body) => mutate('', body, 1, 'Đang lưu hồ sơ…')} />
          ) : (
            flow && (
              <>
                <h2>{flow.school}</h2>
                <p>
                  {flow.exam} · {flow.academicYear} · {status(flow)}
                </p>
                <p>Quy chế: {flow.sourceReference}</p>
                <Button onClick={() => go(approved ? 4 : 1)}>Tiếp tục</Button>
              </>
            )
          ))}
        {step === 1 && flow && (
          <>
            <h2>Tài liệu học tập</h2>
            <p>Chỉ tải giáo trình và bài học. Quy chế tuyển sinh lấy từ văn bản đã khai báo ở bước 1.</p>
            <label className="bp-upload">
              Chọn tài liệu · PDF, DOCX, TXT, MD, PNG, JPG
              <input
                type="file"
                multiple
                accept=".pdf,.docx,.txt,.md,.png,.jpg,.jpeg"
                onChange={(e) => {
                  const files = Array.from(e.target.files ?? []);
                  e.target.value = '';
                  void run('Đang tải lên và lập chỉ mục…', async () => {
                    for (const file of files) {
                      const staged = await academicApi.stageSource(file, file.name, undefined, id);
                      try {
                        await academicApi.indexSource(staged.id);
                      } finally {
                        await sources.refetch();
                      }
                    }
                  });
                }}
              />
            </label>
            {sources.isLoading
              ? 'Đang đọc tài liệu…'
              : !sources.data?.length && <p>Chưa có tài liệu trong hồ sơ.</p>}
            {sources.data?.map((m) => (
              <section key={m.id} className="bp-bar">
                <div>
                  <strong>{m.originalFileName}</strong>
                  <p>
                    {states[m.status] || m.status} · {Math.ceil(m.sizeBytes / 1024)} KB {m.lastError}
                  </p>
                </div>
                {rows.some((l) => l.sourceId === m.id) ? (
                  <small>Đã đưa vào bản thiết kế</small>
                ) : m.status === 'INDEXED' ? (
                  <Button
                    onClick={() =>
                      mutate(
                        id + '/revisions',
                        { sourceId: m.id },
                        2,
                        'DeepTutor đang đọc tài liệu và soạn bài…'
                      )
                    }
                  >
                    Sinh bản thiết kế AI
                  </Button>
                ) : (
                  <Button
                    variant="secondary"
                    onClick={() =>
                      run('Đang kiểm tra chỉ mục…', async () => {
                        try {
                          await academicApi.indexSource(m.id);
                        } finally {
                          await sources.refetch();
                        }
                      })
                    }
                  >
                    Kiểm tra / thử lại
                  </Button>
                )}
              </section>
            ))}
          </>
        )}
        {step === 2 && flow && (
          <>
            <div className="bp-bar">
              <h2>
                {flow.subject} · {rows.length} bài học
              </h2>
              <small>
                Phiên bản {flow.revision} · {status(flow)}
              </small>
            </div>
            {Array.from(new Set(rows.map((r) => r.domain))).map((domain) => (
              <details key={domain} open>
                <summary>{domain}</summary>
                {rows.map(
                  (l, i) =>
                    l.domain === domain && (
                      <button
                        key={l.id}
                        className="bp-result"
                        onClick={() => {
                          pick(i);
                          go(3);
                        }}
                      >
                        <small>
                          {l.topic} → {l.skill}
                        </small>
                        <h3>
                          {l.chapter} / {l.title} {l.locked ? '· Đã khóa' : ''}
                        </h3>
                        <p>{l.objective}</p>
                        <small>
                          Tiên quyết:{' '}
                          {l.requires.map((k) => rows.find((r) => r.id === k)?.skill).join(', ') ||
                            'Không có'}
                        </small>
                      </button>
                    )
                )}
              </details>
            ))}
            <Button onClick={() => go(3)}>Rà soát nội dung →</Button>
          </>
        )}
        {step === 3 && flow && row && (
          <>
            <div className="bp-bar">
              <h2>Xem và sửa bài</h2>
              <small>
                Phiên bản {flow.revision} · {flow.history[flow.revision - 1]?.note}
              </small>
            </div>
            <label>
              Bài học
              <select
                value={selected}
                onChange={(e) => {
                  pick(+e.target.value);
                  say('');
                }}
              >
                {rows.map((r, i) => (
                  <option key={r.id} value={i}>
                    {i + 1}. {r.title} {r.locked ? '· Đã khóa' : ''}
                  </option>
                ))}
              </select>
            </label>
            <article>
              <small>
                {row.domain} / {row.topic} / {row.skill}
              </small>
              <h2>{row.title}</h2>
              <strong>{row.objective}</strong>
              <MathPreview className="bp-body" text={row.body} />
              <small>
                Nguồn: {row.file} · Trang DeepTutor {row.page}
              </small>
              {row.citation && <p>Trích dẫn cần đối chiếu: {row.citation}</p>}
            </article>
            {flow.revision > 1 && (
              <details>
                <summary>So sánh phiên bản</summary>
                <select
                  aria-label="Bản đối chiếu"
                  value={compare < 0 ? flow.revision - 2 : compare}
                  onChange={(e) => setCompare(+e.target.value)}
                >
                  {flow.history.slice(0, -1).map((v, i) => (
                    <option key={i} value={i}>
                      Bản {i + 1} · {v.note}
                    </option>
                  ))}
                </select>
                {!old ? (
                  <p>Bài mới</p>
                ) : JSON.stringify(row) === JSON.stringify(old) ? (
                  <p>Không thay đổi</p>
                ) : (
                  (Object.keys(fields) as Field[]).map(
                    (k) =>
                      old[k] !== row[k] && (
                        <div key={k}>
                          <h3>{fields[k]}</h3>
                          <del>{old[k]}</del>
                          <ins>{row[k]}</ins>
                        </div>
                      )
                  )
                )}
                {old && old.locked !== row.locked && <p>{row.locked ? 'Đã khóa' : 'Đã mở khóa'}</p>}
                {old && String(old.requires) !== String(row.requires) && (
                  <p>
                    Tiên quyết mới:{' '}
                    {row.requires.map((k) => rows.find((r) => r.id === k)?.skill).join(', ') || 'Không có'}
                  </p>
                )}
              </details>
            )}
            {!approved && (
              <>
                <label>
                  <input
                    type="checkbox"
                    checked={row.locked}
                    onChange={(e) => change({ locked: e.target.checked })}
                  />{' '}
                  Khóa bài và cấu trúc đã chấp nhận
                </label>
                {!row.locked && !flow.history[flow.revision - 1]?.lessons[selected].locked && (
                  <>
                    <details>
                      <summary>Chỉnh sửa cấu trúc và bài học</summary>
                      {(Object.keys(fields) as Field[]).map((k) => (
                        <label key={k}>
                          {fields[k]}
                          {k === 'body' ? (
                            <textarea
                              rows={16}
                              value={row[k]}
                              onChange={(e) => change({ [k]: e.target.value })}
                            />
                          ) : (
                            <input value={row[k]} onChange={(e) => change({ [k]: e.target.value })} />
                          )}
                        </label>
                      ))}
                      <h3>Kỹ năng tiên quyết</h3>
                      {rows
                        .filter((r) => r.id !== row.id)
                        .map((r) => (
                          <label key={r.id}>
                            <input
                              type="checkbox"
                              checked={row.requires.includes(r.id)}
                              onChange={(e) =>
                                change({
                                  requires: e.target.checked
                                    ? [...row.requires, r.id]
                                    : row.requires.filter((id) => id !== r.id)
                                })
                              }
                            />{' '}
                            {r.skill}
                          </label>
                        ))}
                    </details>
                    <label>
                      Yêu cầu AI sửa riêng bài này
                      <textarea
                        value={feedback}
                        placeholder="Ví dụ, bổ sung hai ví dụ có lời giải chi tiết"
                        onChange={(e) => say(e.target.value)}
                      />
                    </label>
                    <Button
                      variant="secondary"
                      disabled={!!edits || !feedback.trim()}
                      onClick={() =>
                        mutate(
                          id + '/revisions',
                          { target: row.id, feedback },
                          3,
                          'Đang viết lại bài đã chọn…'
                        )
                      }
                    >
                      Tạo phiên bản bằng AI
                    </Button>
                  </>
                )}
                {edits && (
                  <div className="bp-bar">
                    <Button
                      onClick={() => mutate(id + '/revisions', { lessons: rows }, 3, 'Đang lưu thay đổi…')}
                    >
                      Lưu phiên bản
                    </Button>
                    <Button variant="secondary" onClick={() => edit(undefined)}>
                      Hủy thay đổi
                    </Button>
                  </div>
                )}
              </>
            )}
            <Button disabled={!!edits || !!feedback.trim()} onClick={() => go(4)}>
              Đến bước phê duyệt →
            </Button>
          </>
        )}
        {step === 4 && flow && (
          <>
            <h2>
              {status(flow)} · Phiên bản {flow.revision}
            </h2>
            <p>Quy chế: {flow.sourceReference}</p>
            <p>
              {rows.length} bài học · {rows.filter((r) => r.locked).length} bài đã khóa ·{' '}
              {new Set(rows.map((r) => r.sourceId)).size} tài liệu
            </p>
            {rows.map((r, i) => (
              <button
                className="bp-result"
                key={r.id}
                onClick={() => {
                  pick(i);
                  go(3);
                }}
              >
                {i + 1}. {r.title} ↗
              </button>
            ))}
            {!approved ? (
              <>
                <label>
                  Điểm tối đa của môn
                  <input
                    type="number"
                    min="1"
                    max="1000"
                    value={score}
                    onChange={(e) => setScore(+e.target.value)}
                  />
                </label>
                <p>Duyệt sẽ khóa bản thiết kế, liên kết tài liệu và lưu bài ở dạng nháp.</p>
                <Button
                  disabled={score <= 0 || score > 1000}
                  onClick={() => mutate(id + '/approve', { maxScore: score }, 4, 'Đang áp dụng…')}
                >
                  Phê duyệt và lưu bản nháp
                </Button>
              </>
            ) : (
              !flow.publishedAt && (
                <>
                  <p>Xuất bản sẽ công bố quy chế, chương trình và các bài học đã duyệt.</p>
                  <Button
                    onClick={() => {
                      if (window.confirm('Xác nhận xuất bản quy chế và chương trình này?'))
                        void mutate(id + '/publish', {}, 4, 'Đang xuất bản…');
                    }}
                  >
                    Xuất bản chương trình
                  </Button>
                </>
              )
            )}
          </>
        )}
      </fieldset>
    </div>
  );
}

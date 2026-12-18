import React, { useMemo, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { FilePlus2, FileText, Link2, RefreshCw, Search, Upload } from 'lucide-react';
import { academicApi } from '../../lib/academicApi';
import type { StagedSource } from '../../lib/types';
import { formatBytes, formatDateTime, materialTypeLabel, sourceStatusLabel, sourceStatusTone, toUserMessage } from '../../lib/format';
import { useCurricula, useSkills, useSources, useUnits, useSourceStatus } from '../../query/academicHooks';
import { queryKeys } from '../../query/keys';
import { useToast } from '../../components/ui/Toast';
import { Button, EmptyState, ErrorState, FormField, InlineAlert, LoadingState, PageHeader, SectionCard, Select, StatusBadge, TableWrapper, Td, TextInput, Th } from '../../components/ui/primitives';
import { Modal } from '../../components/ui/Modal';
import { JsonDisclosure } from '../../components/ui/JsonDisclosure';

const ACCEPTED = '.pdf,.docx,.txt,.md,.png,.jpg,.jpeg';

export const SourcesPage: React.FC = () => {
  const sources = useSources();
  const curricula = useCurricula();
  const skills = useSkills();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [search, setSearch] = useState('');
  const [uploadOpen, setUploadOpen] = useState(false);
  const [linkSource, setLinkSource] = useState<StagedSource | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [title, setTitle] = useState('');
  const [citation, setCitation] = useState('');
  const [linkForm, setLinkForm] = useState({ skillId: '', curriculumVersionId: '', curriculumUnitId: '', materialTitle: '', sourceCitation: '' });
  const [error, setError] = useState<string | null>(null);
  const units = useUnits(linkForm.curriculumVersionId || null);

  const invalidate = async () => {
    await Promise.all([queryClient.invalidateQueries({ queryKey: queryKeys.sources }), queryClient.invalidateQueries({ queryKey: queryKeys.skills }), queryClient.invalidateQueries({ queryKey: queryKeys.curricula })]);
  };

  const stage = useMutation({
    mutationFn: () => {
      if (!file) throw new Error('Chọn tệp cần tải lên.');
      const ext = file.name.split('.').pop()?.toLocaleLowerCase('en-US');
      if (!['pdf', 'docx', 'txt', 'md', 'png', 'jpg', 'jpeg'].includes(ext ?? '')) throw new Error('Định dạng được hỗ trợ: PDF, DOCX, TXT, MD, PNG, JPG.');
      return academicApi.stageSource(file, title.trim() || undefined, citation.trim() || undefined);
    },
    onSuccess: async () => { await invalidate(); toast.notify('Tài liệu đã tải vào vùng staging an toàn.'); setUploadOpen(false); setFile(null); setTitle(''); setCitation(''); },
    onError: (cause) => setError(toUserMessage(cause))
  });

  const link = useMutation({
    mutationFn: () => {
      if (!linkSource || (!linkForm.skillId && !linkForm.curriculumUnitId)) throw new Error('Chọn kỹ năng hoặc đơn vị chương trình để liên kết nguồn.');
      return academicApi.linkSource(linkSource.id, { skillId: linkForm.skillId || null, curriculumUnitId: linkForm.curriculumUnitId || null, title: linkForm.materialTitle.trim() || null, sourceCitation: linkForm.sourceCitation.trim() || null });
    },
    onSuccess: async () => { await invalidate(); toast.notify('Nguồn đã liên kết với học liệu.'); setLinkSource(null); },
    onError: (cause) => setError(toUserMessage(cause))
  });

  const statusRefresh = useMutation({
    mutationFn: academicApi.sourceStatus,
    onSuccess: async (source) => {
      queryClient.setQueryData(queryKeys.sources, (current: StagedSource[] | undefined) => current?.map((item) => item.id === source.id ? source : item));
      if (source.status === 'INDEXED') toast.notify('DeepTutor đã xác nhận lập chỉ mục.');
    },
    onError: async (cause) => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.sources });
      toast.notify(toUserMessage(cause), 'error');
    }
  });

  const index = useMutation({
    mutationFn: academicApi.indexSource,
    onSuccess: async (source) => { await invalidate(); toast.notify(source.status === 'INDEXED' ? 'Nguồn đã được DeepTutor xác nhận lập chỉ mục.' : 'Yêu cầu lập chỉ mục đã gửi; trạng thái đang tiếp tục được thăm dò.', source.status === 'INDEXED' ? 'success' : 'info'); },
    onError: async (cause, id) => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: queryKeys.sources }),
        queryClient.invalidateQueries({ queryKey: queryKeys.sourceStatus(id) })
      ]);
      toast.notify(toUserMessage(cause), 'error');
    }
  });

  const filtered = useMemo(() => (sources.data ?? []).filter((source) => `${source.title ?? ''} ${source.originalFileName} ${source.status} ${source.sha256}`.toLocaleLowerCase('vi-VN').includes(search.trim().toLocaleLowerCase('vi-VN'))), [sources.data, search]);
  const staged = filtered.filter((source) => !source.learningMaterialId);
  const linked = filtered.filter((source) => !!source.learningMaterialId);
  const loading = sources.isPending || curricula.isPending || skills.isPending;
  const failed = sources.isError || curricula.isError || skills.isError;

  const openLink = (source: StagedSource) => {
    setError(null);
    setLinkSource(source);
    setLinkForm({ skillId: source.skillId ?? '', curriculumVersionId: '', curriculumUnitId: source.curriculumUnitId ?? '', materialTitle: source.title ?? '', sourceCitation: source.sourceCitation ?? '' });
  };

  return (
    <>
      <PageHeader title="Nguồn tài liệu" description="Tải tệp vào staging, liên kết với kỹ năng hoặc đơn vị chương trình, sau đó gửi DeepTutor lập chỉ mục. Trạng thái INDEXED chỉ hiển thị khi backend xác nhận." primaryAction={<Button onClick={() => { setUploadOpen(true); setError(null); }} leftIcon={<Upload aria-hidden className="h-4 w-4" />}>Tải tài liệu</Button>} />
      <InlineAlert tone="info" title="Nguồn gốc và trạng thái được giữ nguyên">Tài liệu không được đánh dấu sẵn sàng khi chưa được liên kết. Tên tệp và mã SHA-256 được hiển thị để đối chiếu; file lớn hơn giới hạn cấu hình hoặc định dạng lạ sẽ bị máy chủ từ chối.</InlineAlert>
      <div className="my-5 relative max-w-md"><Search aria-hidden className="absolute left-3 top-2.5 h-4 w-4 text-slate-400" /><TextInput aria-label="Tìm nguồn tài liệu" className="pl-9" placeholder="Tìm theo tên, trạng thái, SHA-256…" value={search} onChange={(event) => setSearch(event.target.value)} /></div>
      {loading ? <LoadingState label="Đang tải nguồn và danh mục liên kết…" rows={5} /> : failed ? <ErrorState message="Không tải được nguồn hoặc danh mục kỹ năng/chương trình." onRetry={() => void Promise.all([sources.refetch(), curricula.refetch(), skills.refetch()])} /> : <div className="space-y-5">
        <SectionCard title="Chưa liên kết" description="Các tệp staging chưa tạo bản ghi học liệu. Liên kết là điều kiện bắt buộc trước khi lập chỉ mục." actions={<StatusBadge tone="neutral">{staged.length} nguồn</StatusBadge>}>
          {!staged.length ? <EmptyState icon={<FilePlus2 aria-hidden className="h-5 w-5" />} title="Không có tệp chờ liên kết" description={filtered.length ? 'Các tệp phù hợp đã được liên kết.' : sources.data?.length ? 'Thử thay đổi từ khóa tìm kiếm.' : 'Tải PDF, Word, văn bản hoặc hình ảnh để bắt đầu kho nguồn.'} action={!sources.data?.length ? <Button onClick={() => setUploadOpen(true)}>Tải tài liệu đầu tiên</Button> : undefined} /> : <div className="space-y-3">{staged.map((source) => <SourceCard key={source.id} source={source} onLink={() => openLink(source)} onRefresh={() => statusRefresh.mutate(source.id)} onIndex={() => index.mutate(source.id)} busy={index.isPending && index.variables === source.id || statusRefresh.isPending && statusRefresh.variables === source.id} />)}</div>}
        </SectionCard>
        <SectionCard title="Đã liên kết" description="Theo dõi lập chỉ mục và nguồn đã xác minh.">
          {!linked.length ? <EmptyState title="Chưa có nguồn liên kết" description="Liên kết tệp staging với kỹ năng hoặc đơn vị chương trình trước khi lập chỉ mục." /> : <TableWrapper><table className="min-w-full divide-y divide-slate-200"><thead><tr><Th>Tài liệu</Th><Th>Loại</Th><Th>Trạng thái</Th><Th>Knowledge Base</Th><Th>Kích thước</Th><Th>Ngày tải lên</Th><Th>Thao tác</Th></tr></thead><tbody className="divide-y divide-slate-100">{linked.map((source) => <tr key={source.id}><Td><div className="font-medium text-slate-900">{source.title || source.originalFileName}</div><div className="mt-1 max-w-xs truncate text-xs text-slate-500">{source.originalFileName}</div><div className="mt-1 font-mono text-[10px] text-slate-400" title={source.sha256}>SHA-256 {source.sha256.slice(0, 14)}…</div></Td><Td>{materialTypeLabel(source.contentType.includes('pdf') ? 'PDF' : source.contentType.includes('word') ? 'DOCX' : 'OTHER')}</Td><Td><StatusBadge tone={sourceStatusTone(source.status)}>{sourceStatusLabel(source.status)}</StatusBadge>{source.lastError && <p className="mt-1 max-w-xs text-xs text-red-700">{source.lastError}</p>}</Td><Td><span className="font-mono text-xs">{source.knowledgeBaseName || '—'}</span></Td><Td>{formatBytes(source.sizeBytes)}</Td><Td>{formatDateTime(source.createdAt)}</Td><Td><div className="flex flex-wrap gap-1"><Button size="sm" variant="ghost" disabled={statusRefresh.isPending && statusRefresh.variables === source.id} loading={statusRefresh.isPending && statusRefresh.variables === source.id} onClick={() => statusRefresh.mutate(source.id)} leftIcon={<RefreshCw aria-hidden className="h-3.5 w-3.5" />}>Làm mới</Button>{source.status !== 'INDEXED' && <Button size="sm" variant="secondary" disabled={source.status === 'INDEXING' || index.isPending} loading={index.isPending && index.variables === source.id} onClick={() => index.mutate(source.id)}>Lập chỉ mục</Button>}</div></Td></tr>)}</tbody></table></TableWrapper>}
        </SectionCard>
      </div>}

      <Modal open={uploadOpen} onClose={() => setUploadOpen(false)} title="Tải tài liệu lên" description="Tệp được lưu vào vùng staging riêng. Việc tải lên chưa tạo học liệu hoặc gửi dữ liệu tới DeepTutor." footer={<><Button variant="secondary" onClick={() => setUploadOpen(false)}>Hủy</Button><Button loading={stage.isPending} onClick={() => stage.mutate()} leftIcon={<Upload aria-hidden className="h-4 w-4" />}>Tải lên</Button></>}>
        <form className="space-y-4" onSubmit={(event) => { event.preventDefault(); stage.mutate(); }}><FormField id="source-file" label="Tệp tài liệu" required hint="PDF, DOCX, TXT, MD, PNG, JPG hoặc JPEG. Giới hạn kích thước do máy chủ cấu hình."><TextInput id="source-file" type="file" accept={ACCEPTED} onChange={(event) => setFile(event.target.files?.[0] ?? null)} /></FormField>{file && <div className="rounded-lg bg-slate-50 p-3 text-xs text-slate-600">{file.name} · {formatBytes(file.size)}</div>}<FormField id="source-title" label="Tên hiển thị"><TextInput id="source-title" value={title} onChange={(event) => setTitle(event.target.value)} /></FormField><FormField id="source-citation" label="Trích dẫn / xuất xứ"><TextInput id="source-citation" value={citation} onChange={(event) => setCitation(event.target.value)} /></FormField>{error && <p role="alert" className="text-sm text-red-700">{error}</p>}</form>
      </Modal>

      <Modal open={!!linkSource} onClose={() => setLinkSource(null)} title="Liên kết nguồn với học liệu" description={`Nguồn: ${linkSource?.originalFileName ?? ''}. Cần chọn ít nhất một kỹ năng hoặc đơn vị chương trình.`} footer={<><Button variant="secondary" onClick={() => setLinkSource(null)}>Hủy</Button><Button loading={link.isPending} onClick={() => link.mutate()} leftIcon={<Link2 aria-hidden className="h-4 w-4" />}>Tạo liên kết</Button></>}>
        <div className="space-y-4"><FormField id="link-skill" label="Kỹ năng"><Select id="link-skill" value={linkForm.skillId} onChange={(event) => setLinkForm({ ...linkForm, skillId: event.target.value })}><option value="">Không liên kết kỹ năng</option>{skills.data?.map((skill) => <option key={skill.id} value={skill.id}>{skill.code} · {skill.name}</option>)}</Select></FormField><FormField id="link-curriculum" label="Chương trình"><Select id="link-curriculum" value={linkForm.curriculumVersionId} onChange={(event) => setLinkForm({ ...linkForm, curriculumVersionId: event.target.value, curriculumUnitId: '' })}><option value="">Không liên kết đơn vị chương trình</option>{curricula.data?.map((curriculum) => <option key={curriculum.id} value={curriculum.id}>{curriculum.code} · {curriculum.name} ({curriculum.status})</option>)}</Select></FormField>{linkForm.curriculumVersionId && <FormField id="link-unit" label="Đơn vị chương trình"><Select id="link-unit" value={linkForm.curriculumUnitId} onChange={(event) => setLinkForm({ ...linkForm, curriculumUnitId: event.target.value })}><option value="">Chọn đơn vị…</option>{units.data?.map((unit) => <option key={unit.id} value={unit.id}>{unit.title} · {unit.unitType}</option>)}</Select></FormField>}<FormField id="link-title" label="Tên học liệu"><TextInput id="link-title" value={linkForm.materialTitle} onChange={(event) => setLinkForm({ ...linkForm, materialTitle: event.target.value })} /></FormField><FormField id="link-citation" label="Trích dẫn"><TextInput id="link-citation" value={linkForm.sourceCitation} onChange={(event) => setLinkForm({ ...linkForm, sourceCitation: event.target.value })} /></FormField>{error && <p role="alert" className="text-sm text-red-700">{error}</p>}</div>
      </Modal>
    </>
  );
};

const SourceCard: React.FC<{ source: StagedSource; onLink: () => void; onRefresh: () => void; onIndex: () => void; busy: boolean }> = ({ source, onLink, onRefresh, onIndex, busy }) => {
  const statusQuery = useSourceStatus(source.id);
  const current = statusQuery.data ?? source;
  return (
    <article className="rounded-xl border border-slate-200 p-4">
      <div className="flex flex-wrap items-start justify-between gap-3"><div className="flex min-w-0 items-start gap-3"><span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-700"><FileText aria-hidden className="h-4 w-4" /></span><div className="min-w-0"><h3 className="break-words text-sm font-semibold text-slate-900">{current.title || current.originalFileName}</h3><p className="mt-1 break-all text-xs text-slate-500">{current.originalFileName} · {formatBytes(current.sizeBytes)}</p><p className="mt-1 font-mono text-[10px] text-slate-400">SHA-256 {current.sha256.slice(0, 14)}…</p></div></div><StatusBadge tone={sourceStatusTone(current.status)}>{sourceStatusLabel(current.status)}</StatusBadge></div>
      {current.lastError && <p className="mt-3 rounded-lg bg-amber-50 p-2.5 text-xs leading-relaxed text-amber-900">{current.lastError}</p>}
      {current.status === 'INDEXING' && <p className="mt-3 text-xs text-sky-800">DeepTutor đang xử lý. TalentPrep tiếp tục thăm dò trạng thái, không tuyên bố thành công sớm.</p>}
      <div className="mt-3 flex flex-wrap gap-2"><Button size="sm" variant="secondary" onClick={onLink} disabled={!!current.learningMaterialId}>Liên kết học liệu</Button>{current.learningMaterialId && current.status !== 'INDEXED' && <Button size="sm" onClick={onIndex} disabled={current.status === 'INDEXING'} loading={busy}>Lập chỉ mục</Button>}<Button size="sm" variant="ghost" onClick={onRefresh} disabled={busy} loading={busy} leftIcon={<RefreshCw aria-hidden className="h-3.5 w-3.5" />}>Cập nhật trạng thái</Button></div>
      <div className="mt-3"><JsonDisclosure label="Chi tiết nguồn và bằng chứng lập chỉ mục" value={{ status: current.status, learningMaterialId: current.learningMaterialId, knowledgeBaseName: current.knowledgeBaseName, indexTaskId: current.indexTaskId, indexEvidence: current.indexEvidence, upstreamUploadConfirmed: current.upstreamUploadConfirmed, uploadAttempts: current.uploadAttempts, lastError: current.lastError }} /></div>
    </article>
  );
};

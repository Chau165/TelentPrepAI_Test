import React, { useMemo, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Building2, Pencil, Plus, Search } from 'lucide-react';
import { academicApi } from '../../lib/academicApi';
import { CODE_PATTERN, formatDate, schoolTypeLabel, toUserMessage } from '../../lib/format';
import { useSchools } from '../../query/academicHooks';
import { queryKeys } from '../../query/keys';
import { useToast } from '../../components/ui/Toast';
import { Button, EmptyState, ErrorState, FormField, LoadingState, PageHeader, Pagination, SectionCard, Select, StatusBadge, TableWrapper, Td, TextInput, Th } from '../../components/ui/primitives';
import { Modal } from '../../components/ui/Modal';
import type { CreateSchoolBody, School, SchoolType } from '../../lib/types';

const PAGE_SIZE = 10;
type SchoolForm = { code: string; name: string; provinceCode: string; address: string; schoolType: SchoolType; managingAuthority: string };
const emptyForm: SchoolForm = { code: '', name: '', provinceCode: '', address: '', schoolType: 'UNKNOWN', managingAuthority: '' };

export const SchoolsPage: React.FC = () => {
  const schools = useSchools();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState<School | null>(null);
  const [form, setForm] = useState<SchoolForm>(emptyForm);
  const [formError, setFormError] = useState<string | null>(null);

  const save = useMutation({
    mutationFn: async () => {
      if (!form.code.trim() || !CODE_PATTERN.test(form.code.trim())) throw new Error('Mã trường chỉ gồm 1–64 ký tự chữ, số, gạch ngang hoặc gạch dưới.');
      if (!form.name.trim()) throw new Error('Vui lòng nhập tên trường.');
      const body: CreateSchoolBody = {
        code: form.code.trim(), name: form.name.trim(),
        provinceCode: form.provinceCode.trim() || null,
        address: form.address.trim() || null,
        schoolType: form.schoolType,
        managingAuthority: form.managingAuthority.trim() || null
      };
      if (editing) {
        const { code: _code, ...patch } = body;
        return academicApi.patchSchool(editing.id, patch);
      }
      return academicApi.createSchool(body);
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: queryKeys.schools });
      toast.notify(editing ? 'Đã cập nhật thông tin trường.' : 'Đã tạo trường học.');
      setModalOpen(false);
    },
    onError: (error) => setFormError(toUserMessage(error))
  });

  const filtered = useMemo(() => (schools.data ?? []).filter((school) => {
    const needle = search.trim().toLocaleLowerCase('vi-VN');
    return !needle || [school.code, school.name, school.provinceCode ?? ''].some((value) => value.toLocaleLowerCase('vi-VN').includes(needle));
  }), [schools.data, search]);
  const pageCount = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const visible = filtered.slice((page - 1) * PAGE_SIZE, page * PAGE_SIZE);

  const openCreate = () => { setEditing(null); setForm(emptyForm); setFormError(null); setModalOpen(true); };
  const openEdit = (school: School) => {
    setEditing(school);
    setForm({ code: school.code, name: school.name, provinceCode: school.provinceCode ?? '', address: school.address ?? '', schoolType: (school.schoolType as SchoolType) ?? 'UNKNOWN', managingAuthority: school.managingAuthority ?? '' });
    setFormError(null);
    setModalOpen(true);
  };

  return (
    <>
      <PageHeader title="Trường học" description="Tạo hồ sơ trường và thông tin địa bàn. Việc gán kỳ thi được quản lý trong phần cấu hình thi." primaryAction={<Button onClick={openCreate} leftIcon={<Plus aria-hidden className="h-4 w-4" />}>Thêm trường</Button>} />
      <SectionCard title="Danh sách trường" description="Mã trường là duy nhất và không chỉnh sửa sau khi tạo." actions={<div className="relative w-full sm:w-64"><Search aria-hidden className="absolute left-3 top-2.5 h-4 w-4 text-slate-400" /><TextInput aria-label="Tìm trường" className="pl-9" placeholder="Tìm theo mã, tên, tỉnh…" value={search} onChange={(event) => { setSearch(event.target.value); setPage(1); }} /></div>}>
        {schools.isPending ? <LoadingState label="Đang tải trường học…" /> : schools.isError ? <ErrorState message={toUserMessage(schools.error)} onRetry={() => void schools.refetch()} /> : filtered.length === 0 ? (
          search ? <EmptyState icon={<Search aria-hidden className="h-5 w-5" />} title="Không có kết quả phù hợp" description="Thử thay đổi từ khóa tìm kiếm." /> : <EmptyState icon={<Building2 aria-hidden className="h-5 w-5" />} title="Chưa có trường học" description="Tạo hồ sơ trường đầu tiên để bắt đầu cấu hình kỳ thi và chương trình." action={<Button onClick={openCreate}>Tạo trường đầu tiên</Button>} />
        ) : (
          <>
            <TableWrapper><table className="min-w-full divide-y divide-slate-200"><thead><tr><Th>Mã trường</Th><Th>Tên trường</Th><Th>Địa bàn</Th><Th>Loại trường</Th><Th>Trạng thái</Th><Th>Ngày tạo</Th><Th><span className="sr-only">Thao tác</span></Th></tr></thead><tbody className="divide-y divide-slate-100 bg-white">
              {visible.map((school) => <tr key={school.id} className="hover:bg-slate-50/80"><Td><span className="font-mono text-xs font-semibold text-slate-800">{school.code}</span></Td><Td><span className="font-medium text-slate-900">{school.name}</span>{school.managingAuthority && <span className="mt-0.5 block text-xs text-slate-500">{school.managingAuthority}</span>}</Td><Td>{school.provinceCode || '—'}</Td><Td>{schoolTypeLabel(school.schoolType)}</Td><Td><StatusBadge tone={school.isActive ? 'success' : 'neutral'}>{school.isActive ? 'Đang hoạt động' : 'Đã tạm dừng'}</StatusBadge></Td><Td>{formatDate(school.createdAt)}</Td><Td><Button variant="ghost" size="sm" aria-label={`Sửa trường ${school.code}`} onClick={() => openEdit(school)} leftIcon={<Pencil aria-hidden className="h-3.5 w-3.5" />}>Sửa</Button></Td></tr>)}
            </tbody></table></TableWrapper>
            <Pagination page={page} pageCount={pageCount} totalItems={filtered.length} onPageChange={setPage} />
          </>
        )}
      </SectionCard>
      {modalOpen && <Modal open={modalOpen} onClose={() => setModalOpen(false)} title={editing ? `Sửa trường ${editing.code}` : 'Thêm trường học'} description="Thông tin được lưu trực tiếp vào hệ thống học thuật." footer={<><Button variant="secondary" onClick={() => setModalOpen(false)}>Hủy</Button><Button loading={save.isPending} onClick={() => { setFormError(null); save.mutate(); }}>{editing ? 'Lưu thay đổi' : 'Tạo trường'}</Button></>}>
        <form className="grid gap-4 sm:grid-cols-2" onSubmit={(event) => { event.preventDefault(); setFormError(null); save.mutate(); }}>
          <FormField id="school-code" label="Mã trường" required hint="1–64 ký tự: chữ, số, - hoặc _."><TextInput id="school-code" disabled={!!editing} value={form.code} onChange={(event) => setForm({ ...form, code: event.target.value })} /></FormField>
          <FormField id="school-name" label="Tên trường" required><TextInput id="school-name" value={form.name} onChange={(event) => setForm({ ...form, name: event.target.value })} /></FormField>
          <FormField id="school-province" label="Mã tỉnh/thành phố"><TextInput id="school-province" value={form.provinceCode} onChange={(event) => setForm({ ...form, provinceCode: event.target.value })} /></FormField>
          <FormField id="school-type" label="Loại trường"><Select id="school-type" value={form.schoolType} onChange={(event) => setForm({ ...form, schoolType: event.target.value as SchoolType })}><option value="UNKNOWN">Chưa xác định</option><option value="GENERAL">Trung học phổ thông</option><option value="SPECIALIZED">Trường chuyên/năng khiếu</option><option value="OTHER">Loại khác</option></Select></FormField>
          <FormField id="school-authority" label="Đơn vị quản lý"><TextInput id="school-authority" value={form.managingAuthority} onChange={(event) => setForm({ ...form, managingAuthority: event.target.value })} /></FormField>
          <FormField id="school-address" label="Địa chỉ" className="sm:col-span-2"><TextInput id="school-address" value={form.address} onChange={(event) => setForm({ ...form, address: event.target.value })} /></FormField>
          {formError && <div className="sm:col-span-2"><p role="alert" className="text-sm text-red-700">{formError}</p></div>}
        </form>
      </Modal>}
    </>
  );
};

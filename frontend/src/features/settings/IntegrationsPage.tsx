import React, { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Activity, Database, ExternalLink, Network, RefreshCw, Server } from 'lucide-react';
import { PageHeader, SectionCard, StatusBadge, Button, ErrorState, LoadingState, InlineAlert } from '../../components/ui/primitives';
import { JsonDisclosure } from '../../components/ui/JsonDisclosure';
import { useDbReady, useHealth, useReadiness } from '../../query/academicHooks';
import { toUserMessage } from '../../lib/format';

const integrations = [
  { name: 'TalentPrep API', purpose: 'Xác thực, quản lý học thuật và quyền truy cập dữ liệu.', icon: Server },
  { name: 'SQL Server', purpose: 'Cơ sở dữ liệu nghiệp vụ và nhật ký kiểm toán.', icon: Database },
  { name: 'DeepTutor', purpose: 'Lập chỉ mục tài liệu và tạo nội dung bài học DRAFT.', icon: Network },
  { name: '9Router', purpose: 'Nhà cung cấp mô hình dùng phía backend.', icon: Activity }
];

export const IntegrationsPage: React.FC = () => {
  const health = useHealth();
  const database = useDbReady();
  const readiness = useReadiness(false);
  const queryClient = useQueryClient();
  const [deepRan, setDeepRan] = useState(false);
  const deep = useReadiness(true, deepRan);
  const basicError = health.isError || database.isError || readiness.isError;

  return (
    <>
      <PageHeader title="Tích hợp dịch vụ" description="Xem trạng thái kết nối từ các endpoint nội bộ. Trình duyệt không nhận hoặc gọi trực tiếp khóa dịch vụ, DeepTutor hay 9Router." secondaryActions={<Button variant="secondary" loading={health.isFetching || database.isFetching || readiness.isFetching} onClick={() => void Promise.all([health.refetch(), database.refetch(), readiness.refetch()])} leftIcon={<RefreshCw aria-hidden className="h-4 w-4" />}>Làm mới trạng thái</Button>} />
      <InlineAlert tone="info" title="Thông tin nhạy cảm luôn ở phía máy chủ">Không có khóa API, mật khẩu, URL nội bộ có thông tin xác thực hoặc cấu hình bí mật nào được hiển thị tại trang này.</InlineAlert>
      <div className="mt-5 grid gap-5 xl:grid-cols-[1.1fr_.9fr]">
        <SectionCard title="Trạng thái kết nối" description="Kiểm tra cơ bản chạy định kỳ. Deep preflight chỉ chạy khi người dùng yêu cầu.">
          {basicError && <ErrorState message="Một hoặc nhiều probe cơ bản thất bại." onRetry={() => void Promise.all([health.refetch(), database.refetch(), readiness.refetch()])} />}
          {(health.isPending || database.isPending || readiness.isPending) && <LoadingState label="Đang kiểm tra các dịch vụ…" rows={3} />}
          {!health.isPending && !database.isPending && !readiness.isPending && <div className="space-y-3">
            <ServiceCard name="TalentPrep API" detail={health.data?.status === 'ok' ? 'API trả về trạng thái hoạt động.' : health.data?.status ?? 'Chưa xác nhận'} ok={health.data?.status === 'ok'} />
            <ServiceCard name="SQL Server" detail={database.data ? `Cơ sở dữ liệu: ${database.data.database} · ${database.data.status}` : 'Chưa xác nhận'} ok={!!database.data && database.data.status.toLocaleLowerCase() === 'ready'} />
            <ServiceCard name="DeepTutor (probe cơ bản)" detail={readiness.data ? readiness.data.probes.map((probe) => `${probe.probe}: ${probe.healthy ? 'sẵn sàng' : 'chưa sẵn sàng'}`).join(' · ') : 'Chưa xác nhận'} ok={!!readiness.data && readiness.data.status === 'READY'} />
            <ServiceCard name="9Router (probe cơ bản)" detail={readiness.data?.nineRouter.detail ?? 'Chưa xác nhận'} ok={!!readiness.data?.nineRouter.reachable && readiness.data.nineRouter.comboAdvertised} />
          </div>}
          <div className="mt-4 border-t border-slate-100 pt-4">
            <div className="flex flex-wrap items-center justify-between gap-3"><div><h3 className="text-sm font-semibold text-slate-900">Deep preflight</h3><p className="mt-1 text-xs text-slate-500">Kiểm tra embedding và khả năng sử dụng model combo.</p></div><Button variant="secondary" size="sm" onClick={() => { setDeepRan(true); void queryClient.invalidateQueries({ queryKey: ['readiness', 'deep'] }); }} leftIcon={<RefreshCw aria-hidden className="h-3.5 w-3.5" />}>Chạy preflight sâu</Button></div>
            {deepRan && deep.isFetching && <p role="status" className="mt-3 text-xs text-slate-600">Đang chạy probe DeepTutor và 9Router…</p>}
            {deepRan && deep.isError && <p role="alert" className="mt-3 text-xs text-red-700">{toUserMessage(deep.error)}</p>}
            {deepRan && deep.data && <div className="mt-3"><StatusBadge tone={deep.data.status === 'READY' ? 'success' : 'warning'}>{deep.data.status === 'READY' ? 'Sẵn sàng' : deep.data.status}</StatusBadge><div className="mt-2 grid gap-2 sm:grid-cols-2">{[
              ['Knowledge Base', deep.data.knowledgeReady], ['Books', deep.data.booksReady], ['Embedding', deep.data.embeddingReady === true], ['LLM / 9Router', deep.data.llmReady === true]
            ].map(([label, ok]) => <div key={String(label)} className="flex items-center justify-between rounded-lg border border-slate-200 px-3 py-2 text-xs"><span>{label}</span><StatusBadge tone={ok ? 'success' : 'warning'}>{ok ? 'Sẵn sàng' : 'Chưa xác nhận'}</StatusBadge></div>)}</div>{!!deep.data.blockedReasons?.length && <div className="mt-3"><InlineAlert tone="warning" title="Lý do chặn"><ul className="list-disc pl-5">{deep.data.blockedReasons.map((reason, index) => <li key={index}>{reason}</li>)}</ul></InlineAlert></div>}<div className="mt-3"><JsonDisclosure label="Bằng chứng probe chi tiết" value={{ status: deep.data.status, probes: deep.data.probes, nineRouter: deep.data.nineRouter, blockedReasons: deep.data.blockedReasons }} /></div></div>}
          </div>
        </SectionCard>
        <SectionCard title="Vai trò tích hợp" description="Luồng xử lý giữ nguyên ranh giới giữa trình duyệt và dịch vụ bên ngoài.">
          <div className="space-y-3">{integrations.map(({ name, purpose, icon: Icon }) => <div key={name} className="flex items-start gap-3 rounded-lg border border-slate-200 p-3"><span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-700"><Icon aria-hidden className="h-4 w-4" /></span><div><h3 className="text-sm font-semibold text-slate-900">{name}</h3><p className="mt-1 text-xs leading-relaxed text-slate-600">{purpose}</p></div></div>)}</div>
          <div className="mt-4 rounded-lg border border-amber-200 bg-amber-50 p-3 text-xs leading-relaxed text-amber-950"><p className="font-semibold">Sinh câu hỏi tương tác là chức năng của phase tiếp theo</p><p className="mt-1">Main Flow 1 hiện chỉ biên soạn và duyệt học liệu. AI Interactive Builder và ngân hàng câu hỏi AI sẽ được bổ sung bằng quy trình có kiểm duyệt riêng.</p></div>
          <a href="/health" target="_blank" rel="noreferrer" className="mt-4 inline-flex items-center gap-1 text-xs font-semibold text-brand-700 hover:underline">Mở kiểm tra sức khỏe API <ExternalLink aria-hidden className="h-3 w-3" /></a>
        </SectionCard>
      </div>
    </>
  );
};

const ServiceCard: React.FC<{ name: string; detail: string; ok: boolean | undefined }> = ({ name, detail, ok }) => <div className="flex flex-wrap items-start justify-between gap-3 rounded-lg border border-slate-200 p-3"><div className="min-w-0"><h3 className="text-sm font-semibold text-slate-900">{name}</h3><p className="mt-1 break-words text-xs leading-relaxed text-slate-600">{detail}</p></div><StatusBadge tone={ok ? 'success' : 'warning'}>{ok ? 'Kết nối' : 'Chưa xác nhận'}</StatusBadge></div>;

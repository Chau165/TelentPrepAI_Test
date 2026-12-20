import React from 'react';
import { Activity, ArrowRight, BookOpen, ClipboardCheck, Sparkles } from 'lucide-react';
import { Link } from 'react-router-dom';
import { PageHeader, SectionCard, LoadingState, ErrorState, StatusBadge, LinkButton } from '../../components/ui/primitives';
import { useJobs, useQuestions } from '../../query/academicHooks';
import { formatDateTime, jobStatusLabel, jobStatusTone } from '../../lib/format';

const primaryWorkflowCards = [
  {
    to: '/academic',
    title: '1. Biên soạn học liệu (5 bước DeepTutor)',
    detail: 'Thiết lập trường – kỳ thi, tải PDF, sinh bản thiết kế AI, rà soát trích dẫn và phê duyệt vào SQL.',
    icon: BookOpen
  },
  {
    to: '/academic/interactive',
    title: '2. Hoạt động tương tác (8 môn học)',
    detail: 'Theo dõi tác vụ outbox tự động sau phê duyệt, xem trước dry-run và xuất bản cho cổng Học sinh.',
    icon: Sparkles
  },
  {
    to: '/academic/review',
    title: '3. Trung tâm kiểm duyệt hợp nhất',
    detail: 'Duyệt câu hỏi ngân hàng và hoạt động tương tác có ghi chú kiểm toán rõ ràng.',
    icon: ClipboardCheck
  },
  {
    to: '/academic/settings/integrations',
    title: '4. Kiểm tra tích hợp dịch vụ',
    detail: 'Theo dõi sức khỏe API, SQL Server, DeepTutor và 9Router từ phía máy chủ.',
    icon: Activity
  }
];

export const OverviewPage: React.FC = () => {
  const questions = useQuestions();
  const jobs = useJobs();
  const queries = [questions, jobs];
  const failed = queries.find((query) => query.isError);

  return (
    <>
      <PageHeader
        title="Tổng quan quy trình học thuật"
        description="Theo dõi luồng biên soạn 5 bước, hoạt động tương tác đa môn và hàng đợi kiểm duyệt."
        primaryAction={<LinkButton to="/academic">Mở Biên soạn học liệu</LinkButton>}
        secondaryActions={<LinkButton to="/academic/interactive" variant="secondary">Mở Hoạt động tương tác</LinkButton>}
      />

      {queries.some((query) => query.isPending) ? <LoadingState label="Đang tải trạng thái quy trình…" rows={3} /> : failed ? (
        <ErrorState message="Không tải được trạng thái tổng quan." onRetry={() => void Promise.all(queries.map((q) => q.refetch()))} />
      ) : (
        <div className="grid gap-5 xl:grid-cols-[1.2fr_.8fr]">
          <SectionCard title="Luồng làm việc trọng tâm" description="Bắt đầu từ Biên soạn học liệu; các công cụ dữ liệu lịch sử nằm gọn trong Quản trị nâng cao ở thanh bên trái.">
            <div className="grid gap-2.5 sm:grid-cols-2">
              {primaryWorkflowCards.map(({ to, title, detail, icon: Icon }) => (
                <Link key={to} to={to} className="flex items-start gap-3 rounded-lg border border-slate-200 p-3.5 transition-colors hover:border-brand-300 hover:bg-brand-50/40">
                  <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-brand-50 text-brand-700"><Icon aria-hidden className="h-4 w-4" /></span>
                  <span className="min-w-0">
                    <span className="block text-sm font-semibold text-slate-900">{title}</span>
                    <span className="mt-1 block text-xs leading-relaxed text-slate-500">{detail}</span>
                  </span>
                  <ArrowRight aria-hidden className="ml-auto mt-1 h-4 w-4 shrink-0 text-slate-400" />
                </Link>
              ))}
            </div>
          </SectionCard>

          <SectionCard title="Tác vụ sinh bài gần đây" description="Lịch sử job từ quy trình biên soạn và dữ liệu cũ.">
            <ul className="divide-y divide-slate-100">
              {jobs.data?.slice(0, 5).map((job) => (
                <li key={job.id} className="flex items-start justify-between gap-3 py-3 first:pt-0">
                  <div className="min-w-0">
                    <Link to={`/academic/ai-studio/jobs/${job.id}`} className="block truncate text-sm font-semibold text-slate-800 hover:text-brand-700">
                      {job.targetName || `Tác vụ · ${job.createdDraftUnits} bài nháp`}
                    </Link>
                    <p className="mt-1 text-xs text-slate-500">Cập nhật {formatDateTime(job.updatedAt)}</p>
                  </div>
                  <StatusBadge tone={jobStatusTone(job)}>{jobStatusLabel(job)}</StatusBadge>
                </li>
              ))}
              {!jobs.data?.length && <li className="py-6 text-center text-sm text-slate-500">Chưa có tác vụ sinh bài nào.</li>}
            </ul>
          </SectionCard>
        </div>
      )}
    </>
  );
};

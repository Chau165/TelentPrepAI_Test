import React from 'react';
import { Activity, ArrowRight, BookCopy, Building2, ClipboardCheck, FileStack, Library, Plus } from 'lucide-react';
import { Link } from 'react-router-dom';
import { PageHeader, SectionCard, LoadingState, ErrorState, StatusBadge, LinkButton } from '../../components/ui/primitives';
import { useCurricula, useJobs, useQuestions, useSchools, useSources } from '../../query/academicHooks';
import { formatDateTime, jobStatusLabel, jobStatusTone, questionStatusLabel, questionStatusTone, sourceStatusLabel, sourceStatusTone } from '../../lib/format';

const quickLinks = [
  { to: '/academic/schools', title: 'Thêm trường', detail: 'Tạo trường học mới', icon: Building2 },
  { to: '/academic/exams', title: 'Cấu hình kỳ thi', detail: 'RuleSet, track và môn thi', icon: Activity },
  { to: '/academic/curricula', title: 'Tạo chương trình', detail: 'Xây dựng cấu trúc bài học', icon: BookCopy },
  { to: '/academic/sources', title: 'Tải tài liệu', detail: 'Liên kết và lập chỉ mục nguồn', icon: FileStack },
  { to: '/academic/questions', title: 'Soạn câu hỏi', detail: 'Tạo thủ công, giữ trạng thái nháp', icon: Library },
  { to: '/academic/review', title: 'Mở hàng đợi duyệt', detail: 'Kiểm duyệt nội dung có chủ đích', icon: ClipboardCheck }
];

export const OverviewPage: React.FC = () => {
  const schools = useSchools();
  const curricula = useCurricula();
  const sources = useSources();
  const questions = useQuestions();
  const jobs = useJobs();
  const queries = [schools, curricula, sources, questions, jobs];
  const failed = queries.find((query) => query.isError);

  return (
    <>
      <PageHeader
        title="Tổng quan học thuật"
        description="Không gian tạo và quản lý dữ liệu nền cho trường học, chương trình, tài liệu và câu hỏi."
        primaryAction={<LinkButton to="/academic/ai-studio" leftIcon={<Plus aria-hidden className="h-4 w-4" />}>Tạo nội dung bằng AI</LinkButton>}
        secondaryActions={<LinkButton to="/academic/schools" variant="secondary">Quản lý trường</LinkButton>}
      />

      {queries.some((query) => query.isPending) ? <LoadingState label="Đang tải số liệu học thuật…" rows={4} /> : failed ? (
        <ErrorState message="Không tải được một số dữ liệu tổng quan." onRetry={() => void Promise.all(queries.map((query) => query.refetch()))} />
      ) : (
        <>
          <section aria-label="Chỉ số học thuật" className="mb-6 grid grid-cols-2 gap-3 xl:grid-cols-5">
            {[
              { label: 'Trường học', value: schools.data?.length ?? 0, href: '/academic/schools', icon: Building2, accent: 'text-sky-700 bg-sky-50' },
              { label: 'Chương trình nháp', value: curricula.data?.filter((item) => item.status === 'DRAFT').length ?? 0, href: '/academic/curricula', icon: BookCopy, accent: 'text-indigo-700 bg-indigo-50' },
              { label: 'Nguồn chờ lập chỉ mục', value: sources.data?.filter((source) => !['INDEXED', 'INDEX_FAILED', 'BLOCKED', 'FAILED'].includes(source.status)).length ?? 0, href: '/academic/sources', icon: FileStack, accent: 'text-amber-700 bg-amber-50' },
              { label: 'Câu hỏi chờ duyệt', value: questions.data?.filter((question) => question.approvalStatus === 'IN_REVIEW').length ?? 0, href: '/academic/review', icon: Library, accent: 'text-emerald-700 bg-emerald-50' },
              { label: 'Job đang chạy / lỗi', value: jobs.data?.filter((job) => ['QUEUED', 'RUNNING', 'FAILED', 'BLOCKED'].includes(job.status)).length ?? 0, href: '/academic/ai-studio', icon: Activity, accent: 'text-brand-700 bg-brand-50' }
            ].map(({ label, value, href, icon: Icon, accent }) => (
              <Link key={label} to={href} className="group rounded-xl border border-slate-200 bg-white p-4 transition-colors hover:border-slate-300 hover:bg-slate-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-500">
                <div className="flex items-center justify-between gap-2"><span className="text-xs font-medium text-slate-500">{label}</span><span className={`flex h-8 w-8 items-center justify-center rounded-lg ${accent}`}><Icon aria-hidden className="h-4 w-4" /></span></div>
                <p className="mt-3 text-2xl font-bold tracking-tight text-slate-900">{value}</p>
                <span className="mt-2 inline-flex items-center gap-1 text-xs font-semibold text-brand-700">Xem chi tiết <ArrowRight aria-hidden className="h-3.5 w-3.5 transition-transform group-hover:translate-x-0.5" /></span>
              </Link>
            ))}
          </section>

          <div className="grid gap-5 xl:grid-cols-[1.2fr_.8fr]">
            <SectionCard title="Bắt đầu công việc" description="Chọn thao tác để khởi tạo hoặc hoàn thiện dữ liệu học thuật.">
              <div className="grid gap-2 sm:grid-cols-2">
                {quickLinks.map(({ to, title, detail, icon: Icon }) => (
                  <Link key={to} to={to} className="flex items-start gap-3 rounded-lg border border-slate-200 p-3 transition-colors hover:border-brand-200 hover:bg-brand-50/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-500">
                    <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-700"><Icon aria-hidden className="h-4 w-4" /></span>
                    <span className="min-w-0"><span className="block text-sm font-semibold text-slate-900">{title}</span><span className="mt-0.5 block text-xs leading-relaxed text-slate-500">{detail}</span></span>
                    <ArrowRight aria-hidden className="ml-auto mt-1 h-4 w-4 shrink-0 text-slate-400" />
                  </Link>
                ))}
              </div>
            </SectionCard>

            <SectionCard title="Theo dõi gần đây" description="Trạng thái mới nhất của nội dung và tác vụ.">
              <ul className="divide-y divide-slate-100">
                {jobs.data?.slice(0, 2).map((job) => (
                  <li key={job.id} className="flex items-start justify-between gap-3 py-3 first:pt-0">
                    <div className="min-w-0"><Link to={`/academic/ai-studio/jobs/${job.id}`} className="block truncate text-sm font-semibold text-slate-800 hover:text-brand-700">Tạo bài học · {job.createdDraftUnits} bài nháp</Link><p className="mt-1 text-xs text-slate-500">Cập nhật {formatDateTime(job.updatedAt)}</p></div>
                    <StatusBadge tone={jobStatusTone(job)}>{jobStatusLabel(job)}</StatusBadge>
                  </li>
                ))}
                {sources.data?.slice(0, 2).map((source) => (
                  <li key={source.id} className="flex items-start justify-between gap-3 py-3">
                    <div className="min-w-0"><Link to="/academic/sources" className="block truncate text-sm font-semibold text-slate-800 hover:text-brand-700">{source.title || source.originalFileName}</Link><p className="mt-1 text-xs text-slate-500">Nguồn tài liệu · {formatDateTime(source.createdAt)}</p></div>
                    <StatusBadge tone={sourceStatusTone(source.status)}>{sourceStatusLabel(source.status)}</StatusBadge>
                  </li>
                ))}
                {questions.data?.slice(0, 2).map((question) => (
                  <li key={question.id} className="flex items-start justify-between gap-3 py-3 last:pb-0">
                    <div className="min-w-0"><Link to="/academic/review" className="block truncate text-sm font-semibold text-slate-800 hover:text-brand-700">{question.questionCode || 'Câu hỏi chưa đặt mã'}</Link><p className="mt-1 line-clamp-1 text-xs text-slate-500">{question.promptLatex}</p></div>
                    <StatusBadge tone={questionStatusTone(question.approvalStatus)}>{questionStatusLabel(question.approvalStatus)}</StatusBadge>
                  </li>
                ))}
                {!jobs.data?.length && !sources.data?.length && !questions.data?.length && <li className="py-6 text-center text-sm text-slate-500">Chưa có hoạt động. Dữ liệu mới sẽ xuất hiện tại đây.</li>}
              </ul>
            </SectionCard>
          </div>

          <div className="mt-5 rounded-xl border border-sky-200 bg-sky-50/70 p-4 text-sm leading-relaxed text-sky-950">
            <p className="font-semibold">Nội dung AI luôn cần người kiểm duyệt</p>
            <p className="mt-1 text-sky-900">Bản nháp không được tự động xuất bản. Trạng thái và giới hạn tích hợp được hiển thị từ API đang chạy.</p>
          </div>
        </>
      )}
    </>
  );
};

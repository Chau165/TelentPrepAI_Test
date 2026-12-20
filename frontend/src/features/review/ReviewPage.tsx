import React from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { Sparkles } from 'lucide-react';
import { academicInteractiveApi } from '../../lib/interactiveApi';
import { StatusBadge } from '../../components/ui/primitives';
import { QuestionsPage } from '../questions/QuestionsPage';

export const ReviewPage: React.FC = () => {
  const interactive = useQuery({
    queryKey: ['academic-interactive-activities', 'review-summary'],
    queryFn: () => academicInteractiveApi.listActivities(),
    retry: false
  });
  const pendingInteractive = (interactive.data ?? []).filter((a) => ['DRAFT', 'IN_REVIEW', 'STALE'].includes(a.status));

  return (
    <div className="space-y-5">
      <section aria-label="Hàng đợi hoạt động tương tác" className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-brand-200 bg-brand-50/50 px-4 py-3">
        <div className="flex items-center gap-3">
          <span className="flex h-9 w-9 items-center justify-center rounded-lg bg-brand-100 text-brand-800">
            <Sparkles aria-hidden className="h-4 w-4" />
          </span>
          <div>
            <p className="text-sm font-semibold text-slate-900">Hàng đợi kiểm duyệt Hoạt động tương tác (8 môn học)</p>
            <p className="text-xs text-slate-600">
              {pendingInteractive.length > 0
                ? `Có ${pendingInteractive.length} hoạt động đang chờ rà soát, xác nhận kỹ năng hoặc cập nhật nguồn cũ.`
                : 'Kiểm duyệt hoạt động tương tác trước khi xuất bản cho học sinh.'}
            </p>
          </div>
        </div>
        <div className="flex items-center gap-2">
          <StatusBadge tone={pendingInteractive.length > 0 ? 'warning' : 'success'}>
            {pendingInteractive.length} chờ duyệt
          </StatusBadge>
          <Link to="/academic/interactive" className="button-link-primary inline-flex text-xs">
            Mở hàng đợi tương tác
          </Link>
        </div>
      </section>

      <QuestionsPage reviewOnly />
    </div>
  );
};

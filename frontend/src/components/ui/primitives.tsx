import React from 'react';
import { Link } from 'react-router-dom';
import { AlertTriangle, ChevronRight, Inbox, Loader2, RefreshCw } from 'lucide-react';
import type { BadgeTone } from '../../lib/format';

export function classNames(...values: Array<string | false | null | undefined>): string {
  return values.filter(Boolean).join(' ');
}

type ButtonVariant = 'primary' | 'secondary' | 'danger' | 'ghost' | 'warning';
type ButtonSize = 'sm' | 'md';

interface ButtonProps extends React.ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant;
  size?: ButtonSize;
  loading?: boolean;
  leftIcon?: React.ReactNode;
}

const buttonBase = 'inline-flex items-center justify-center gap-2 rounded-lg font-semibold transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-500 focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60';

const buttonVariants: Record<ButtonVariant, string> = {
  primary: 'bg-brand-700 text-white hover:bg-brand-800',
  secondary: 'border border-slate-300 bg-white text-slate-800 hover:bg-slate-50',
  danger: 'bg-red-700 text-white hover:bg-red-800',
  warning: 'border border-amber-300 bg-amber-50 text-amber-900 hover:bg-amber-100',
  ghost: 'text-slate-700 hover:bg-slate-100'
};

const buttonSizes: Record<ButtonSize, string> = {
  sm: 'min-h-9 px-3 py-1.5 text-sm',
  md: 'min-h-10 px-4 py-2 text-sm'
};

export const Button = React.forwardRef<HTMLButtonElement, ButtonProps>(function Button(
  { variant = 'primary', size = 'md', loading = false, leftIcon, className, children, disabled, type = 'button', ...rest },
  ref
) {
  return (
    <button
      ref={ref}
      type={type}
      className={classNames(buttonBase, buttonVariants[variant], buttonSizes[size], className)}
      disabled={disabled || loading}
      {...rest}
    >
      {loading ? <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" /> : leftIcon}
      {children}
    </button>
  );
});

export const LinkButton: React.FC<{
  to: string;
  variant?: ButtonVariant;
  size?: ButtonSize;
  children: React.ReactNode;
  className?: string;
  leftIcon?: React.ReactNode;
  title?: string;
}> = ({ to, variant = 'primary', size = 'md', children, className, leftIcon, title }) => (
  <Link
    to={to}
    title={title}
    className={classNames(buttonBase, buttonVariants[variant], buttonSizes[size], className)}
  >
    {leftIcon}
    {children}
  </Link>
);

const fieldBase = 'w-full rounded-lg border bg-white px-3 py-2 text-sm text-slate-900 placeholder:text-slate-400 focus:outline-none focus:ring-2 focus:ring-brand-500/40 disabled:bg-slate-100 disabled:text-slate-500';

export const TextInput = React.forwardRef<HTMLInputElement, React.InputHTMLAttributes<HTMLInputElement> & { invalid?: boolean }>(
  function TextInput({ className, invalid, ...rest }, ref) {
    return (
      <input
        ref={ref}
        aria-invalid={invalid || undefined}
        className={classNames(fieldBase, invalid ? 'border-red-400' : 'border-slate-300', className)}
        {...rest}
      />
    );
  }
);

export const Textarea = React.forwardRef<HTMLTextAreaElement, React.TextareaHTMLAttributes<HTMLTextAreaElement> & { invalid?: boolean }>(
  function Textarea({ className, invalid, rows = 4, ...rest }, ref) {
    return (
      <textarea
        ref={ref}
        rows={rows}
        aria-invalid={invalid || undefined}
        className={classNames(fieldBase, 'leading-relaxed', invalid ? 'border-red-400' : 'border-slate-300', className)}
        {...rest}
      />
    );
  }
);

export const Select = React.forwardRef<HTMLSelectElement, React.SelectHTMLAttributes<HTMLSelectElement> & { invalid?: boolean }>(
  function Select({ className, invalid, children, ...rest }, ref) {
    return (
      <select
        ref={ref}
        aria-invalid={invalid || undefined}
        className={classNames(fieldBase, 'pr-8', invalid ? 'border-red-400' : 'border-slate-300', className)}
        {...rest}
      >
        {children}
      </select>
    );
  }
);

export const FormField: React.FC<{
  id: string;
  label: string;
  hint?: string;
  error?: string | null;
  required?: boolean;
  className?: string;
  children: React.ReactNode;
}> = ({ id, label, hint, error, required, className, children }) => (
  <div className={classNames('space-y-1.5', className)}>
    <label htmlFor={id} className="block text-sm font-medium text-slate-800">
      {label} {required && <span className="text-red-600" aria-hidden="true">*</span>}
    </label>
    {children}
    {hint && !error && <p id={`${id}-hint`} className="text-xs leading-relaxed text-slate-500">{hint}</p>}
    {error && <p id={`${id}-error`} role="alert" className="text-xs font-medium text-red-700">{error}</p>}
  </div>
);

export const InlineAlert: React.FC<{
  tone?: 'info' | 'warning' | 'danger' | 'success';
  title?: string;
  children?: React.ReactNode;
  className?: string;
}> = ({ tone = 'info', title, children, className }) => {
  const toneClasses = {
    info: 'border-sky-200 bg-sky-50 text-sky-900',
    warning: 'border-amber-200 bg-amber-50 text-amber-950',
    danger: 'border-red-200 bg-red-50 text-red-900',
    success: 'border-emerald-200 bg-emerald-50 text-emerald-900'
  }[tone];
  return (
    <div role={tone === 'danger' ? 'alert' : undefined} className={classNames('rounded-xl border px-4 py-3 text-sm leading-relaxed', toneClasses, className)}>
      {title && <p className="font-semibold">{title}</p>}
      {children && <div className={title ? 'mt-1' : undefined}>{children}</div>}
    </div>
  );
};

export const StatusBadge: React.FC<{ tone?: BadgeTone; children: React.ReactNode; className?: string }> = ({
  tone = 'neutral', children, className
}) => {
  const toneClasses: Record<BadgeTone, string> = {
    neutral: 'border-slate-200 bg-slate-100 text-slate-700',
    info: 'border-sky-200 bg-sky-50 text-sky-800',
    success: 'border-emerald-200 bg-emerald-50 text-emerald-800',
    warning: 'border-amber-200 bg-amber-50 text-amber-900',
    danger: 'border-red-200 bg-red-50 text-red-800',
    brand: 'border-brand-100 bg-brand-50 text-brand-700'
  };
  return (
    <span className={classNames('inline-flex items-center whitespace-nowrap rounded-full border px-2.5 py-0.5 text-xs font-semibold', toneClasses[tone], className)}>
      {children}
    </span>
  );
};

export const Breadcrumbs: React.FC<{ items: Array<{ label: string; to?: string }> }> = ({ items }) => (
  <nav aria-label="Đường dẫn trang" className="mb-3">
    <ol className="flex flex-wrap items-center gap-1 text-xs text-slate-500">
      {items.map((item, index) => (
        <li key={`${item.label}-${index}`} className="flex items-center gap-1">
          {index > 0 && <ChevronRight aria-hidden="true" className="h-3.5 w-3.5 text-slate-400" />}
          {item.to && index < items.length - 1 ? (
            <Link to={item.to} className="rounded hover:text-brand-700 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-brand-500">
              {item.label}
            </Link>
          ) : (
            <span aria-current={index === items.length - 1 ? 'page' : undefined} className={index === items.length - 1 ? 'font-medium text-slate-700' : undefined}>
              {item.label}
            </span>
          )}
        </li>
      ))}
    </ol>
  </nav>
);

export const PageHeader: React.FC<{
  breadcrumbs?: Array<{ label: string; to?: string }>;
  title: string;
  description?: string;
  primaryAction?: React.ReactNode;
  secondaryActions?: React.ReactNode;
}> = ({ breadcrumbs, title, description, primaryAction, secondaryActions }) => (
  <header className="mb-6">
    {breadcrumbs && <Breadcrumbs items={breadcrumbs} />}
    <div className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
      <div className="min-w-0">
        <h1 className="text-2xl font-bold tracking-tight text-slate-900 sm:text-[1.7rem]">{title}</h1>
        {description && <p className="mt-1.5 max-w-3xl text-sm leading-relaxed text-slate-600">{description}</p>}
      </div>
      {(primaryAction || secondaryActions) && (
        <div className="flex flex-wrap items-center gap-2 sm:justify-end">
          {secondaryActions}
          {primaryAction}
        </div>
      )}
    </div>
  </header>
);

export const SectionCard: React.FC<{
  title?: string;
  description?: string;
  actions?: React.ReactNode;
  children: React.ReactNode;
  className?: string;
  id?: string;
}> = ({ title, description, actions, children, className, id }) => (
  <section id={id} className={classNames('rounded-2xl border border-slate-200 bg-white p-4 shadow-sm sm:p-6', className)}>
    {(title || actions) && (
      <div className="mb-4 flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div>
          {title && <h2 className="text-base font-bold text-slate-900 sm:text-lg">{title}</h2>}
          {description && <p className="mt-1 text-sm leading-relaxed text-slate-600">{description}</p>}
        </div>
        {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
      </div>
    )}
    {children}
  </section>
);

export const EmptyState: React.FC<{
  icon?: React.ReactNode;
  title: string;
  description: string;
  action?: React.ReactNode;
  secondaryAction?: React.ReactNode;
  className?: string;
}> = ({ icon, title, description, action, secondaryAction, className }) => (
  <div className={classNames('flex flex-col items-center justify-center rounded-2xl border border-dashed border-slate-300 bg-slate-50/70 px-6 py-10 text-center', className)}>
    <div className="mb-3 flex h-11 w-11 items-center justify-center rounded-full bg-white text-brand-700 shadow-sm ring-1 ring-slate-200">
      {icon ?? <Inbox aria-hidden="true" className="h-5 w-5" />}
    </div>
    <h3 className="text-base font-semibold text-slate-900">{title}</h3>
    <p className="mt-1 max-w-lg text-sm leading-relaxed text-slate-600">{description}</p>
    {(action || secondaryAction) && (
      <div className="mt-4 flex flex-wrap items-center justify-center gap-2">
        {action}
        {secondaryAction}
      </div>
    )}
  </div>
);

export const LoadingState: React.FC<{ label?: string; rows?: number }> = ({ label = 'Đang tải dữ liệu…', rows = 3 }) => (
  <div role="status" aria-live="polite" className="space-y-3 rounded-2xl border border-slate-200 bg-white p-5">
    <p className="flex items-center gap-2 text-sm text-slate-600">
      <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" /> {label}
    </p>
    {Array.from({ length: rows }).map((_, index) => (
      <div key={index} className="h-10 animate-pulse rounded-lg bg-slate-100" />
    ))}
  </div>
);

export const ErrorState: React.FC<{
  title?: string;
  message: string;
  onRetry?: () => void;
  retryLabel?: string;
}> = ({ title = 'Không thể tải dữ liệu', message, onRetry, retryLabel = 'Thử lại' }) => (
  <div role="alert" className="rounded-2xl border border-red-200 bg-red-50 p-5 text-red-900">
    <div className="flex items-start gap-3">
      <AlertTriangle aria-hidden="true" className="mt-0.5 h-5 w-5 shrink-0" />
      <div className="min-w-0">
        <h3 className="font-semibold">{title}</h3>
        <p className="mt-1 text-sm leading-relaxed">{message}</p>
        {onRetry && (
          <Button variant="secondary" size="sm" className="mt-3" onClick={onRetry} leftIcon={<RefreshCw aria-hidden="true" className="h-3.5 w-3.5" />}>
            {retryLabel}
          </Button>
        )}
      </div>
    </div>
  </div>
);

export const Pagination: React.FC<{
  page: number;
  pageCount: number;
  totalItems: number;
  onPageChange: (page: number) => void;
}> = ({ page, pageCount, totalItems, onPageChange }) => {
  if (totalItems <= 0) return null;
  return (
    <nav aria-label="Phân trang" className="mt-4 flex flex-wrap items-center justify-between gap-2 text-sm text-slate-600">
      <span>{totalItems} mục · Trang {page}/{Math.max(1, pageCount)}</span>
      <div className="flex gap-2">
        <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => onPageChange(page - 1)}>Trang trước</Button>
        <Button variant="secondary" size="sm" disabled={page >= pageCount} onClick={() => onPageChange(page + 1)}>Trang sau</Button>
      </div>
    </nav>
  );
};

export const Stepper: React.FC<{
  steps: Array<{ id: string; title: string; description?: string }>;
  currentIndex: number;
}> = ({ steps, currentIndex }) => (
  <ol className="grid gap-2 sm:grid-cols-5" aria-label="Các bước thực hiện">
    {steps.map((step, index) => {
      const state = index < currentIndex ? 'done' : index === currentIndex ? 'current' : 'todo';
      return (
        <li
          key={step.id}
          aria-current={state === 'current' ? 'step' : undefined}
          className={classNames(
            'rounded-xl border px-3 py-2.5 text-sm',
            state === 'current' && 'border-brand-600 bg-brand-50 text-brand-900 shadow-sm',
            state === 'done' && 'border-emerald-200 bg-emerald-50 text-emerald-900',
            state === 'todo' && 'border-slate-200 bg-white text-slate-500'
          )}
        >
          <div className="flex items-center gap-2">
            <span className={classNames(
              'flex h-6 w-6 shrink-0 items-center justify-center rounded-full text-xs font-bold',
              state === 'current' && 'bg-brand-700 text-white',
              state === 'done' && 'bg-emerald-600 text-white',
              state === 'todo' && 'bg-slate-200 text-slate-600'
            )}>{index + 1}</span>
            <span className="font-semibold leading-snug">{step.title}</span>
          </div>
          {step.description && <p className="mt-1.5 text-xs leading-relaxed opacity-90">{step.description}</p>}
        </li>
      );
    })}
  </ol>
);

export const KeyValue: React.FC<{ label: string; children: React.ReactNode; className?: string }> = ({ label, children, className }) => (
  <div className={className}>
    <dt className="text-xs font-medium uppercase tracking-wide text-slate-500">{label}</dt>
    <dd className="mt-0.5 break-words text-sm text-slate-800">{children}</dd>
  </div>
);

export const TableWrapper: React.FC<{ children: React.ReactNode; className?: string }> = ({ children, className }) => (
  <div className={classNames('overflow-x-auto rounded-xl border border-slate-200', className)}>
    {children}
  </div>
);

export const Th: React.FC<React.ThHTMLAttributes<HTMLTableCellElement>> = ({ className, children, ...rest }) => (
  <th scope="col" className={classNames('whitespace-nowrap bg-slate-50 px-3 py-2.5 text-left text-xs font-semibold uppercase tracking-wide text-slate-600', className)} {...rest}>
    {children}
  </th>
);

export const Td: React.FC<React.TdHTMLAttributes<HTMLTableCellElement>> = ({ className, children, ...rest }) => (
  <td className={classNames('px-3 py-3 align-top text-sm text-slate-700', className)} {...rest}>
    {children}
  </td>
);

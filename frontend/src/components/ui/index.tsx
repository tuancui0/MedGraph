import { ChevronRight, CircleAlert, Inbox, Loader2, X } from 'lucide-react';
import {
  useEffect, useId, useRef,
  type ButtonHTMLAttributes, type InputHTMLAttributes, type ReactNode, type Ref, type SelectHTMLAttributes,
  type TextareaHTMLAttributes,
} from 'react';
import { Link, type LinkProps } from 'react-router';
import { ApiError } from '../../api/client';
import { describeError } from '../../lib/query';
import { cx, humanize, useDocumentTitle } from '../../lib/utils';

// ----- buttons -----

const buttonStyles = {
  primary: 'bg-navy text-white hover:bg-navy/90',
  secondary: 'border border-line bg-white text-navy hover:bg-canvas',
  ghost: 'text-blue hover:bg-blue/10',
  danger: 'border border-danger/40 bg-white text-danger hover:bg-danger/5',
};
type Variant = keyof typeof buttonStyles;
const buttonClass = (variant: Variant, small?: boolean) =>
  cx(
    'inline-flex items-center justify-center gap-2 rounded-lg font-medium transition-colors disabled:opacity-50',
    small ? 'min-h-9 px-3 text-sm' : 'min-h-11 px-4 text-sm',
    buttonStyles[variant],
  );

type ButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & { variant?: Variant; small?: boolean; busy?: boolean };

export function Button({ variant = 'primary', small, busy, className, children, disabled, type = 'button', ...props }: ButtonProps) {
  return (
    <button type={type} className={cx(buttonClass(variant, small), className)} disabled={disabled || busy} aria-busy={busy} {...props}>
      {busy && <Loader2 aria-hidden className="size-4 animate-spin" />}
      {children}
    </button>
  );
}

export function ButtonLink({ variant = 'primary', small, className, ...props }: LinkProps & { variant?: Variant; small?: boolean }) {
  return <Link className={cx(buttonClass(variant, small), className)} {...props} />;
}

// ----- form fields -----

const control =
  'w-full rounded-lg border border-line bg-white px-3 text-base text-ink placeholder:text-muted/70 aria-[invalid=true]:border-danger disabled:bg-canvas disabled:text-muted';

type FieldProps = { label: string; error?: string; hint?: string; hideLabel?: boolean; className?: string };

function Field({ id, label, error, hint, hideLabel, className, children }: FieldProps & { id: string; children: ReactNode }) {
  return (
    <div className={cx('flex flex-col gap-1.5', className)}>
      <label htmlFor={id} className={cx('text-sm font-medium text-navy', hideLabel && 'sr-only')}>{label}</label>
      {children}
      {hint && !error && <p id={`${id}-hint`} className="text-sm text-muted">{hint}</p>}
      {error && <p id={`${id}-error`} className="text-sm text-danger">{error}</p>}
    </div>
  );
}

const describedBy = (id: string, error?: string, hint?: string) => (error ? `${id}-error` : hint ? `${id}-hint` : undefined);

export function Input({ label, error, hint, hideLabel, className, ref, ...props }:
  FieldProps & InputHTMLAttributes<HTMLInputElement> & { ref?: Ref<HTMLInputElement> }) {
  const id = useId();
  return (
    <Field {...{ id, label, error, hint, hideLabel, className }}>
      <input id={id} ref={ref} className={cx(control, 'min-h-11')} aria-invalid={!!error} aria-describedby={describedBy(id, error, hint)} {...props} />
    </Field>
  );
}

export function Textarea({ label, error, hint, hideLabel, className, ref, ...props }:
  FieldProps & TextareaHTMLAttributes<HTMLTextAreaElement> & { ref?: Ref<HTMLTextAreaElement> }) {
  const id = useId();
  return (
    <Field {...{ id, label, error, hint, hideLabel, className }}>
      <textarea id={id} ref={ref} rows={4} className={cx(control, 'py-2')} aria-invalid={!!error} aria-describedby={describedBy(id, error, hint)} {...props} />
    </Field>
  );
}

export function Select({ label, error, hint, hideLabel, className, children, ref, ...props }:
  FieldProps & SelectHTMLAttributes<HTMLSelectElement> & { ref?: Ref<HTMLSelectElement> }) {
  const id = useId();
  return (
    <Field {...{ id, label, error, hint, hideLabel, className }}>
      <select id={id} ref={ref} className={cx(control, 'min-h-11')} aria-invalid={!!error} aria-describedby={describedBy(id, error, hint)} {...props}>
        {children}
      </select>
    </Field>
  );
}

export function Checkbox({ label, ref, ...props }: { label: ReactNode; ref?: Ref<HTMLInputElement> } & InputHTMLAttributes<HTMLInputElement>) {
  return (
    <label className="flex min-h-8 items-center gap-2.5 text-sm">
      <input ref={ref} type="checkbox" className="size-4.5 accent-navy" {...props} />
      <span>{label}</span>
    </label>
  );
}

// ----- surfaces -----

export function Card({ className, children, ...props }: { className?: string; children: ReactNode } & React.HTMLAttributes<HTMLElement>) {
  return (
    <section className={cx('rounded-xl border border-line bg-white p-5 shadow-card', className)} {...props}>
      {children}
    </section>
  );
}

export function SectionTitle({ children, action }: { children: ReactNode; action?: ReactNode }) {
  return (
    <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
      <h2 className="text-lg font-semibold">{children}</h2>
      {action}
    </div>
  );
}

export type Crumb = { label: string; to?: string };

export function PageHeader({ title, description, actions, breadcrumbs }: {
  title: string; description?: ReactNode; actions?: ReactNode; breadcrumbs?: Crumb[];
}) {
  useDocumentTitle(title);
  return (
    <header className="mb-6">
      {breadcrumbs && (
        <nav aria-label="Breadcrumb" className="mb-2">
          <ol className="flex flex-wrap items-center gap-1 text-sm text-muted">
            {breadcrumbs.map((crumb, i) => (
              <li key={`${crumb.label}-${i}`} className="flex items-center gap-1">
                {i > 0 && <ChevronRight aria-hidden className="size-3.5" />}
                {crumb.to ? <Link to={crumb.to} className="text-blue hover:underline">{crumb.label}</Link> : <span aria-current="page">{crumb.label}</span>}
              </li>
            ))}
          </ol>
        </nav>
      )}
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="min-w-0">
          <h1 className="text-2xl font-bold tracking-tight">{title}</h1>
          {description && <p className="mt-1 max-w-2xl text-muted">{description}</p>}
        </div>
        {actions && <div className="flex flex-wrap gap-2">{actions}</div>}
      </div>
    </header>
  );
}

const tones = {
  neutral: 'bg-navy/8 text-navy',
  info: 'bg-blue/10 text-blue',
  success: 'bg-success/10 text-success',
  warning: 'bg-warning/10 text-warning',
  danger: 'bg-danger/10 text-danger',
};
export type Tone = keyof typeof tones;

export function Badge({ tone = 'neutral', children }: { tone?: Tone; children: ReactNode }) {
  return <span className={cx('inline-flex items-center rounded-full px-2.5 py-0.5 text-sm font-medium whitespace-nowrap', tones[tone])}>{children}</span>;
}

const statusTones: Record<string, Tone> = {
  Published: 'success', Completed: 'success', Approved: 'info', Submitted: 'warning', UnderReview: 'warning',
  Rejected: 'danger', Expired: 'warning', InProgress: 'info',
};

/** Workflow status, always written out as well as coloured. */
export function StatusBadge({ status }: { status: string }) {
  return <Badge tone={statusTones[status] ?? 'neutral'}>{humanize(status)}</Badge>;
}

export function ProgressBar({ value, max, label }: { value: number; max: number; label: string }) {
  const share = max > 0 ? Math.min(100, (value / max) * 100) : 0;
  return (
    <div role="progressbar" aria-label={label} aria-valuenow={value} aria-valuemin={0} aria-valuemax={max}
      className="h-2 overflow-hidden rounded-full bg-navy/10">
      <div className="h-full rounded-full bg-teal transition-[width]" style={{ width: `${share}%` }} />
    </div>
  );
}

// ----- states -----

export function Loading({ label = 'Loading', rows = 3 }: { label?: string; rows?: number }) {
  return (
    <div role="status" className="flex flex-col gap-3 py-2">
      <span className="sr-only">{label}…</span>
      {Array.from({ length: rows }, (_, i) => (
        <div key={i} className="h-16 animate-pulse rounded-xl bg-navy/6" />
      ))}
    </div>
  );
}

export function EmptyState({ title, children, action }: { title: string; children?: ReactNode; action?: ReactNode }) {
  return (
    <div className="flex flex-col items-center gap-2 rounded-xl border border-dashed border-line bg-white px-6 py-10 text-center">
      <Inbox aria-hidden className="size-8 text-muted" />
      <p className="font-semibold text-navy">{title}</p>
      {children && <p className="max-w-md text-sm text-muted">{children}</p>}
      {action}
    </div>
  );
}

export function ErrorState({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  const traceId = error instanceof ApiError ? error.traceId : undefined;
  const notFound = error instanceof ApiError && error.status === 404;
  return (
    <div role="alert" className="flex flex-col items-center gap-2 rounded-xl border border-danger/30 bg-white px-6 py-10 text-center">
      <CircleAlert aria-hidden className="size-8 text-danger" />
      <p className="font-semibold text-navy">{notFound ? 'Not found' : 'Something went wrong'}</p>
      <p className="max-w-md text-sm text-muted">{describeError(error)}</p>
      {traceId && <p className="text-sm break-all text-muted">Reference: {traceId}</p>}
      {onRetry && !notFound && <Button variant="secondary" small onClick={onRetry}>Try again</Button>}
    </div>
  );
}

type QueryLike<T> = { data: T | undefined; error: unknown; isPending: boolean; refetch: () => unknown };

/** Renders the loading, error and content states of a request in one place. */
export function QueryView<T>({ query, children, rows }: { query: QueryLike<T>; children: (data: T) => ReactNode; rows?: number }) {
  if (query.data !== undefined) return <>{children(query.data)}</>;
  if (query.isPending) return <Loading rows={rows} />;
  return <ErrorState error={query.error} onRetry={() => void query.refetch()} />;
}

export function FormError({ error }: { error: unknown }) {
  if (!error) return null;
  return <p role="alert" className="rounded-lg border border-danger/30 bg-danger/5 px-3 py-2 text-sm text-danger">{describeError(error)}</p>;
}

// ----- tables and paging -----

/** A table whose rows become labelled blocks on narrow screens. */
export function DataTable<T>({ caption, columns, rows, rowKey }: {
  caption: string;
  columns: { header: string; cell: (row: T) => ReactNode; className?: string }[];
  rows: T[];
  rowKey: (row: T) => string;
}) {
  return (
    <div className="overflow-x-auto rounded-xl border border-line bg-white shadow-card">
      <table className="w-full text-left text-sm max-md:block">
        <caption className="sr-only">{caption}</caption>
        <thead className="border-b border-line bg-canvas max-md:sr-only">
          <tr>{columns.map((c) => <th key={c.header} scope="col" className="px-4 py-3 font-semibold text-navy">{c.header}</th>)}</tr>
        </thead>
        <tbody className="max-md:block">
          {rows.map((row) => (
            <tr key={rowKey(row)} className="border-b border-line last:border-0 max-md:block max-md:py-2">
              {columns.map((c) => (
                <td key={c.header} data-label={c.header}
                  className={cx('px-4 py-3 align-middle max-md:flex max-md:items-center max-md:justify-between max-md:gap-4 max-md:py-1.5 max-md:before:font-semibold max-md:before:text-muted max-md:before:content-[attr(data-label)]', c.className)}>
                  <div className="min-w-0">{c.cell(row)}</div>
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function Pagination({ page, totalPages, total, onPage }: { page: number; totalPages: number; total: number; onPage: (p: number) => void }) {
  if (totalPages <= 1) return null;
  return (
    <nav aria-label="Pagination" className="mt-4 flex flex-wrap items-center justify-between gap-3">
      <p className="text-sm text-muted">Page {page} of {totalPages} · {total} items</p>
      <div className="flex gap-2">
        <Button variant="secondary" small disabled={page <= 1} onClick={() => onPage(page - 1)}>Previous</Button>
        <Button variant="secondary" small disabled={page >= totalPages} onClick={() => onPage(page + 1)}>Next</Button>
      </div>
    </nav>
  );
}

// ----- dialog -----

/** Modal built on the native dialog element, which traps focus and closes on Escape. */
export function Dialog({ title, open, onClose, children, wide }: {
  title: string; open: boolean; onClose: () => void; children: ReactNode; wide?: boolean;
}) {
  const ref = useRef<HTMLDialogElement>(null);
  const titleId = useId();

  useEffect(() => {
    const dialog = ref.current;
    if (!open || !dialog) return;
    const opener = document.activeElement as HTMLElement | null;
    if (!dialog.open) dialog.showModal();
    return () => {
      dialog.close();
      opener?.focus();
    };
  }, [open]);

  if (!open) return null;
  return (
    <dialog ref={ref} aria-labelledby={titleId} onCancel={(e) => { e.preventDefault(); onClose(); }}
      className={cx('m-auto max-h-[90dvh] w-[calc(100%-2rem)] rounded-xl border border-line bg-white p-0 text-ink shadow-overlay backdrop:bg-navy/40', wide ? 'max-w-3xl' : 'max-w-lg')}>
      <div className="flex items-center justify-between gap-4 border-b border-line px-5 py-3">
        <h2 id={titleId} className="text-lg font-semibold">{title}</h2>
        <button type="button" onClick={onClose} aria-label="Close" className="rounded-lg p-2 text-muted hover:bg-canvas"><X className="size-5" /></button>
      </div>
      <div className="p-5">{children}</div>
    </dialog>
  );
}

export function ConfirmDialog({ open, title, message, confirmLabel, busy, onConfirm, onClose }: {
  open: boolean; title: string; message: ReactNode; confirmLabel: string; busy?: boolean; onConfirm: () => void; onClose: () => void;
}) {
  return (
    <Dialog open={open} title={title} onClose={onClose}>
      <p className="text-muted">{message}</p>
      <div className="mt-5 flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>Cancel</Button>
        <Button variant="danger" busy={busy} onClick={onConfirm}>{confirmLabel}</Button>
      </div>
    </Dialog>
  );
}

export function Tabs<T extends string>({ tabs, value, onChange, label }: {
  tabs: { id: T; label: string }[]; value: T; onChange: (id: T) => void; label: string;
}) {
  return (
    <div role="group" aria-label={label} className="mb-4 flex gap-1 overflow-x-auto border-b border-line">
      {tabs.map((tab) => (
        <button key={tab.id} type="button" aria-pressed={tab.id === value} onClick={() => onChange(tab.id)}
          className={cx('min-h-11 shrink-0 border-b-2 px-4 text-sm font-medium', tab.id === value ? 'border-teal text-navy' : 'border-transparent text-muted hover:text-navy')}>
          {tab.label}
        </button>
      ))}
    </div>
  );
}

export function EducationalNotice() {
  return (
    <p className="mt-8 border-t border-line pt-4 text-sm text-muted">
      MedGraph is for education only. It does not diagnose, recommend treatment or replace clinical judgement.
    </p>
  );
}

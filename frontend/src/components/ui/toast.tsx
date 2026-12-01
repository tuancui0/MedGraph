import { CheckCircle2, CircleAlert, X } from 'lucide-react';
import { create } from 'zustand';

type Toast = { id: number; kind: 'success' | 'error'; message: string };

const useToasts = create<{ items: Toast[]; remove: (id: number) => void }>((set) => ({
  items: [],
  remove: (id) => set((s) => ({ items: s.items.filter((t) => t.id !== id) })),
}));

let nextId = 0;

function push(kind: Toast['kind'], message: string) {
  const id = ++nextId;
  useToasts.setState((s) => ({ items: [...s.items.slice(-2), { id, kind, message }] }));
  // Errors stay until dismissed so they can be read.
  if (kind === 'success') setTimeout(() => useToasts.getState().remove(id), 4000);
}

export const toast = {
  success: (message: string) => push('success', message),
  error: (message: string) => push('error', message),
};

export function Toaster() {
  const { items, remove } = useToasts();
  return (
    <div aria-live="polite" className="pointer-events-none fixed inset-x-4 bottom-4 z-50 flex flex-col items-end gap-2">
      {items.map((t) => (
        <div
          key={t.id}
          role={t.kind === 'error' ? 'alert' : 'status'}
          className="pointer-events-auto flex w-full max-w-md items-start gap-3 rounded-xl border border-line bg-white p-4 shadow-overlay"
        >
          {t.kind === 'error' ? (
            <CircleAlert aria-hidden className="mt-0.5 size-5 shrink-0 text-danger" />
          ) : (
            <CheckCircle2 aria-hidden className="mt-0.5 size-5 shrink-0 text-success" />
          )}
          <p className="flex-1 text-sm">{t.message}</p>
          <button type="button" onClick={() => remove(t.id)} aria-label="Dismiss" className="text-muted">
            <X className="size-4" />
          </button>
        </div>
      ))}
    </div>
  );
}

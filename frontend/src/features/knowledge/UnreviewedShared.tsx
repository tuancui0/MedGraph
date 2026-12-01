import { TriangleAlert } from 'lucide-react';
import { EmptyState, QueryView } from '../../components/ui';
import { useUnreviewedAccess } from './unreviewedAccess';

export function Warning() {
  return (
    <div role="note" className="mb-5 flex gap-3 rounded-xl border-2 border-danger bg-white p-4">
      <TriangleAlert aria-hidden className="size-6 shrink-0 text-danger" />
      <div>
        <p className="font-semibold text-danger">Not medically reviewed — may be AI-written and may contain errors.</p>
        <p lang="vi" className="text-sm">Nội dung chưa được kiểm duyệt y khoa, có thể do AI soạn và có sai sót. Hãy đối chiếu nguồn; không dùng để thực hành trên người bệnh.</p>
      </div>
    </div>
  );
}

export function WhenEnabled({ children }: { children: React.ReactNode }) {
  const access = useUnreviewedAccess();
  return (
    <QueryView query={access}>
      {({ enabled }) => enabled ? children : (
        <EmptyState title="Unreviewed material is switched off">An administrator has not made it available.</EmptyState>
      )}
    </QueryView>
  );
}

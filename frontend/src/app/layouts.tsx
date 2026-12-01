import {
  BarChart3, BookOpen, ClipboardCheck, FileQuestion, GraduationCap, Home, Library, LogOut, Menu, Network,
  ScrollText, Search, Share2, ShieldCheck, TriangleAlert, Users, Waypoints, X, type LucideIcon,
} from 'lucide-react';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, NavLink, Navigate, Outlet, ScrollRestoration, useLocation, useNavigate } from 'react-router';
import { api } from '../api/client';
import { Loading } from '../components/ui';
import { useUnreviewedAccess } from '../features/knowledge/unreviewedAccess';
import { usePermissions, useUser } from '../lib/auth';
import { cx } from '../lib/utils';
import { useSessionRestore } from './guards';

function Logo() {
  return (
    <Link to="/" className="flex shrink-0 items-center gap-2 text-lg font-bold text-white">
      <Waypoints aria-hidden className="size-6 text-teal-soft" />
      MedGraph
    </Link>
  );
}

export function AuthLayout() {
  const status = useSessionRestore();
  const location = useLocation();
  const from = (location.state as { from?: string } | null)?.from;
  if (status === 'signedIn') return <Navigate to={from?.startsWith('/') ? from : '/'} replace />;
  return (
    <div className="flex min-h-dvh flex-col">
      <header className="bg-navy px-5 py-4"><Logo /></header>
      <main className="flex flex-1 items-start justify-center px-4 py-10">
        <div className="w-full max-w-md">
          {status === 'loading' ? <Loading rows={2} /> : <Outlet />}
          <p className="mt-6 text-center text-sm text-muted">
            Learn medical knowledge through connections. For education only, not for diagnosis or treatment.
          </p>
        </div>
      </main>
    </div>
  );
}

type NavItem = { to: string; label: string; icon: LucideIcon };

const learn: NavItem[] = [
  { to: '/', label: 'Dashboard', icon: Home },
  { to: '/specialties', label: 'Specialties', icon: GraduationCap },
  { to: '/knowledge', label: 'Library', icon: Library },
  { to: '/graph', label: 'Knowledge graph', icon: Network },
  { to: '/quizzes', label: 'Quizzes', icon: FileQuestion },
  { to: '/progress', label: 'Progress', icon: BarChart3 },
];

const author: NavItem[] = [
  { to: '/manage/knowledge', label: 'Knowledge', icon: BookOpen },
  { to: '/manage/relations', label: 'Relationships', icon: Share2 },
  { to: '/manage/references', label: 'References', icon: ScrollText },
  { to: '/manage/quizzes', label: 'Quiz editor', icon: ClipboardCheck },
  { to: '/manage/specialties', label: 'Structure', icon: GraduationCap },
];

const admin: NavItem[] = [
  { to: '/admin', label: 'Overview', icon: ShieldCheck },
  { to: '/admin/users', label: 'Users', icon: Users },
  { to: '/admin/audit', label: 'Audit log', icon: ScrollText },
];

function NavSection({ title, items }: { title: string; items: NavItem[] }) {
  return (
    <div>
      <p className="px-3 pb-1 text-sm font-semibold text-muted">{title}</p>
      <ul className="flex flex-col gap-0.5">
        {items.map((item) => (
          <li key={item.to}>
            <NavLink to={item.to} end={item.to === '/' || item.to === '/admin'}
              className={({ isActive }) => cx('flex min-h-11 items-center gap-3 rounded-lg px-3 text-sm font-medium',
                isActive ? 'bg-blue/10 text-blue' : 'text-ink hover:bg-canvas')}>
              <item.icon aria-hidden className="size-4.5" />
              {item.label}
            </NavLink>
          </li>
        ))}
      </ul>
    </div>
  );
}

function Navigation() {
  const { isAuthor, isReviewer, isAdmin } = usePermissions();
  const unreviewed = useUnreviewedAccess().data?.enabled;
  return (
    <nav aria-label="Main" className="flex flex-col gap-5 p-3">
      <NavSection title="Learn"
        items={unreviewed ? [...learn, { to: '/unreviewed', label: 'Unreviewed material', icon: TriangleAlert }] : learn} />
      {isAuthor && (
        <NavSection title="Manage"
          items={isReviewer ? [...author, { to: '/review', label: 'Review queue', icon: ClipboardCheck }] : author} />
      )}
      {isAdmin && <NavSection title="Administration" items={admin} />}
    </nav>
  );
}

export function AppLayout() {
  const user = useUser();
  const navigate = useNavigate();
  const location = useLocation();
  const [menuOpen, setMenuOpen] = useState(false);
  const [term, setTerm] = useState('');
  const main = useRef<HTMLElement>(null);

  useEffect(() => setMenuOpen(false), [location.pathname]);
  useEffect(() => {
    if (!menuOpen) return;
    const close = (e: KeyboardEvent) => e.key === 'Escape' && setMenuOpen(false);
    window.addEventListener('keydown', close);
    return () => window.removeEventListener('keydown', close);
  }, [menuOpen]);

  async function signOut() {
    // The local session is dropped even if the server cannot be reached.
    await api.POST('/api/v1/auth/logout', { headers: { 'X-MedGraph-Client': 'web' } }).catch(() => undefined);
    // A full load drops everything held in memory, and the next person starts at their own dashboard.
    window.location.assign('/login');
  }

  function search(event: FormEvent) {
    event.preventDefault();
    navigate(`/knowledge${term.trim() ? `?q=${encodeURIComponent(term.trim())}` : ''}`);
  }

  return (
    <div className="min-h-dvh">
      <a href="#content" onClick={(e) => { e.preventDefault(); main.current?.focus(); }}
        className="sr-only rounded-lg bg-white px-4 py-2 text-navy focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50">
        Skip to content
      </a>
      <header className="sticky top-0 z-30 flex h-16 items-center gap-3 bg-navy px-4">
        <button type="button" className="rounded-lg p-2 text-white xl:hidden" onClick={() => setMenuOpen(!menuOpen)}
          aria-expanded={menuOpen} aria-controls="mobile-menu" aria-label="Menu">
          {menuOpen ? <X /> : <Menu />}
        </button>
        <Logo />
        <form role="search" onSubmit={search} className="mx-auto hidden w-full max-w-md items-center md:flex">
          <label htmlFor="global-search" className="sr-only">Search the library</label>
          <input id="global-search" value={term} onChange={(e) => setTerm(e.target.value)} placeholder="Search the library"
            className="min-h-10 w-full rounded-l-lg border-0 bg-white px-3 text-sm" />
          <button type="submit" aria-label="Search" className="min-h-10 rounded-r-lg bg-teal px-3 text-white"><Search className="size-4.5" /></button>
        </form>
        <div className="ml-auto flex min-w-0 items-center gap-1 md:ml-0">
          <Link to="/profile" className="min-w-0 max-w-40 truncate rounded-lg px-3 py-2 text-sm font-medium text-white hover:bg-white/10">
            {user?.displayName}
          </Link>
          <button type="button" onClick={signOut} aria-label="Sign out" title="Sign out" className="shrink-0 rounded-lg p-2 text-white hover:bg-white/10">
            <LogOut className="size-5" />
          </button>
        </div>
      </header>

      <div className="flex">
        <aside className="sticky top-16 hidden h-[calc(100dvh-4rem)] w-60 shrink-0 overflow-y-auto border-r border-line bg-white xl:block">
          <Navigation />
        </aside>
        {menuOpen && (
          <div className="fixed inset-0 top-16 z-20 xl:hidden">
            <button type="button" aria-label="Close menu" tabIndex={-1} className="absolute inset-0 bg-navy/40" onClick={() => setMenuOpen(false)} />
            <div id="mobile-menu" className="relative h-full w-72 max-w-[85vw] overflow-y-auto bg-white shadow-overlay">
              <Navigation />
            </div>
          </div>
        )}
        <main id="content" ref={main} tabIndex={-1} className="min-w-0 flex-1 px-4 py-6 focus:outline-none md:px-8">
          <div className="mx-auto max-w-7xl"><Outlet /></div>
        </main>
      </div>
      <ScrollRestoration />
    </div>
  );
}

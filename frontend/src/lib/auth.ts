import { create } from 'zustand';
import type { Session, User } from '../api/types';

type AuthState = {
  /** 'loading' until the first attempt to restore a session has finished. */
  status: 'loading' | 'signedIn' | 'signedOut' | 'unavailable';
  /** Held in memory only; a reload restores it through the refresh cookie. */
  session: Session | null;
  setSession: (session: Session | null) => void;
  setUnavailable: () => void;
  setUser: (user: User) => void;
};

export const useAuth = create<AuthState>((set) => ({
  status: 'loading',
  session: null,
  setSession: (session) => set({ session, status: session ? 'signedIn' : 'signedOut' }),
  setUnavailable: () => set({ status: 'unavailable' }),
  setUser: (user) => set((state) => (state.session ? { session: { ...state.session, user } } : state)),
}));

export type Permissions = { isAuthor: boolean; isAdmin: boolean; isReviewer: boolean };

/** Used only to decide what to show. The server enforces every permission itself. */
export function permissionsOf(user: User | undefined): Permissions {
  const roles = user?.roles ?? [];
  const isAdmin = roles.includes('Admin');
  const isAuthor = isAdmin || roles.includes('Teacher');
  return { isAdmin, isAuthor, isReviewer: isAuthor && (user?.isMedicalReviewer ?? false) };
}

export const useUser = () => useAuth((s) => s.session?.user);

export function usePermissions(): Permissions {
  return permissionsOf(useUser());
}

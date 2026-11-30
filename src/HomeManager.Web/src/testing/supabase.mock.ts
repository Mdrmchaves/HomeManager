import { vi } from 'vitest';
import { BehaviorSubject } from 'rxjs';
import type { User } from '@supabase/supabase-js';

/** Fake Supabase session (only the fields the app reads). */
export const TEST_ACCESS_TOKEN = 'test-access-token';
export const TEST_USER = { id: 'user-1', email: 'user@test.invalid' } as User;

/**
 * Mock of every public member of SupabaseService, as vi.fn().
 * Provide with: `{ provide: SupabaseService, useValue: createSupabaseMock() }`.
 * `currentUser$` is backed by a real BehaviorSubject (`user$`); use `user$.next(...)` to change it.
 */
export function createSupabaseMock(opts: { session?: boolean } = {}) {
  const session = opts.session ?? true;
  const user = session ? TEST_USER : null;
  const user$ = new BehaviorSubject<User | null>(user);
  const fakeSession = session ? { access_token: TEST_ACCESS_TOKEN, user: TEST_USER } : null;
  return {
    user$,
    currentUser$: user$.asObservable(),
    signUp: vi.fn().mockResolvedValue({}),
    signIn: vi.fn().mockResolvedValue({}),
    signOut: vi.fn().mockResolvedValue(undefined),
    resetPasswordForEmail: vi.fn().mockResolvedValue(undefined),
    updatePassword: vi.fn().mockResolvedValue(undefined),
    getSession: vi.fn().mockResolvedValue(fakeSession),
    getAccessToken: vi.fn().mockResolvedValue(session ? TEST_ACCESS_TOKEN : null),
    getCurrentUser: vi.fn().mockReturnValue(user),
    uploadItemPhoto: vi.fn().mockResolvedValue('household-1/photo.jpg'),
    createSignedUrls: vi.fn().mockResolvedValue({}),
    deleteItemPhoto: vi.fn().mockResolvedValue(undefined),
  };
}

export type SupabaseMock = ReturnType<typeof createSupabaseMock>;

/** Logged-in variant (session + token + user). */
export const createSupabaseMockWithSession = () => createSupabaseMock({ session: true });
/** Logged-out variant (getSession -> null, getAccessToken -> null, getCurrentUser -> null). */
export const createSupabaseMockNoSession = () => createSupabaseMock({ session: false });

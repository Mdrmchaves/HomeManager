import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, provideRouter } from '@angular/router';
import { CanActivateFn } from '@angular/router';
import { SupabaseService } from '../services/supabase.service';
import { createSupabaseMock, SupabaseMock } from '../../../testing';
import { authGuard } from './auth.guard';

describe('authGuard', () => {
  let supabase: SupabaseMock;
  let router: Router;
  let navigate: ReturnType<typeof vi.spyOn>;

  const route = {} as ActivatedRouteSnapshot;
  const state = { url: '/finance' } as RouterStateSnapshot;

  const run = () => TestBed.runInInjectionContext(() => (authGuard as CanActivateFn)(route, state));

  function setup(session: boolean) {
    supabase = createSupabaseMock({ session });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: SupabaseService, useValue: supabase }],
    });
    router = TestBed.inject(Router);
    navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
  }

  it('redirects to /login and blocks navigation when there is no session', async () => {
    setup(false);

    const result = await run();

    expect(result).toBe(false);
    expect(navigate).toHaveBeenCalledTimes(1);
    expect(navigate).toHaveBeenCalledWith(['/login']);
  });

  it('allows navigation without redirecting when there is a session', async () => {
    setup(true);

    const result = await run();

    expect(result).toBe(true);
    expect(navigate).not.toHaveBeenCalled();
  });

  it('reads the session from SupabaseService.getSession', async () => {
    setup(true);

    await run();

    expect(supabase.getSession).toHaveBeenCalledTimes(1);
  });
});

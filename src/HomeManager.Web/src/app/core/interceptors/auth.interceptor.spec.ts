import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { SupabaseService } from '../services/supabase.service';
import { createSupabaseMock, SupabaseMock, TEST_ACCESS_TOKEN } from '../../../testing';
import { authInterceptor } from './auth.interceptor';

// The interceptor reads the token asynchronously (from(promise)), so the request leaves
// after a macrotask. Waiting one tick lets it reach HttpTestingController.
const tick = () => new Promise<void>(resolve => setTimeout(resolve, 0));

describe('authInterceptor', () => {
  let supabase: SupabaseMock;
  let client: HttpClient;
  let http: HttpTestingController;

  function setup(session: boolean) {
    supabase = createSupabaseMock({ session });
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: SupabaseService, useValue: supabase },
      ],
    });
    client = TestBed.inject(HttpClient);
    http = TestBed.inject(HttpTestingController);
  }

  afterEach(() => http.verify());

  it('adds a Bearer token to /api/ requests when there is a session', async () => {
    setup(true);
    client.get('/api/finance/accounts').subscribe();
    await tick();

    const req = http.expectOne('/api/finance/accounts');
    expect(req.request.headers.get('Authorization')).toBe(`Bearer ${TEST_ACCESS_TOKEN}`);
    req.flush({});
  });

  it('adds the token to POST, PUT and DELETE to /api/ as well', async () => {
    setup(true);
    client.post('/api/finance/transactions', {}).subscribe();
    client.put('/api/finance/budget', {}).subscribe();
    client.delete('/api/finance/transactions/1').subscribe();
    await tick();

    for (const url of ['/api/finance/transactions', '/api/finance/budget', '/api/finance/transactions/1']) {
      const req = http.expectOne(url);
      expect(req.request.headers.get('Authorization')).toBe(`Bearer ${TEST_ACCESS_TOKEN}`);
      req.flush({});
    }
  });

  it('sends /api/ requests without Authorization when there is no session', async () => {
    setup(false);
    client.get('/api/finance/accounts').subscribe();
    await tick();

    const req = http.expectOne('/api/finance/accounts');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({});
  });

  it('does not touch requests whose URL has no /api/ segment, and does not read the token', async () => {
    setup(true);
    client.get('https://example.test/external/data').subscribe();
    await tick();

    const req = http.expectOne('https://example.test/external/data');
    expect(req.request.headers.has('Authorization')).toBe(false);
    expect(supabase.getAccessToken).not.toHaveBeenCalled();
    req.flush({});
  });

  it('leaves an absolute API URL without an /api/ segment unauthenticated (current rule)', async () => {
    // BUG?: the rule is a substring test on '/api/'. A base URL without that segment
    // (e.g. https://api.example.com) leaves every API call unauthenticated, with no error.
    setup(true);
    client.get('https://api.example.com/finance/accounts').subscribe();
    await tick();

    const req = http.expectOne('https://api.example.com/finance/accounts');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({});
  });

  it('propagates an error from the token lookup and sends no request', async () => {
    setup(true);
    supabase.getAccessToken.mockRejectedValueOnce(new Error('storage unavailable'));
    let error: Error | undefined;
    client.get('/api/finance/accounts').subscribe({ error: e => (error = e) });
    await tick();

    expect(error?.message).toBe('storage unavailable');
    http.expectNone('/api/finance/accounts');
  });
});

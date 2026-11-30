import { TestBed } from '@angular/core/testing';
import { createClient } from '@supabase/supabase-js';
import { SupabaseService } from './supabase.service';

// No network: the Supabase client is replaced by an in-memory fake before the service is imported.
const fake = vi.hoisted(() => {
  const auth = {
    getSession: vi.fn(),
    onAuthStateChange: vi.fn(),
    signUp: vi.fn(),
    signInWithPassword: vi.fn(),
    signOut: vi.fn(),
    resetPasswordForEmail: vi.fn(),
    updateUser: vi.fn(),
  };
  const bucket = {
    upload: vi.fn(),
    createSignedUrls: vi.fn(),
    remove: vi.fn(),
  };
  const storage = { from: vi.fn(() => bucket) };
  return { auth, bucket, storage, client: { auth, storage } };
});

vi.mock('@supabase/supabase-js', () => ({
  createClient: vi.fn(() => fake.client),
}));

const USER = { id: 'user-1', email: 'u@test.invalid' };
const SESSION = { access_token: 'tok-123', user: USER };

describe('SupabaseService', () => {
  let service: SupabaseService;

  /** Lets the constructor's loadSession() promise settle. */
  const settle = () => new Promise<void>(resolve => setTimeout(resolve, 0));

  beforeEach(() => {
    vi.clearAllMocks();
    fake.auth.getSession.mockResolvedValue({ data: { session: SESSION } });
    fake.auth.onAuthStateChange.mockReturnValue({ data: { subscription: {} } });
    fake.auth.signUp.mockResolvedValue({ data: { user: USER }, error: null });
    fake.auth.signInWithPassword.mockResolvedValue({ data: { session: SESSION }, error: null });
    fake.auth.signOut.mockResolvedValue({ error: null });
    fake.auth.resetPasswordForEmail.mockResolvedValue({ error: null });
    fake.auth.updateUser.mockResolvedValue({ error: null });
    fake.bucket.upload.mockResolvedValue({ error: null });
    fake.bucket.createSignedUrls.mockResolvedValue({ data: [], error: null });
    fake.bucket.remove.mockResolvedValue({ error: null });
    TestBed.configureTestingModule({});
    service = TestBed.inject(SupabaseService);
  });

  afterEach(() => vi.restoreAllMocks());

  it('creates the client once, with the configured URL and anon key', () => {
    expect(createClient).toHaveBeenCalledTimes(1);
    expect(createClient).toHaveBeenCalledWith('', '');
  });

  it('loads the existing session into currentUser$ on construction', async () => {
    await settle();
    expect(fake.auth.getSession).toHaveBeenCalled();
    expect(service.getCurrentUser()).toEqual(USER);
  });

  it('keeps currentUser null when there is no stored session', async () => {
    fake.auth.getSession.mockResolvedValueOnce({ data: { session: null } });
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    const fresh = TestBed.inject(SupabaseService);
    await settle();
    expect(fresh.getCurrentUser()).toBeNull();
  });

  it('updates currentUser$ from onAuthStateChange events', () => {
    const callback = fake.auth.onAuthStateChange.mock.calls[0][0] as (e: string, s: unknown) => void;
    const seen: unknown[] = [];
    service.currentUser$.subscribe(u => seen.push(u));

    callback('SIGNED_OUT', null);
    callback('SIGNED_IN', SESSION);

    expect(seen.at(-2)).toBeNull();
    expect(seen.at(-1)).toEqual(USER);
  });

  it('signUp sends email, password and the name as user metadata', async () => {
    const data = await service.signUp('a@b.c', 'pw', 'Ana');

    expect(fake.auth.signUp).toHaveBeenCalledWith({
      email: 'a@b.c',
      password: 'pw',
      options: { data: { name: 'Ana' } },
    });
    expect(data).toEqual({ user: USER });
  });

  it('signUp rethrows the Supabase error', async () => {
    const err = new Error('taken');
    fake.auth.signUp.mockResolvedValueOnce({ data: null, error: err });
    await expect(service.signUp('a@b.c', 'pw', 'Ana')).rejects.toBe(err);
  });

  it('signIn calls signInWithPassword and returns the data', async () => {
    const data = await service.signIn('a@b.c', 'pw');
    expect(fake.auth.signInWithPassword).toHaveBeenCalledWith({ email: 'a@b.c', password: 'pw' });
    expect(data).toEqual({ session: SESSION });
  });

  it('signIn rejects with the Supabase error (wrong password)', async () => {
    const err = new Error('Invalid login credentials');
    fake.auth.signInWithPassword.mockResolvedValueOnce({ data: null, error: err });
    await expect(service.signIn('a@b.c', 'bad')).rejects.toBe(err);
  });

  it('signOut calls auth.signOut and rethrows errors', async () => {
    await service.signOut();
    expect(fake.auth.signOut).toHaveBeenCalledTimes(1);

    const err = new Error('network');
    fake.auth.signOut.mockResolvedValueOnce({ error: err });
    await expect(service.signOut()).rejects.toBe(err);
  });

  it('resetPasswordForEmail redirects to /update-password on the current origin', async () => {
    await service.resetPasswordForEmail('a@b.c');
    expect(fake.auth.resetPasswordForEmail).toHaveBeenCalledWith('a@b.c', {
      redirectTo: `${window.location.origin}/update-password`,
    });
  });

  it('updatePassword calls updateUser with the new password', async () => {
    await service.updatePassword('novaSenha');
    expect(fake.auth.updateUser).toHaveBeenCalledWith({ password: 'novaSenha' });
  });

  it('getSession returns the session from the client, or null', async () => {
    expect(await service.getSession()).toEqual(SESSION);
    fake.auth.getSession.mockResolvedValueOnce({ data: { session: null } });
    expect(await service.getSession()).toBeNull();
  });

  it('getAccessToken returns the access token, or null without a session', async () => {
    expect(await service.getAccessToken()).toBe('tok-123');
    fake.auth.getSession.mockResolvedValueOnce({ data: { session: null } });
    expect(await service.getAccessToken()).toBeNull();
  });

  it('uploadItemPhoto stores the file under <householdId>/<uuid>.<ext> and returns that path', async () => {
    vi.spyOn(crypto, 'randomUUID').mockReturnValue('uuid-1' as `${string}-${string}-${string}-${string}-${string}`);
    const file = new File(['x'], 'Foto.PNG', { type: 'image/png' });

    const path = await service.uploadItemPhoto(file, 'h1');

    expect(fake.storage.from).toHaveBeenCalledWith('item-photos');
    expect(fake.bucket.upload).toHaveBeenCalledWith('h1/uuid-1.png', file, {
      upsert: false,
      contentType: 'image/png',
    });
    expect(path).toBe('h1/uuid-1.png');
  });

  it('uploadItemPhoto omits contentType when the file has no MIME type', async () => {
    vi.spyOn(crypto, 'randomUUID').mockReturnValue('uuid-2' as `${string}-${string}-${string}-${string}-${string}`);
    const file = new File(['x'], 'foto.jpg');

    await service.uploadItemPhoto(file, 'h1');

    expect(fake.bucket.upload).toHaveBeenCalledWith('h1/uuid-2.jpg', file, {
      upsert: false,
      contentType: undefined,
    });
  });

  it('uploadItemPhoto uses the whole file name as extension when there is no dot', async () => {
    // BUG?: a file name without a dot (e.g. "foto") is used as-is for the extension, giving "<household>/<uuid>.foto".
    vi.spyOn(crypto, 'randomUUID').mockReturnValue('uuid-3' as `${string}-${string}-${string}-${string}-${string}`);
    const path = await service.uploadItemPhoto(new File(['x'], 'foto'), 'h1');
    expect(path).toBe('h1/uuid-3.foto');
  });

  it('uploadItemPhoto rethrows the storage error', async () => {
    const err = new Error('policy');
    fake.bucket.upload.mockResolvedValueOnce({ error: err });
    await expect(service.uploadItemPhoto(new File(['x'], 'a.jpg'), 'h1')).rejects.toBe(err);
  });

  it('createSignedUrls maps path to signedUrl and skips incomplete entries', async () => {
    fake.bucket.createSignedUrls.mockResolvedValueOnce({
      data: [
        { path: 'h1/a.jpg', signedUrl: 'https://s/a' },
        { path: 'h1/b.jpg', signedUrl: '' },
        { path: null, signedUrl: 'https://s/c' },
      ],
      error: null,
    });

    const urls = await service.createSignedUrls(['h1/a.jpg', 'h1/b.jpg']);

    expect(fake.bucket.createSignedUrls).toHaveBeenCalledWith(['h1/a.jpg', 'h1/b.jpg'], 3600);
    expect(urls).toEqual({ 'h1/a.jpg': 'https://s/a' });
  });

  it('createSignedUrls honours a custom expiry', async () => {
    await service.createSignedUrls(['h1/a.jpg'], 60);
    expect(fake.bucket.createSignedUrls).toHaveBeenCalledWith(['h1/a.jpg'], 60);
  });

  it('createSignedUrls returns {} when data is null', async () => {
    fake.bucket.createSignedUrls.mockResolvedValueOnce({ data: null, error: null });
    expect(await service.createSignedUrls([])).toEqual({});
  });

  it('createSignedUrls rethrows the storage error', async () => {
    const err = new Error('forbidden');
    fake.bucket.createSignedUrls.mockResolvedValueOnce({ data: null, error: err });
    await expect(service.createSignedUrls(['h1/a.jpg'])).rejects.toBe(err);
  });

  it('deleteItemPhoto removes the single given path from item-photos', async () => {
    await service.deleteItemPhoto('h1/a.jpg');
    expect(fake.storage.from).toHaveBeenCalledWith('item-photos');
    expect(fake.bucket.remove).toHaveBeenCalledWith(['h1/a.jpg']);
  });

  it('deleteItemPhoto rethrows the storage error', async () => {
    const err = new Error('gone');
    fake.bucket.remove.mockResolvedValueOnce({ error: err });
    await expect(service.deleteItemPhoto('h1/a.jpg')).rejects.toBe(err);
  });
});

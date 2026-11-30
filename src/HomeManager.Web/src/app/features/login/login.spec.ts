import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { LoginComponent } from './login';
import { SupabaseService } from '../../core/services/supabase.service';
import { createSupabaseMockNoSession, SupabaseMock } from '../../../testing';

describe('LoginComponent', () => {
  let fixture: ComponentFixture<LoginComponent>;
  let supabase: SupabaseMock;
  let navigate: ReturnType<typeof vi.spyOn>;

  const el = () => fixture.nativeElement as HTMLElement;
  const input = (id: string) => el().querySelector<HTMLInputElement>(`#${id}`)!;
  const submitButton = () => el().querySelector<HTMLButtonElement>('button[type="submit"]')!;
  const buttonByText = (text: string) =>
    Array.from(el().querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.trim() === text)!;

  /** ngModel registers and writes its values asynchronously; settle both before reading the DOM. */
  async function settle() {
    await fixture.whenStable();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  /** Types into a ngModel-bound input and waits for the form to settle. */
  async function type(id: string, value: string) {
    const field = input(id);
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await settle();
  }

  async function fillSignIn(email = 'maria@exemplo.pt', password = 'segredo123') {
    await type('email', email);
    await type('password', password);
  }

  beforeEach(async () => {
    supabase = createSupabaseMockNoSession();
    await TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [
        provideRouter([]),
        { provide: SupabaseService, useValue: supabase },
      ],
    }).compileComponents();

    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture = TestBed.createComponent(LoginComponent);
    fixture.detectChanges();
    await settle();
  });

  it('renders in sign-in mode with the submit button disabled while the form is empty', () => {
    expect(el().textContent).toContain('HomeManager');
    expect(input('name')).toBeNull();
    expect(submitButton().textContent?.trim()).toBe('Entrar');
    expect(submitButton().disabled).toBe(true);
  });

  it('signs in with the typed credentials and navigates to the dashboard', async () => {
    await fillSignIn();
    expect(submitButton().disabled).toBe(false);

    submitButton().click();
    await fixture.whenStable();

    expect(supabase.signIn).toHaveBeenCalledTimes(1);
    expect(supabase.signIn).toHaveBeenCalledWith('maria@exemplo.pt', 'segredo123');
    expect(navigate).toHaveBeenCalledWith(['/dashboard']);
    expect(el().querySelector('p.text-red-700')).toBeNull();
  });

  it('shows the error message when signIn rejects with an Error', async () => {
    supabase.signIn.mockRejectedValueOnce(new Error('Invalid login credentials'));
    await fillSignIn();

    submitButton().click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el().querySelector('p.text-red-700')?.textContent?.trim()).toBe('Invalid login credentials');
    expect(navigate).not.toHaveBeenCalled();
    expect(submitButton().disabled).toBe(false);
  });

  it('shows a generic message when signIn rejects with a non-Error value', async () => {
    supabase.signIn.mockRejectedValueOnce('boom');
    await fillSignIn();

    submitButton().click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el().querySelector('p.text-red-700')?.textContent?.trim()).toBe('Ocorreu um erro. Tente novamente.');
  });

  it('switching to sign-up shows the name field and signs up with name, email and password', async () => {
    buttonByText('Criar conta').click();
    await settle();
    expect(input('name')).toBeTruthy();

    await type('name', 'Maria');
    await fillSignIn();
    submitButton().click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(supabase.signUp).toHaveBeenCalledWith('maria@exemplo.pt', 'segredo123', 'Maria');
    expect(supabase.signIn).not.toHaveBeenCalled();
    expect(el().textContent).toContain('Confirme o seu email');
    expect(el().textContent).toContain('maria@exemplo.pt');
  });
});

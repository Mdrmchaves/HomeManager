import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ConfirmModalComponent } from './confirm-modal';

describe('ConfirmModalComponent', () => {
  let fixture: ComponentFixture<ConfirmModalComponent>;
  let component: ConfirmModalComponent;
  let confirmed: ReturnType<typeof vi.fn>;
  let cancelled: ReturnType<typeof vi.fn>;

  const buttonByText = (text: string): HTMLButtonElement =>
    Array.from((fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button'))
      .find(b => b.textContent?.trim() === text)!;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [ConfirmModalComponent] });
    fixture = TestBed.createComponent(ConfirmModalComponent);
    component = fixture.componentInstance;
    confirmed = vi.fn();
    cancelled = vi.fn();
    component.confirmed.subscribe(confirmed);
    component.cancelled.subscribe(cancelled);
    fixture.detectChanges();
  });

  it('renders with default labels and no title heading when title is empty', () => {
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('h3')).toBeNull();
    expect(buttonByText('Cancelar')).toBeTruthy();
    expect(buttonByText('Confirmar')).toBeTruthy();
  });

  it('renders title, message and custom labels from inputs', () => {
    fixture.componentRef.setInput('title', 'Apagar item');
    fixture.componentRef.setInput('message', 'Tens a certeza?');
    fixture.componentRef.setInput('confirmLabel', 'Sim, apagar');
    fixture.componentRef.setInput('cancelLabel', 'Não');
    fixture.detectChanges();

    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('h3')?.textContent?.trim()).toBe('Apagar item');
    expect(root.querySelector('p')?.textContent?.trim()).toBe('Tens a certeza?');
    expect(buttonByText('Sim, apagar')).toBeTruthy();
    expect(buttonByText('Não')).toBeTruthy();
  });

  it('clicking confirm emits confirmed once and does not emit cancelled', () => {
    buttonByText('Confirmar').click();

    expect(confirmed).toHaveBeenCalledTimes(1);
    expect(cancelled).not.toHaveBeenCalled();
  });

  it('clicking cancel emits cancelled and does not emit confirmed', () => {
    buttonByText('Cancelar').click();

    expect(cancelled).toHaveBeenCalledTimes(1);
    expect(confirmed).not.toHaveBeenCalled();
  });

  it('clicking the backdrop cancels, but clicking inside the dialog does not', () => {
    const backdrop = (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>('div.fixed')!;
    const dialog = (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>('div.bg-white')!;

    dialog.click();
    expect(cancelled).not.toHaveBeenCalled();

    backdrop.click();
    expect(cancelled).toHaveBeenCalledTimes(1);
    expect(confirmed).not.toHaveBeenCalled();
  });

  it('paints the confirm button red when destructive and emerald otherwise', () => {
    const confirmBtn = buttonByText('Confirmar');
    expect(confirmBtn.classList).toContain('bg-emerald-600');
    expect(confirmBtn.classList).not.toContain('bg-red-600');

    fixture.componentRef.setInput('destructive', true);
    fixture.detectChanges();

    expect(confirmBtn.classList).toContain('bg-red-600');
    expect(confirmBtn.classList).not.toContain('bg-emerald-600');
  });
});

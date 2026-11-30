import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { of, throwError } from 'rxjs';
import { TransactionFormModalComponent } from './transaction-form-modal';
import { FinanceService } from '../../../../core/services/finance.service';
import { FinanceStateService } from '../../../../core/services/finance-state.service';
import { FinanceTransaction } from '../../../../core/models/finance-transaction.model';
import { FinanceAccount } from '../../../../core/models/finance-account.model';
import { FinancePlanningItem } from '../../../../core/models/finance-planning.model';
import { FinanceRates } from '../../../../core/models/finance-budget.model';
import { aTransaction, anAccount, aPlanningItem, resetBuilderIds } from '../../../../../testing';

describe('TransactionFormModalComponent', () => {
  let fixture: ComponentFixture<TransactionFormModalComponent>;
  let component: TransactionFormModalComponent;
  let financeService: { createTransaction: ReturnType<typeof vi.fn>; updateTransaction: ReturnType<typeof vi.fn> };
  let closed: ReturnType<typeof vi.fn>;

  const accounts: FinanceAccount[] = [
    anAccount({ id: 'acc-1', name: 'Conta corrente', currency: 'BRL' }),
    anAccount({ id: 'acc-2', name: 'Conta euro', currency: 'EUR' }),
    anAccount({ id: 'acc-3', name: 'Conta fechada', currency: 'BRL', isActive: false }),
  ];
  const rates: FinanceRates = { id: 'r-1', householdId: 'hh-1', rates: { BRL: 1, EUR: 6 }, updatedAt: '2026-06-01' };

  const el = () => fixture.nativeElement as HTMLElement;
  const field = <T extends HTMLElement = HTMLInputElement>(selector: string) => el().querySelector<T>(selector)!;
  const submitButton = () => el().querySelector<HTMLButtonElement>('button[type="submit"]')!;
  const buttonByText = (text: string) =>
    Array.from(el().querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.trim() === text)!;

  /** Sets an input/select value the way the user would, then fires the event Angular listens to. */
  function fill(el: HTMLInputElement | HTMLSelectElement, value: string, event: 'input' | 'change' = 'input') {
    el.value = value;
    el.dispatchEvent(new Event(event));
    fixture.detectChanges();
  }

  function fillExpense(opts: { accountId?: string; description?: string; amount?: string; date?: string; category?: string } = {}) {
    fill(field<HTMLSelectElement>('select[formControlName="accountId"]'), opts.accountId ?? 'acc-1', 'change');
    fill(field('input[placeholder="Descrição *"]'), opts.description ?? 'Mercado');
    fill(field('input[placeholder="Valor *"]'), opts.amount ?? '150.5');
    fill(field('input[type="date"]'), opts.date ?? '2026-06-15');
    buttonByText(component.categoryLabel(opts.category ?? 'lf')).click();
    fixture.detectChanges();
  }

  async function create(overrides: Partial<{ transaction: FinanceTransaction | null; planningItems: FinancePlanningItem[] }> = {}) {
    const state = {
      accounts: signal(accounts),
      planningItems: signal<FinancePlanningItem[]>(overrides.planningItems ?? []),
      rates: signal<FinanceRates | null>(rates),
    };
    TestBed.configureTestingModule({
      imports: [TransactionFormModalComponent],
      providers: [
        { provide: FinanceService, useValue: financeService },
        { provide: FinanceStateService, useValue: state },
      ],
    });
    fixture = TestBed.createComponent(TransactionFormModalComponent);
    component = fixture.componentInstance;
    fixture.componentRef.setInput('householdId', 'hh-1');
    fixture.componentRef.setInput('month', '2026-06');
    if (overrides.transaction !== undefined) fixture.componentRef.setInput('transaction', overrides.transaction);
    fixture.detectChanges();
    closed = vi.fn();
    component.closed.subscribe(closed);
  }

  beforeEach(() => {
    resetBuilderIds();
    financeService = {
      createTransaction: vi.fn((req: { description: string }) => of(aTransaction({ id: 'new-1', description: req.description }))),
      updateTransaction: vi.fn((id: string) => of(aTransaction({ id }))),
    };
  });

  it('renders the "new transaction" form with the submit disabled and the month pre-filled', async () => {
    await create();
    expect(el().textContent).toContain('Nova Transação');
    expect(submitButton().textContent?.trim()).toBe('Adicionar');
    expect(submitButton().disabled).toBe(true);
    expect(field<HTMLInputElement>('input[type="month"]').value).toBe('2026-06');
  });

  it('invalid form: submit button is disabled and a forced submit emits nothing', async () => {
    await create();
    fill(field('input[placeholder="Descrição *"]'), 'Só descrição');

    expect(submitButton().disabled).toBe(true);
    field('form').dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(component.form.invalid).toBe(true);
    expect(financeService.createTransaction).not.toHaveBeenCalled();
    expect(closed).not.toHaveBeenCalled();
  });

  it('valid expense: the click creates the transaction with the expected payload and emits the saved one', async () => {
    await create();
    fillExpense();
    expect(submitButton().disabled).toBe(false);

    submitButton().click();
    await fixture.whenStable();

    expect(financeService.createTransaction).toHaveBeenCalledTimes(1);
    expect(financeService.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      householdId: 'hh-1',
      accountId: 'acc-1',
      description: 'Mercado',
      amount: 150.5,
      currency: 'BRL', // herdada da conta ao escolher
      date: '2026-06-15',
      type: 'expense',
      category: 'lf',
      refMonth: '2026-06',
    }));
    const payload = financeService.createTransaction.mock.calls[0][0];
    expect(payload.toAccountId).toBeUndefined();
    expect(payload.toAmount).toBeUndefined();
    expect(closed).toHaveBeenCalledWith(expect.objectContaining({ id: 'new-1', description: 'Mercado' }));
  });

  it('expense without a category stays invalid and shows the category hint once touched', async () => {
    await create();
    fill(field<HTMLSelectElement>('select[formControlName="accountId"]'), 'acc-1', 'change');
    fill(field('input[placeholder="Descrição *"]'), 'Mercado');
    fill(field('input[placeholder="Valor *"]'), '10');
    fill(field('input[type="date"]'), '2026-06-15');
    expect(submitButton().disabled).toBe(true);

    field('form').dispatchEvent(new Event('submit'));
    fixture.detectChanges();

    expect(financeService.createTransaction).not.toHaveBeenCalled();
    expect(el().textContent).toContain('Seleciona uma categoria.');
  });

  it('transfer: suggests the converted amount and emits toAccountId and toAmount', async () => {
    await create();
    clickType('Transferência');

    fill(field<HTMLSelectElement>('select[formControlName="accountId"]'), 'acc-1', 'change');
    fill(field<HTMLSelectElement>('select[formControlName="toAccountId"]'), 'acc-2', 'change');
    fill(field('input[placeholder="Descrição *"]'), 'Câmbio');
    fill(field('input[placeholder="Valor enviado *"]'), '600');

    // 600 BRL / 6 BRL-por-EUR = 100 EUR, com a dica de taxa
    expect(field<HTMLInputElement>('input[placeholder="Valor recebido"]').value).toBe('100');
    expect(el().textContent).toContain('Taxa de câmbio estimada: 1 BRL ≈ 0.1667 EUR');

    fill(field('input[type="date"]'), '2026-06-15');
    submitButton().click();
    await fixture.whenStable();

    expect(financeService.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      type: 'transfer',
      accountId: 'acc-1',
      toAccountId: 'acc-2',
      amount: 600,
      toAmount: 100,
      currency: 'BRL',
      description: 'Câmbio',
    }));
    const payload = financeService.createTransaction.mock.calls[0][0];
    expect(payload.category).toBeUndefined();
    expect(closed).toHaveBeenCalledTimes(1);
  });

  it('linking a planning item prefills the form and sends planningItemId', async () => {
    const plan = aPlanningItem({ id: 'plan-1', description: 'Aluguel', amount: 1000, currency: 'BRL', category: 'cf' });
    await create({ planningItems: [plan] });

    fill(field<HTMLSelectElement>('select[formControlName="planningItemId"]'), 'plan-1', 'change');
    // Descrição e categoria vêm do compromisso
    expect(field<HTMLInputElement>('input[placeholder="Descrição *"]').value).toBe('Aluguel');
    expect(field<HTMLInputElement>('input[placeholder="Valor *"]').value).toBe('1000');

    fill(field<HTMLSelectElement>('select[formControlName="accountId"]'), 'acc-1', 'change');
    fill(field('input[type="date"]'), '2026-06-05');
    submitButton().click();
    await fixture.whenStable();

    expect(financeService.createTransaction).toHaveBeenCalledWith(expect.objectContaining({
      description: 'Aluguel',
      amount: 1000,
      category: 'cf',
      planningItemId: 'plan-1',
    }));
  });

  it('shows an error and does not emit when the service call fails', async () => {
    financeService.createTransaction.mockReturnValueOnce(throwError(() => new Error('500')));
    await create();
    fillExpense();

    submitButton().click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el().textContent).toContain('Erro ao guardar transação. Tenta novamente.');
    expect(closed).not.toHaveBeenCalled();
    expect(submitButton().disabled).toBe(false);
  });

  it('editing an existing transaction calls updateTransaction with its id', async () => {
    const existing = aTransaction({ id: 'tx-9', description: 'Antigo', amount: 20, category: 'lf', accountId: 'acc-1', date: '2026-06-02' });
    await create({ transaction: existing });
    expect(el().textContent).toContain('Editar Transação');
    expect(field<HTMLInputElement>('input[placeholder="Descrição *"]').value).toBe('Antigo');

    fill(field('input[placeholder="Descrição *"]'), 'Novo nome');
    submitButton().click();
    await fixture.whenStable();

    expect(financeService.updateTransaction).toHaveBeenCalledWith('tx-9', expect.objectContaining({
      description: 'Novo nome',
      amount: 20,
      type: 'expense',
      category: 'lf',
    }));
    expect(financeService.createTransaction).not.toHaveBeenCalled();
  });

  it('cancel and backdrop click both emit closed with false', async () => {
    await create();
    buttonByText('Cancelar').click();
    expect(closed).toHaveBeenLastCalledWith(false);

    el().firstElementChild!.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    expect(closed).toHaveBeenCalledTimes(2);
    expect(closed).toHaveBeenLastCalledWith(false);
    expect(financeService.createTransaction).not.toHaveBeenCalled();
  });

  function clickType(text: string) {
    buttonByText(text).click();
    fixture.detectChanges();
  }
});

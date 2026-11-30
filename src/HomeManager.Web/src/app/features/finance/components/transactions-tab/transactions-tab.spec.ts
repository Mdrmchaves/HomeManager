import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { of } from 'rxjs';
import { TransactionsTabComponent } from './transactions-tab';
import { FinanceService } from '../../../../core/services/finance.service';
import { FinanceStateService } from '../../../../core/services/finance-state.service';
import { FinanceTransaction } from '../../../../core/models/finance-transaction.model';
import { FinanceAccount } from '../../../../core/models/finance-account.model';
import { aTransaction, anAccount, resetBuilderIds } from '../../../../../testing';

describe('TransactionsTabComponent (filtros do cliente)', () => {
  let fixture: ComponentFixture<TransactionsTabComponent>;
  let component: TransactionsTabComponent;
  let state: {
    transactions: ReturnType<typeof signal<FinanceTransaction[]>>;
    accounts: ReturnType<typeof signal<FinanceAccount[]>>;
    transactionsLoading: ReturnType<typeof signal<boolean>>;
    addTransaction: ReturnType<typeof vi.fn>;
    patchTransaction: ReturnType<typeof vi.fn>;
    removeTransaction: ReturnType<typeof vi.fn>;
  };
  let financeService: { deleteTransaction: ReturnType<typeof vi.fn> };

  // Ids e descrições são estáveis; a ordenação esperada (data desc) é: Pagamento, Mercado, Salário, Poupança.
  const mercado = aTransaction({ id: 't-mercado', description: 'Mercado Central', type: 'expense', category: 'lf', accountId: 'acc-1', date: '2026-06-10' });
  const salario = aTransaction({ id: 't-salario', description: 'Salário', type: 'income', category: undefined, accountId: 'acc-1', date: '2026-06-05' });
  const cartao = aTransaction({ id: 't-cartao', description: 'Pagamento Cartão', type: 'expense', category: 'cf', accountId: 'acc-2', date: '2026-06-12' });
  const poupanca = aTransaction({ id: 't-poup', description: 'Para poupança', type: 'transfer', category: undefined, accountId: 'acc-1', toAccountId: 'acc-2', amount: 500, date: '2026-06-01' });
  const ALL_TX = [mercado, salario, cartao, poupanca];

  const accounts: FinanceAccount[] = [
    anAccount({ id: 'acc-1', name: 'Conta corrente', currency: 'BRL' }),
    anAccount({ id: 'acc-2', name: 'Cartão', currency: 'BRL', type: 'cc' }),
  ];

  const el = () => fixture.nativeElement as HTMLElement;
  const rows = () =>
    Array.from(el().querySelectorAll<HTMLElement>('p.truncate')).map(p => p.textContent!.trim());
  const searchInput = () => el().querySelector<HTMLInputElement>('input[placeholder*="Pesquisar"]')!;
  const accountSelect = () => el().querySelector<HTMLSelectElement>('select')!;
  const buttonByText = (text: string) =>
    Array.from(el().querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.trim() === text)!;

  function setSearch(value: string) {
    searchInput().value = value;
    searchInput().dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function clickButton(text: string) {
    buttonByText(text).click();
    fixture.detectChanges();
  }

  function chooseAccount(id: string) {
    accountSelect().value = id;
    accountSelect().dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  beforeEach(() => {
    resetBuilderIds();
    state = {
      transactions: signal([...ALL_TX]),
      accounts: signal(accounts),
      transactionsLoading: signal(false),
      addTransaction: vi.fn(),
      patchTransaction: vi.fn(),
      removeTransaction: vi.fn(),
    };
    financeService = { deleteTransaction: vi.fn(() => of(true)) };

    TestBed.configureTestingModule({
      imports: [TransactionsTabComponent],
      providers: [
        { provide: FinanceStateService, useValue: state },
        { provide: FinanceService, useValue: financeService },
      ],
    });

    fixture = TestBed.createComponent(TransactionsTabComponent);
    component = fixture.componentInstance;
    fixture.componentRef.setInput('householdId', 'hh-1');
    fixture.componentRef.setInput('month', '2026-06');
    fixture.detectChanges();
  });

  it('renders all transactions sorted by date, newest first', () => {
    expect(rows()).toEqual(['Pagamento Cartão', 'Mercado Central', 'Salário', 'Para poupança']);
  });

  it('search filters by description, ignoring case and surrounding spaces', () => {
    setSearch('  MERCADO ');
    expect(rows()).toEqual(['Mercado Central']);

    setSearch('');
    expect(rows()).toHaveLength(4);
  });

  it('type chips narrow the list to income, expense or transfer', () => {
    clickButton('Entrada');
    expect(rows()).toEqual(['Salário']);

    clickButton('Transferência');
    expect(rows()).toEqual(['Para poupança']);

    clickButton('Saída');
    expect(rows()).toEqual(['Pagamento Cartão', 'Mercado Central']);

    clickButton('Todos');
    expect(rows()).toHaveLength(4);
  });

  it('hides the category chips for income and transfer filters', () => {
    expect(buttonByText('Todas')).toBeTruthy();

    clickButton('Entrada');
    expect(buttonByText('Todas')).toBeUndefined();

    clickButton('Saída');
    expect(buttonByText('Todas')).toBeTruthy();
  });

  it('category chip keeps only transactions of that category', () => {
    clickButton(component.categoryLabel('cf'));
    expect(rows()).toEqual(['Pagamento Cartão']);

    clickButton('Todas');
    expect(rows()).toHaveLength(4);
  });

  it('account dropdown matches both origin and destination accounts', () => {
    chooseAccount('acc-2');
    // Pagamento Cartão (acc-2) e a transferência Para poupança (toAccountId acc-2)
    expect(rows()).toEqual(['Pagamento Cartão', 'Para poupança']);

    chooseAccount('');
    expect(rows()).toHaveLength(4);
  });

  it('combines filters with AND', () => {
    clickButton('Saída');
    chooseAccount('acc-1');
    setSearch('merc');
    expect(rows()).toEqual(['Mercado Central']);
  });

  it('shows the empty-result message when no transaction matches', () => {
    setSearch('xyz');
    expect(rows()).toEqual([]);
    expect(el().textContent).toContain('Nenhum resultado para os filtros aplicados.');
  });

  it('shows the empty-month message when the month has no transactions', () => {
    state.transactions.set([]);
    fixture.detectChanges();
    expect(el().textContent).toContain('Nenhuma transação neste mês.');
  });

  it('resets every filter when the month changes', () => {
    clickButton('Entrada');
    setSearch('salá');
    expect(rows()).toEqual(['Salário']);

    fixture.componentRef.setInput('month', '2026-07');
    fixture.detectChanges();

    expect(searchInput().value).toBe('');
    expect(rows()).toHaveLength(4);
  });

  it('delete asks for confirmation, then removes the transaction on confirm', async () => {
    const deleteButtons = Array.from(el().querySelectorAll<HTMLButtonElement>('button[title="Apagar"]'));
    // Linha de "Salário" é a terceira na ordenação.
    deleteButtons[2].click();
    fixture.detectChanges();

    expect(el().textContent).toContain('Apagar transação');
    expect(financeService.deleteTransaction).not.toHaveBeenCalled();

    clickButton('Apagar');
    await fixture.whenStable();

    expect(financeService.deleteTransaction).toHaveBeenCalledWith('t-salario');
    expect(state.removeTransaction).toHaveBeenCalledWith('t-salario');
  });
});

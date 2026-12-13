import { TestBed } from '@angular/core/testing';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { HouseholdService } from '../../../../core/services/household.service';
import { PantryService } from '../../../../core/services/pantry.service';
import { DespensaTabComponent } from './despensa-tab';

const product = (o = {}) => ({
  id: 'p1', name: 'Leite', contentUnit: 'ml', totalPackages: 1.5, totalContent: 1500, hasUnknownContent: false,
  minQuantity: 3, minUnit: 'package', level: 'low', expiry: 'ok', nextExpiresOn: '2026-12-20',
  toMinimum: { packages: 2, packageContent: 1000, missingContent: null }, categoryName: null, ...o,
});
const item = {
  id: 'i1', productId: null, name: 'Café', requestedQuantity: 2, requestedUnit: 'package', toMinimum: null,
  contentUnit: null, note: null, source: 'agent', createdAt: '2026-12-13T12:00:00Z',
};

describe('DespensaTabComponent', () => {
  const pantry = { getProducts: vi.fn(), getShoppingList: vi.fn() };

  function render() {
    TestBed.configureTestingModule({
      providers: [
        { provide: HouseholdService, useValue: { selectedHousehold$: new BehaviorSubject({ id: 'h1' }) } },
        { provide: PantryService, useValue: pantry },
      ],
    });
    const fixture = TestBed.createComponent(DespensaTabComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    return { fixture, el, text: () => el.innerHTML.replace(/<[^>]*>/g, ' ').replace(/\s+/g, ' ') };
  }

  beforeEach(() => {
    vi.clearAllMocks();
    pantry.getProducts.mockReturnValue(of([product()]));
    pantry.getShoppingList.mockReturnValue(of({ items: [item], suggestions: [product()] }));
  });

  it('shows the shopping list, the suggestions and the stock of the household', () => {
    const { text } = render();
    expect(pantry.getShoppingList).toHaveBeenCalledWith('h1');
    expect(text()).toContain('Lista de compras (1) Café 2 embalagens');
    expect(text()).toContain('Leite 2 embalagens para o mínimo');
    expect(text()).toContain('Leite 1,5 embalagens · 1.500 ml');
    expect(text()).toContain('vence em 20/12/2026');
    expect(text()).toContain('abaixo do mínimo');
  });

  it('says so when there is nothing yet', () => {
    pantry.getProducts.mockReturnValue(of([]));
    pantry.getShoppingList.mockReturnValue(of({ items: [], suggestions: [] }));
    const { text } = render();
    expect(text()).toContain('Nada na lista.');
    expect(text()).toContain('Nenhum produto ainda.');
  });

  it('shows an error instead of an empty pantry, and recovers on refresh', () => {
    pantry.getProducts.mockReturnValueOnce(throwError(() => new Error('down')));
    const { fixture, el, text } = render();
    expect(el.querySelector('[role=alert]')).not.toBeNull();
    expect(text()).not.toContain('Nenhum produto ainda.');

    el.querySelector('button')!.click();
    fixture.detectChanges();
    expect(el.querySelector('[role=alert]')).toBeNull();
    expect(text()).toContain('Estoque (1)');
  });
});

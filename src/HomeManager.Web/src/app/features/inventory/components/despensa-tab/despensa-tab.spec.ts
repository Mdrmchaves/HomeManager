import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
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
  const pantry = { getProducts: vi.fn(), getShoppingList: vi.fn(), removeStock: vi.fn(), undo: vi.fn() };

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

  describe('stock exits', () => {
    const button = (el: HTMLElement, label: string) =>
      [...el.querySelectorAll('button')].find(b => b.textContent!.trim() === label)!;
    const type = (el: HTMLElement, value: string) => {
      const input = el.querySelector<HTMLInputElement>('input[aria-label=Quantidade]')!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    const pick = (el: HTMLElement, unit: string) => {
      const select = el.querySelector<HTMLSelectElement>('select[aria-label=Unidade]')!;
      select.value = unit;
      select.dispatchEvent(new Event('change'));
    };
    const conflict = (code: string, message: string) =>
      throwError(() => new HttpErrorResponse({ status: 409, error: { success: false, code, message } }));

    beforeEach(() => {
      pantry.removeStock.mockReturnValue(of({ operationId: 'o1', product: product() }));
      pantry.undo.mockReturnValue(of(undefined));
    });

    it('records what was used, reloads, and can undo it', () => {
      const { fixture, el, text } = render();
      button(el, 'Usar').click();
      fixture.detectChanges();
      type(el, '300');
      pick(el, 'ml');
      button(el, 'Confirmar').click();
      fixture.detectChanges();

      expect(pantry.removeStock).toHaveBeenCalledWith('h1', 'consume', { productId: 'p1', quantity: 300, unit: 'ml', force: false });
      expect(pantry.getProducts).toHaveBeenCalledTimes(2);
      expect(text()).toContain('Usou 300 ml de Leite.');
      expect(el.querySelector('input')).toBeNull();

      button(el, 'Desfazer').click();
      fixture.detectChanges();
      expect(pantry.undo).toHaveBeenCalledWith('h1', 'o1');
      expect(text()).toContain('Desfeito.');
    });

    it('discards in packages by default', () => {
      const { fixture, el, text } = render();
      button(el, 'Descartar').click();
      fixture.detectChanges();
      button(el, 'Confirmar').click();
      fixture.detectChanges();

      expect(pantry.removeStock).toHaveBeenCalledWith('h1', 'discard', { productId: 'p1', quantity: 1, unit: 'package', force: false });
      expect(text()).toContain('Descartou 1 embalagem de Leite.');
    });

    it('keeps the form open with the reason when the pantry refuses', () => {
      pantry.removeStock.mockReturnValue(conflict('insufficient_stock', 'Há só 1,5 embalagens.'));
      const { fixture, el, text } = render();
      button(el, 'Usar').click();
      fixture.detectChanges();
      button(el, 'Confirmar').click();
      fixture.detectChanges();

      expect(text()).toContain('Há só 1,5 embalagens.');
      expect(el.querySelector('input')).not.toBeNull();
      expect(text()).not.toContain('Registrar mesmo assim');
    });

    it('asks before sending a possible duplicate again with force', () => {
      pantry.removeStock.mockReturnValueOnce(conflict('possible_duplicate', 'Parece repetido.'));
      const { fixture, el } = render();
      button(el, 'Usar').click();
      fixture.detectChanges();
      button(el, 'Confirmar').click();
      fixture.detectChanges();
      button(el, 'Registrar mesmo assim').click();

      expect(pantry.removeStock).toHaveBeenLastCalledWith('h1', 'consume', expect.objectContaining({ force: true }));
    });

    it('does not offer exits for a product that ran out', () => {
      pantry.getProducts.mockReturnValue(of([product({ totalPackages: 0, totalContent: 0, level: 'out' })]));
      const { el } = render();
      expect(button(el, 'Usar')).toBeUndefined();
    });
  });
});

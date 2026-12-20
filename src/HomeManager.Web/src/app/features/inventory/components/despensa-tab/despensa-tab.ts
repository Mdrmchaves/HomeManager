import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { BehaviorSubject, EMPTY, combineLatest, forkJoin } from 'rxjs';
import { catchError, switchMap, tap } from 'rxjs/operators';
import { HouseholdService } from '../../../../core/services/household.service';
import { PantryService } from '../../../../core/services/pantry.service';
import {
  PantryProduct, QuantityUnit, ShoppingItem, ShoppingList, StockExit, ToMinimum
} from '../../../../core/models/pantry.model';

/** An exit being filled in for one product. */
interface ExitForm {
  product: PantryProduct;
  kind: StockExit;
}

/** The last exit recorded here, kept so it can be undone. */
interface LastExit {
  operationId: string;
  text: string;
}

/**
 * Shows what the agent records and lets people record stock leaving the pantry.
 * Simple on purpose: the web UI will be redesigned.
 */
@Component({
  selector: 'app-despensa-tab',
  standalone: true,
  imports: [DatePipe],
  templateUrl: './despensa-tab.html'
})
export class DespensaTabComponent {
  private householdService = inject(HouseholdService);
  private pantryService = inject(PantryService);
  private reload$ = new BehaviorSubject<void>(undefined);
  private householdId: string | null = null;

  products = signal<PantryProduct[]>([]);
  shopping = signal<ShoppingList>({ items: [], suggestions: [] });
  loading = signal(true);
  failed = signal(false);
  updatedAt = signal<Date | null>(null);

  exitForm = signal<ExitForm | null>(null);
  exitAmount = signal<number | null>(1);
  exitUnit = signal<QuantityUnit>('package');
  saving = signal(false);
  /** Error of the open form. `duplicate` offers to send it again with force. */
  exitError = signal<{ message: string; duplicate: boolean } | null>(null);
  lastExit = signal<LastExit | null>(null);
  notice = signal<string | null>(null);

  constructor() {
    combineLatest([this.householdService.selectedHousehold$, this.reload$])
      .pipe(
        switchMap(([household]) => {
          if (!household) return EMPTY;
          this.householdId = household.id;
          this.loading.set(true);
          this.failed.set(false);
          return forkJoin({
            products: this.pantryService.getProducts(household.id),
            shopping: this.pantryService.getShoppingList(household.id)
          }).pipe(
            tap(({ products, shopping }) => {
              this.products.set(products);
              this.shopping.set(shopping);
              this.updatedAt.set(new Date());
              this.loading.set(false);
            }),
            catchError(() => {
              this.failed.set(true);
              this.loading.set(false);
              return EMPTY;
            })
          );
        }),
        takeUntilDestroyed()
      )
      .subscribe();
  }

  reload(): void {
    this.reload$.next();
  }

  openExit(product: PantryProduct, kind: StockExit): void {
    this.exitForm.set({ product, kind });
    this.exitAmount.set(1);
    this.exitUnit.set('package');
    this.exitError.set(null);
  }

  closeExit(): void {
    this.exitForm.set(null);
    this.exitError.set(null);
  }

  /** Package first; the content unit of the product as the alternative. */
  exitUnits(p: PantryProduct): QuantityUnit[] {
    return ['package', p.contentUnit];
  }

  unitLabel(unit: QuantityUnit): string {
    return unit === 'package' ? 'embalagem' : unit;
  }

  saveExit(force = false): void {
    const form = this.exitForm();
    const amount = this.exitAmount();
    if (!form || !this.householdId || this.saving()) return;
    if (!amount || amount <= 0) {
      this.exitError.set({ message: 'Informe uma quantidade maior que zero.', duplicate: false });
      return;
    }

    const unit = this.exitUnit();
    this.saving.set(true);
    this.exitError.set(null);
    this.pantryService
      .removeStock(this.householdId, form.kind, { productId: form.product.id, quantity: amount, unit, force })
      .subscribe({
        next: res => {
          const verb = form.kind === 'consume' ? 'Usou' : 'Descartou';
          this.lastExit.set({
            operationId: res.operationId,
            text: `${verb} ${this.quantity(amount, unit)} de ${form.product.name}.`
          });
          this.notice.set(null);
          this.saving.set(false);
          this.exitForm.set(null);
          this.reload();
        },
        error: (err: HttpErrorResponse) => {
          this.saving.set(false);
          this.exitError.set({ message: this.errorMessage(err), duplicate: err.error?.code === 'possible_duplicate' });
        }
      });
  }

  undoLastExit(): void {
    const last = this.lastExit();
    if (!last || !this.householdId || this.saving()) return;
    this.saving.set(true);
    this.pantryService.undo(this.householdId, last.operationId).subscribe({
      next: () => {
        this.saving.set(false);
        this.lastExit.set(null);
        this.notice.set('Desfeito.');
        this.reload();
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.lastExit.set(null);
        this.notice.set(`Não foi possível desfazer: ${this.errorMessage(err)}`);
      }
    });
  }

  stock(p: PantryProduct): string {
    const packages = this.quantity(p.totalPackages, 'package');
    if (!p.totalContent) return packages;
    return `${packages} · ${this.quantity(p.totalContent, p.contentUnit)}${p.hasUnknownContent ? ' ou mais' : ''}`;
  }

  requested(item: ShoppingItem): string {
    return item.requestedQuantity !== null && item.requestedUnit
      ? this.quantity(item.requestedQuantity, item.requestedUnit)
      : '';
  }

  toMinimum(min: ToMinimum | null, unit: QuantityUnit | null): string {
    if (min?.packages) return `${this.quantity(min.packages, 'package')} para o mínimo`;
    if (min?.missingContent && unit) return `${this.quantity(min.missingContent, unit)} para o mínimo`;
    return '';
  }

  quantity(value: number, unit: QuantityUnit): string {
    const label = unit === 'package' ? (value > 1 ? 'embalagens' : 'embalagem') : unit;
    return `${value.toLocaleString('pt-BR', { maximumFractionDigits: 2 })} ${label}`;
  }

  /** The pantry explains its 400, 404 and 409 in `message`; anything else gets a generic text. */
  private errorMessage(err: HttpErrorResponse): string {
    const message = err.error?.code ? err.error.message : null;
    return message || 'Erro ao falar com o servidor. Tente de novo.';
  }
}

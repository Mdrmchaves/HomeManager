import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { BehaviorSubject, EMPTY, combineLatest, forkJoin } from 'rxjs';
import { catchError, switchMap, tap } from 'rxjs/operators';
import { HouseholdService } from '../../../../core/services/household.service';
import { PantryService } from '../../../../core/services/pantry.service';
import { PantryProduct, QuantityUnit, ShoppingItem, ShoppingList, ToMinimum } from '../../../../core/models/pantry.model';

/** Read-only view of what the agent records. Simple on purpose: the web UI will be redesigned. */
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

  products = signal<PantryProduct[]>([]);
  shopping = signal<ShoppingList>({ items: [], suggestions: [] });
  loading = signal(true);
  failed = signal(false);
  updatedAt = signal<Date | null>(null);

  constructor() {
    combineLatest([this.householdService.selectedHousehold$, this.reload$])
      .pipe(
        switchMap(([household]) => {
          if (!household) return EMPTY;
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
}

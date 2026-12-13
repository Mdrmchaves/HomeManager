import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PantryProduct, ShoppingList } from '../models/pantry.model';
import { ApiResponse } from '../models/api-response.model';

/** Read-only: pantry changes are made through the agent. */
@Injectable({ providedIn: 'root' })
export class PantryService {
  private apiUrl = `${environment.apiUrl}/pantry`;

  constructor(private http: HttpClient) {}

  getProducts(householdId: string): Observable<PantryProduct[]> {
    return this.http
      .get<ApiResponse<PantryProduct[]>>(`${this.apiUrl}/products`, { params: { householdId } })
      .pipe(map(r => r.data));
  }

  getShoppingList(householdId: string): Observable<ShoppingList> {
    return this.http
      .get<ApiResponse<ShoppingList>>(`${this.apiUrl}/shopping-list`, { params: { householdId } })
      .pipe(map(r => r.data));
  }
}

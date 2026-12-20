import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  PantryProduct, RemoveStockRequest, ShoppingList, StockExit, StockOperationResponse
} from '../models/pantry.model';
import { ApiResponse } from '../models/api-response.model';

/** Reads the pantry and records stock leaving it. Everything else is done through the agent. */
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

  /** The API takes from the lot that expires first. */
  removeStock(householdId: string, exit: StockExit, request: RemoveStockRequest): Observable<StockOperationResponse> {
    return this.http
      .post<ApiResponse<StockOperationResponse>>(`${this.apiUrl}/stock/${exit}`, request, { params: { householdId } })
      .pipe(map(r => r.data));
  }

  undo(householdId: string, operationId: string): Observable<void> {
    return this.http
      .post<unknown>(`${this.apiUrl}/operations/${operationId}/revert`, null, { params: { householdId } })
      .pipe(map(() => undefined));
  }
}

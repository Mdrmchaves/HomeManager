import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { EMPTY, Observable } from 'rxjs';
import { expand, map, reduce } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import {
  InventoryItem,
  CreateItemRequest,
  UpdateItemRequest
} from '../models/inventory-item.model';
import { ApiResponse, PagedResponse } from '../models/api-response.model';

@Injectable({
  providedIn: 'root'
})
export class InventoryService {
  private apiUrl = `${environment.apiUrl}/inventory`;

  constructor(private http: HttpClient) {}

  /**
   * Returns every item of the household. The API pages this endpoint, so all pages are
   * fetched in sequence; the Pertences tab filters and counts on the client.
   */
  getItems(householdId?: string): Observable<InventoryItem[]> {
    const fetchPage = (page: number) => {
      let params = new HttpParams()
        .set('page', page)
        .set('pageSize', InventoryService.PAGE_SIZE);
      if (householdId) {
        params = params.set('householdId', householdId);
      }
      return this.http
        .get<ApiResponse<PagedResponse<InventoryItem>>>(`${this.apiUrl}/items`, { params })
        .pipe(map(r => r.data));
    };

    return fetchPage(1).pipe(
      expand(p => (p.hasMore ? fetchPage(p.page + 1) : EMPTY)),
      reduce((all, p) => all.concat(p.items), [] as InventoryItem[])
    );
  }

  private static readonly PAGE_SIZE = 100;

  getItem(id: string): Observable<InventoryItem> {
    return this.http.get<ApiResponse<InventoryItem>>(`${this.apiUrl}/items/${id}`).pipe(
      map(r => r.data)
    );
  }

  createItem(request: CreateItemRequest): Observable<InventoryItem> {
    return this.http.post<ApiResponse<InventoryItem>>(`${this.apiUrl}/items`, request).pipe(
      map(r => r.data)
    );
  }

  updateItem(id: string, request: UpdateItemRequest): Observable<void> {
    return this.http.put<void>(`${this.apiUrl}/items/${id}`, request);
  }

  deleteItem(id: string): Observable<void> {
    return this.http.delete<void>(`${this.apiUrl}/items/${id}`);
  }
}

import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { InventoryItem } from '../models/inventory-item.model';
import { InventoryService } from './inventory.service';
import { anInventoryItem, apiResponse, provideTestHttp } from '../../../testing';

describe('InventoryService.getItems', () => {
  let service: InventoryService;
  let http: HttpTestingController;

  const page = (items: InventoryItem[], n: number, hasMore: boolean) =>
    apiResponse({ items, total: items.length, page: n, pageSize: 100, hasMore });

  const isItemsReq = (r: { url: string }) => r.url.endsWith('/inventory/items');

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...provideTestHttp()] });
    service = TestBed.inject(InventoryService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('returns the items of a single page without requesting more', () => {
    const items = [anInventoryItem({ name: 'a' }), anInventoryItem({ name: 'b' })];
    let result: InventoryItem[] | undefined;
    service.getItems('h1').subscribe(r => (result = r));

    const req = http.expectOne(isItemsReq);
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('page')).toBe('1');
    expect(req.request.params.get('pageSize')).toBe('100');
    req.flush(page(items, 1, false));

    expect(result).toEqual(items);
    http.expectNone(isItemsReq);
  });

  it('concatenates three pages in order', () => {
    const p1 = [anInventoryItem({ name: '1' })];
    const p2 = [anInventoryItem({ name: '2' })];
    const p3 = [anInventoryItem({ name: '3' })];
    let result: InventoryItem[] | undefined;
    service.getItems('h1').subscribe(r => (result = r));

    const r1 = http.expectOne(isItemsReq);
    expect(r1.request.params.get('page')).toBe('1');
    r1.flush(page(p1, 1, true));
    const r2 = http.expectOne(isItemsReq);
    expect(r2.request.params.get('page')).toBe('2');
    r2.flush(page(p2, 2, true));
    const r3 = http.expectOne(isItemsReq);
    expect(r3.request.params.get('page')).toBe('3');
    expect(r3.request.params.get('pageSize')).toBe('100');
    r3.flush(page(p3, 3, false));

    expect(result!.map(i => i.name)).toEqual(['1', '2', '3']);
  });

  it('passes householdId on every page, and omits it when not given', () => {
    service.getItems('h1').subscribe();
    const r1 = http.expectOne(isItemsReq);
    expect(r1.request.params.get('householdId')).toBe('h1');
    r1.flush(page([], 1, true));
    const r2 = http.expectOne(isItemsReq);
    expect(r2.request.params.get('householdId')).toBe('h1');
    r2.flush(page([], 2, false));

    service.getItems().subscribe();
    const r3 = http.expectOne(isItemsReq);
    expect(r3.request.params.has('householdId')).toBe(false);
    r3.flush(page([], 1, false));
  });

  it('propagates an HTTP error', () => {
    let error: { status: number } | undefined;
    service.getItems('h1').subscribe({ error: e => (error = e) });

    http.expectOne(isItemsReq).flush('boom', { status: 500, statusText: 'Server Error' });

    expect(error?.status).toBe(500);
  });
});

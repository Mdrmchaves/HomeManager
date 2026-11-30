import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { InventoryService } from './inventory.service';
import { anInventoryItem, apiResponse, provideTestHttp } from '../../../testing';

// Complements inventory.service.spec.ts (which covers getItems only).
describe('InventoryService item CRUD', () => {
  let service: InventoryService;
  let http: HttpTestingController;
  const base = `${environment.apiUrl}/inventory`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...provideTestHttp()] });
    service = TestBed.inject(InventoryService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('getItem GETs /items/{id} and unwraps data', () => {
    const item = anInventoryItem({ id: 'i1', name: 'Furadeira' });
    let out: unknown;
    service.getItem('i1').subscribe(r => (out = r));

    http.expectOne({ method: 'GET', url: `${base}/items/i1` }).flush(apiResponse(item));

    expect(out).toEqual(item);
  });

  it('createItem POSTs the body to /items and unwraps data', () => {
    const body = { householdId: 'h1', name: 'Furadeira' } as Parameters<InventoryService['createItem']>[0];
    let out: unknown;
    service.createItem(body).subscribe(r => (out = r));

    const req = http.expectOne({ method: 'POST', url: `${base}/items` });
    expect(req.request.body).toEqual(body);
    req.flush(apiResponse({ id: 'i2', name: 'Furadeira' }));

    expect(out).toEqual({ id: 'i2', name: 'Furadeira' });
  });

  it('updateItem PUTs the body to /items/{id}; the response is not unwrapped (typed void)', () => {
    const body = { name: 'Serra' } as Parameters<InventoryService['updateItem']>[1];
    let completed = false;
    service.updateItem('i1', body).subscribe({ complete: () => (completed = true) });

    const req = http.expectOne({ method: 'PUT', url: `${base}/items/i1` });
    expect(req.request.body).toEqual(body);
    req.flush(null);

    expect(completed).toBe(true);
  });

  it('deleteItem sends DELETE to /items/{id}', () => {
    let completed = false;
    service.deleteItem('i1').subscribe({ complete: () => (completed = true) });

    http.expectOne({ method: 'DELETE', url: `${base}/items/i1` }).flush(null);

    expect(completed).toBe(true);
  });
});

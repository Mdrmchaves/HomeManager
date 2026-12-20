import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { PantryService } from './pantry.service';
import { apiResponse, provideTestHttp } from '../../../testing';

describe('PantryService', () => {
  let service: PantryService;
  let http: HttpTestingController;
  const base = `${environment.apiUrl}/pantry`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...provideTestHttp()] });
    service = TestBed.inject(PantryService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('getProducts asks for the household and unwraps data', () => {
    let out: unknown;
    service.getProducts('h1').subscribe(r => (out = r));
    http.expectOne({ method: 'GET', url: `${base}/products?householdId=h1` }).flush(apiResponse([{ id: 'p1' }]));
    expect(out).toEqual([{ id: 'p1' }]);
  });

  it('getShoppingList asks for the household and unwraps data', () => {
    const list = { items: [{ id: 'i1' }], suggestions: [] };
    let out: unknown;
    service.getShoppingList('h1').subscribe(r => (out = r));
    http.expectOne({ method: 'GET', url: `${base}/shopping-list?householdId=h1` }).flush(apiResponse(list));
    expect(out).toEqual(list);
  });

  it('removeStock posts to consume or discard for the household and unwraps data', () => {
    const body = { quantity: 1, unit: 'package' as const, productId: 'p1' };
    let out: unknown;
    service.removeStock('h1', 'discard', body).subscribe(r => (out = r));
    const req = http.expectOne({ method: 'POST', url: `${base}/stock/discard?householdId=h1` });
    expect(req.request.body).toEqual(body);
    req.flush(apiResponse({ operationId: 'o1' }));
    expect(out).toEqual({ operationId: 'o1' });
  });

  it('undo reverts the operation', () => {
    let done = false;
    service.undo('h1', 'o1').subscribe(() => (done = true));
    http.expectOne({ method: 'POST', url: `${base}/operations/o1/revert?householdId=h1` }).flush(apiResponse({}));
    expect(done).toBe(true);
  });
});

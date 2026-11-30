import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { PantryService } from './pantry.service';
import { apiResponse, provideTestHttp } from '../../../testing';

// Despensa: the backend is being redesigned. These specs only pin the current client contract.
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

  it('getItems sends only householdId when no filters are given', () => {
    service.getItems('h1').subscribe();
    http.expectOne({ method: 'GET', url: `${base}/items?householdId=h1` }).flush(apiResponse([]));
  });

  it('getItems maps all filters to query parameters, in order', () => {
    let out: unknown;
    service.getItems('h1', 'l1', 'c1', 'low').subscribe(r => (out = r));

    http
      .expectOne({ method: 'GET', url: `${base}/items?householdId=h1&locationId=l1&category=c1&status=low` })
      .flush(apiResponse([{ id: 'p1' }]));

    expect(out).toEqual([{ id: 'p1' }]);
  });

  it('getItems passes locationId="null" through as the literal string', () => {
    service.getItems('h1', 'null').subscribe();
    http.expectOne({ method: 'GET', url: `${base}/items?householdId=h1&locationId=null` }).flush(apiResponse([]));
  });

  it('getItems returns [] when data is null', () => {
    let out: unknown;
    service.getItems('h1').subscribe(r => (out = r));
    http.expectOne({ method: 'GET', url: `${base}/items?householdId=h1` }).flush(apiResponse(null));
    expect(out).toEqual([]);
  });

  it('getItem GETs /items/{id} and unwraps data', () => {
    let out: unknown;
    service.getItem('p1').subscribe(r => (out = r));
    http.expectOne({ method: 'GET', url: `${base}/items/p1` }).flush(apiResponse({ id: 'p1', name: 'Arroz' }));
    expect(out).toEqual({ id: 'p1', name: 'Arroz' });
  });

  it('createItem POSTs the body to /items and unwraps data', () => {
    const body = { householdId: 'h1', name: 'Arroz', quantity: 2 };
    let out: unknown;
    service.createItem(body).subscribe(r => (out = r));

    const req = http.expectOne({ method: 'POST', url: `${base}/items` });
    expect(req.request.body).toEqual(body);
    req.flush(apiResponse({ id: 'p1' }));

    expect(out).toEqual({ id: 'p1' });
  });

  it('updateItem PUTs the body to /items/{id} and unwraps data', () => {
    const body = { quantity: 5 };
    let out: unknown;
    service.updateItem('p1', body).subscribe(r => (out = r));

    const req = http.expectOne({ method: 'PUT', url: `${base}/items/p1` });
    expect(req.request.body).toEqual(body);
    req.flush(apiResponse({ id: 'p1', quantity: 5 }));

    expect(out).toEqual({ id: 'p1', quantity: 5 });
  });

  it('deleteItem sends DELETE to /items/{id} and does not unwrap a body', () => {
    let completed = false;
    service.deleteItem('p1').subscribe({ complete: () => (completed = true) });

    http.expectOne({ method: 'DELETE', url: `${base}/items/p1` }).flush(null);

    expect(completed).toBe(true);
  });

  it('propagates an HTTP error from getItems', () => {
    let status: number | undefined;
    service.getItems('h1').subscribe({ error: e => (status = e.status) });
    http.expectOne({ method: 'GET', url: `${base}/items?householdId=h1` }).flush('boom', { status: 500, statusText: 'Server Error' });
    expect(status).toBe(500);
  });
});

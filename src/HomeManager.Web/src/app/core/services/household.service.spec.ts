import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { HouseholdService } from './household.service';
import { aHousehold, apiResponse, provideTestHttp } from '../../../testing';

describe('HouseholdService', () => {
  let service: HouseholdService;
  let http: HttpTestingController;
  const base = `${environment.apiUrl}/household`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...provideTestHttp()] });
    service = TestBed.inject(HouseholdService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('getMyHouseholds GETs /household and unwraps the list', () => {
    const list = [aHousehold({ id: 'h1' }), aHousehold({ id: 'h2' })];
    let out: unknown;
    service.getMyHouseholds().subscribe(r => (out = r));

    http.expectOne({ method: 'GET', url: base }).flush(apiResponse(list));

    expect(out).toEqual(list);
  });

  it('getMyHouseholds selects the first household when none is selected yet', () => {
    service.getMyHouseholds().subscribe();
    http.expectOne({ method: 'GET', url: base }).flush(apiResponse([aHousehold({ id: 'h1' }), aHousehold({ id: 'h2' })]));

    expect(service.getSelectedHousehold()?.id).toBe('h1');
  });

  it('getMyHouseholds keeps an existing selection', () => {
    service.selectHousehold(aHousehold({ id: 'chosen' }));
    service.getMyHouseholds().subscribe();
    http.expectOne({ method: 'GET', url: base }).flush(apiResponse([aHousehold({ id: 'h1' })]));

    expect(service.getSelectedHousehold()?.id).toBe('chosen');
  });

  it('getMyHouseholds leaves the selection empty when the user has no households', () => {
    service.getMyHouseholds().subscribe();
    http.expectOne({ method: 'GET', url: base }).flush(apiResponse([]));

    expect(service.getSelectedHousehold()).toBeNull();
  });

  it('getHousehold GETs /household/{id} and unwraps data', () => {
    let out: unknown;
    service.getHousehold('h1').subscribe(r => (out = r));

    http.expectOne({ method: 'GET', url: `${base}/h1` }).flush(apiResponse(aHousehold({ id: 'h1' })));

    expect((out as { id: string }).id).toBe('h1');
  });

  it('createHousehold POSTs { name } to /household, unwraps data and selects it', () => {
    let out: unknown;
    service.createHousehold({ name: 'Casa nova' }).subscribe(r => (out = r));

    const req = http.expectOne({ method: 'POST', url: base });
    expect(req.request.body).toEqual({ name: 'Casa nova' });
    req.flush(apiResponse(aHousehold({ id: 'new', name: 'Casa nova' })));

    expect((out as { id: string }).id).toBe('new');
    expect(service.getSelectedHousehold()?.id).toBe('new');
  });

  it('joinHousehold POSTs an empty body to /household/join/{code}, unwraps and selects it', () => {
    service.joinHousehold('ABC123').subscribe();

    const req = http.expectOne({ method: 'POST', url: `${base}/join/ABC123` });
    expect(req.request.body).toEqual({});
    req.flush(apiResponse(aHousehold({ id: 'joined' })));

    expect(service.getSelectedHousehold()?.id).toBe('joined');
  });

  it('selectHousehold and getSelectedHousehold do not touch HTTP', () => {
    const h = aHousehold({ id: 'x' });
    service.selectHousehold(h);

    expect(service.getSelectedHousehold()).toBe(h);
    http.expectNone(() => true);
  });

  it('selectedHousehold$ emits the household chosen by selectHousehold', () => {
    const seen: (string | undefined)[] = [];
    service.selectedHousehold$.subscribe(h => seen.push(h?.id));

    service.selectHousehold(aHousehold({ id: 'x' }));

    expect(seen).toEqual([undefined, 'x']);
  });

  it('propagates an HTTP error from getHousehold', () => {
    let status: number | undefined;
    service.getHousehold('nope').subscribe({ error: e => (status = e.status) });

    http.expectOne({ method: 'GET', url: `${base}/nope` }).flush('not found', { status: 404, statusText: 'Not Found' });

    expect(status).toBe(404);
  });
});

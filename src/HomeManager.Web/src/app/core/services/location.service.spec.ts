import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { LocationService } from './location.service';
import { apiResponse, provideTestHttp } from '../../../testing';

describe('LocationService', () => {
  let service: LocationService;
  let http: HttpTestingController;
  const api = environment.apiUrl;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...provideTestHttp()] });
    service = TestBed.inject(LocationService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('getLocations GETs /households/{id}/locations and unwraps data', () => {
    let out: unknown;
    service.getLocations('h1').subscribe(r => (out = r));
    http
      .expectOne({ method: 'GET', url: `${api}/households/h1/locations` })
      .flush(apiResponse([{ id: 'l1', name: 'Cozinha', householdId: 'h1' }]));
    expect(out).toEqual([{ id: 'l1', name: 'Cozinha', householdId: 'h1' }]);
  });

  it('getLocations returns [] when data is null', () => {
    let out: unknown;
    service.getLocations('h1').subscribe(r => (out = r));
    http.expectOne({ method: 'GET', url: `${api}/households/h1/locations` }).flush(apiResponse(null));
    expect(out).toEqual([]);
  });

  it('addLocation POSTs { name, icon } to /households/{id}/locations and unwraps data', () => {
    let out: unknown;
    service.addLocation('Sala', 'h1', 'sofa').subscribe(r => (out = r));

    const req = http.expectOne({ method: 'POST', url: `${api}/households/h1/locations` });
    expect(req.request.body).toEqual({ name: 'Sala', icon: 'sofa' });
    req.flush(apiResponse({ id: 'l2', name: 'Sala', householdId: 'h1' }));

    expect(out).toEqual({ id: 'l2', name: 'Sala', householdId: 'h1' });
  });

  it('addLocation sends icon as undefined (dropped by JSON) when not given', () => {
    service.addLocation('Sala', 'h1').subscribe();

    const req = http.expectOne({ method: 'POST', url: `${api}/households/h1/locations` });
    expect(req.request.body).toEqual({ name: 'Sala' });
    expect(JSON.stringify(req.request.body)).toBe('{"name":"Sala"}');
    req.flush(apiResponse({ id: 'l2' }));
  });

  it('updateLocation PUTs { name, icon } to /locations/{id} (no household segment)', () => {
    let out: unknown;
    service.updateLocation('l1', 'Quarto', 'bed').subscribe(r => (out = r));

    const req = http.expectOne({ method: 'PUT', url: `${api}/locations/l1` });
    expect(req.request.body).toEqual({ name: 'Quarto', icon: 'bed' });
    req.flush(apiResponse({ id: 'l1', name: 'Quarto' }));

    expect(out).toEqual({ id: 'l1', name: 'Quarto' });
  });

  it('deleteLocation sends DELETE to /locations/{id}', () => {
    let completed = false;
    service.deleteLocation('l1').subscribe({ complete: () => (completed = true) });
    http.expectOne({ method: 'DELETE', url: `${api}/locations/l1` }).flush(null);
    expect(completed).toBe(true);
  });
});

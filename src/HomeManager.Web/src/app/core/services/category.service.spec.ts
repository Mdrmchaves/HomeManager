import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { CategoryService } from './category.service';
import { apiResponse, provideTestHttp } from '../../../testing';

describe('CategoryService', () => {
  let service: CategoryService;
  let http: HttpTestingController;
  const api = environment.apiUrl;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...provideTestHttp()] });
    service = TestBed.inject(CategoryService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('getCategories GETs /households/{id}/categories without params when type is omitted', () => {
    let out: unknown;
    service.getCategories('h1').subscribe(r => (out = r));
    http
      .expectOne({ method: 'GET', url: `${api}/households/h1/categories` })
      .flush(apiResponse([{ id: 'c1', name: 'Mercado' }]));
    expect(out).toEqual([{ id: 'c1', name: 'Mercado' }]);
  });

  it('getCategories adds the type query parameter when given', () => {
    service.getCategories('h1', 'expense').subscribe();
    http
      .expectOne({ method: 'GET', url: `${api}/households/h1/categories?type=expense` })
      .flush(apiResponse([]));
  });

  it('getCategories returns [] when data is null', () => {
    let out: unknown;
    service.getCategories('h1').subscribe(r => (out = r));
    http.expectOne({ method: 'GET', url: `${api}/households/h1/categories` }).flush(apiResponse(null));
    expect(out).toEqual([]);
  });

  it('createCategory POSTs the body to /households/{id}/categories and unwraps data', () => {
    const body = { name: 'Lazer', type: 'expense' };
    let out: unknown;
    service.createCategory('h1', body).subscribe(r => (out = r));

    const req = http.expectOne({ method: 'POST', url: `${api}/households/h1/categories` });
    expect(req.request.body).toEqual(body);
    req.flush(apiResponse({ id: 'c2', name: 'Lazer' }));

    expect(out).toEqual({ id: 'c2', name: 'Lazer' });
  });

  it('updateCategory PUTs the body to /categories/{id} and unwraps data', () => {
    let out: unknown;
    service.updateCategory('c2', { name: 'Diversão' }).subscribe(r => (out = r));

    const req = http.expectOne({ method: 'PUT', url: `${api}/categories/c2` });
    expect(req.request.body).toEqual({ name: 'Diversão' });
    req.flush(apiResponse({ id: 'c2', name: 'Diversão' }));

    expect(out).toEqual({ id: 'c2', name: 'Diversão' });
  });

  it('deleteCategory sends DELETE to /categories/{id}', () => {
    let completed = false;
    service.deleteCategory('c2').subscribe({ complete: () => (completed = true) });
    http.expectOne({ method: 'DELETE', url: `${api}/categories/c2` }).flush(null);
    expect(completed).toBe(true);
  });
});

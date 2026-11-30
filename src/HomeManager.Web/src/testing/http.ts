import { EnvironmentProviders, Provider } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

/**
 * HttpClient + HttpTestingController providers. For interceptors, configure
 * `provideHttpClient(withInterceptors([...]))` yourself followed by `provideHttpClientTesting()`.
 * Usage: `TestBed.configureTestingModule({ providers: [...provideTestHttp()] })`,
 * then `TestBed.inject(HttpTestingController)`; call `verify()` in afterEach.
 */
export function provideTestHttp(): (Provider | EnvironmentProviders)[] {
  return [provideHttpClient(), provideHttpClientTesting()];
}

/** Wraps a payload as the API's ApiResponse<T>. */
export function apiResponse<T>(data: T, message = 'ok') {
  return { success: true, message, data, timestamp: '2026-06-15T15:00:00Z' };
}

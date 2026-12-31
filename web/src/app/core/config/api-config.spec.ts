import { TestBed } from '@angular/core/testing';
import {
  API_BASE_URL,
  buildApiUrl,
  resolveApiBaseUrl,
} from './api-config';

describe('API base URL configuration', () => {
  it('keeps relative /api URLs on the browser and internal absolute URLs on SSR', () => {
    expect(resolveApiBaseUrl('browser')).toBe('');
    expect(resolveApiBaseUrl('server', undefined)).toBe('http://127.0.0.1:5080');
    expect(resolveApiBaseUrl('server', 'http://api.internal:9000/')).toBe(
      'http://api.internal:9000',
    );
  });

  it('builds clean URLs without double slashes', () => {
    expect(buildApiUrl('', '/api/v1/works')).toBe('/api/v1/works');
    expect(buildApiUrl('http://127.0.0.1:5080/', 'api/v1/works/slug-1')).toBe(
      'http://127.0.0.1:5080/api/v1/works/slug-1',
    );
  });

  it('provides a relative base URL in the browser TestBed environment', () => {
    expect(TestBed.inject(API_BASE_URL)).toBe('');
  });
});

import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { UnsafeApiService } from './unsafe-api.service';

describe('UnsafeApiService', () => {
  let api: UnsafeApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(UnsafeApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('refreshes a stale token once and preserves command headers on retry', () => {
    let received: { ok: boolean } | undefined;
    api.send<{ ok: boolean }>('POST', '/api/v1/moderation/moratoriums', { reason: 'test' }, {
      'Idempotency-Key': 'angular-command-key',
    }).subscribe((value) => (received = value));

    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'stale-token' });
    const rejected = http.expectOne('/api/v1/moderation/moratoriums');
    expect(rejected.request.headers.get('X-XSRF-TOKEN')).toBe('stale-token');
    expect(rejected.request.headers.get('Idempotency-Key')).toBe('angular-command-key');
    rejected.flush(
      { code: 'antiforgery_validation_failed' },
      { status: 400, statusText: 'Bad Request' },
    );

    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'fresh-token' });
    const retried = http.expectOne('/api/v1/moderation/moratoriums');
    expect(retried.request.headers.get('X-XSRF-TOKEN')).toBe('fresh-token');
    expect(retried.request.headers.get('Idempotency-Key')).toBe('angular-command-key');
    expect(retried.request.body).toEqual({ reason: 'test' });
    retried.flush({ ok: true });
    expect(received).toEqual({ ok: true });
  });
});

import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ModerationApiService } from './moderation-api.service';
import { CreateMoratoriumRequest } from './moderation.models';

function request(indefinite: boolean): CreateMoratoriumRequest {
  return {
    targetType: 'part',
    targetId: 'part-1',
    reasonCode: 'rights-claim',
    reasonText: 'Проверка основания жалобы',
    durationHours: indefinite ? null : 48,
    isIndefinite: indefinite,
  };
}

describe('ModerationApiService', () => {
  let api: ModerationApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ModerationApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('sends an indefinite moratorium with null duration, XSRF and idempotency headers', () => {
    api.createMoratorium(request(true), 'create-key').subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-1' });
    const call = http.expectOne('/api/v1/moderation/moratoriums');
    expect(call.request.method).toBe('POST');
    expect(call.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-1');
    expect(call.request.headers.get('Idempotency-Key')).toBe('create-key');
    expect(call.request.body).toMatchObject({ durationHours: null, isIndefinite: true });
    call.flush({});
  });

  it('sends the exact 48 hour duration for the finite preset', () => {
    api.createMoratorium(request(false)).subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-1' });
    const call = http.expectOne('/api/v1/moderation/moratoriums');
    expect(call.request.body).toMatchObject({ durationHours: 48, isIndefinite: false });
    call.flush({});
  });

  it('does not retry a business validation 400 or refresh XSRF', () => {
    let status = 0;
    api.createMoratorium(request(false)).subscribe({ error: (error) => (status = error.status) });
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'valid' });
    http.expectOne('/api/v1/moderation/moratoriums').flush(
      { code: 'moratorium_duration_out_of_range', detail: 'Invalid duration' },
      { status: 400, statusText: 'Bad Request' },
    );
    http.expectNone('/api/v1/auth/antiforgery');
    http.expectNone('/api/v1/moderation/moratoriums');
    expect(status).toBe(400);
  });

  it('retries only once after the exact antiforgery error', () => {
    api.createMoratorium(request(false)).subscribe({ error: () => undefined });
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'stale' });
    http.expectOne('/api/v1/moderation/moratoriums').flush(
      { code: 'antiforgery_validation_failed' },
      { status: 400, statusText: 'Bad Request' },
    );
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'fresh' });
    const repeated = http.expectOne('/api/v1/moderation/moratoriums');
    expect(repeated.request.headers.get('X-XSRF-TOKEN')).toBe('fresh');
    repeated.flush({ code: 'antiforgery_validation_failed' }, { status: 400, statusText: 'Bad Request' });
    http.expectNone('/api/v1/auth/antiforgery');
    http.expectNone('/api/v1/moderation/moratoriums');
  });

  it('uses only non-empty moratorium query parameters', () => {
    api.listMoratoriums({ activeOnly: true, targetType: 'work', targetId: 'work-1' }).subscribe();
    const call = http.expectOne((request) => request.url === '/api/v1/moderation/moratoriums');
    expect(call.request.params.get('activeOnly')).toBe('true');
    expect(call.request.params.get('targetType')).toBe('work');
    expect(call.request.params.get('targetId')).toBe('work-1');
    call.flush([]);
  });
});

import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CopyrightApiService } from './copyright-api.service';
import { SubmitCopyrightCaseRequest } from './copyright.models';

const submission: SubmitCopyrightCaseRequest = {
  claimantPublicName: 'Заявитель',
  claimantEmail: ' claimant@example.com ',
  claimedWorkTitle: 'Оригинал',
  firstPublicationSource: 'Издание',
  rightsBasis: 'Автор оригинала',
  targets: [{ url: '/works/original' }],
  evidenceReferences: [],
  declarationVersion: '1.0',
  declarationSignature: 'Заявитель',
  goodFaithConfirmed: true,
  authorityConfirmed: true,
  sharingSummaryConfirmed: true,
  jurisdictionProfile: 'general',
  website: '',
};

describe('CopyrightApiService', () => {
  let api: CopyrightApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(CopyrightApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('submits a case with both Idempotency-Key and XSRF and no token in URL', () => {
    api.submitCase(submission, 'case-key').subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-case' });
    const call = http.expectOne('/api/v1/public/copyright/cases');
    expect(call.request.headers.get('Idempotency-Key')).toBe('case-key');
    expect(call.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-case');
    expect(call.request.body).toMatchObject({ declarationVersion: '1.0', sharingSummaryConfirmed: true });
    expect(call.request.url).not.toContain('accessToken=');
    expect(call.request.url).not.toContain('token=');
    call.flush({});
  });

  it('passes a case token only in X-Case-Access-Token', () => {
    api.getCaseView('CR-1', 'SECRET-TOKEN').subscribe();
    const call = http.expectOne('/api/v1/public/copyright/cases/CR-1/view');
    expect(call.request.headers.get('X-Case-Access-Token')).toBe('SECRET-TOKEN');
    expect(call.request.url).not.toContain('SECRET-TOKEN');
    call.flush({});
  });

  it('omits X-Case-Access-Token when access token is absent', () => {
    api.getCaseView('CR-1', null).subscribe();
    const call = http.expectOne('/api/v1/public/copyright/cases/CR-1/view');
    expect(call.request.headers.has('X-Case-Access-Token')).toBe(false);
    call.flush({});
  });

  it('uploads evidence as FormData without manual Content-Type', () => {
    const file = new File(['plain text'], 'proof.txt', { type: 'text/plain' });
    api.uploadEvidence('CR-1', file, 'CASE-SECRET').subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-file' });
    const call = http.expectOne('/api/v1/public/copyright/cases/CR-1/evidence');
    expect(call.request.method).toBe('POST');
    expect(call.request.body instanceof FormData).toBe(true);
    expect(((call.request.body as FormData).get('file') as File).name).toBe(file.name);
    expect(((call.request.body as FormData).get('file') as File).type).toBe(file.type);
    expect(call.request.headers.has('Content-Type')).toBe(false);
    expect(call.request.headers.get('X-Case-Access-Token')).toBe('CASE-SECRET');
    expect(call.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-file');
    call.flush({});
  });

  it('downloads evidence as Blob with the case token header', () => {
    let result: Blob | undefined;
    api.downloadEvidence('evidence-1', 'CASE-SECRET').subscribe((blob) => (result = blob));
    const call = http.expectOne('/api/v1/copyright/evidence/evidence-1/download');
    expect(call.request.method).toBe('GET');
    expect(call.request.responseType).toBe('blob');
    expect(call.request.headers.get('X-Case-Access-Token')).toBe('CASE-SECRET');
    call.flush(new Blob(['proof']));
    expect(result).toBeInstanceOf(Blob);
  });

  it('sends staff restriction with expectedVersion and Idempotency-Key', () => {
    api.staffRestriction('case-id', {
      expectedVersion: 3,
      mode: 'temporaryMoratorium',
      reasonText: 'Проверка основания',
      durationHours: null,
      isIndefinite: true,
    }, 'restriction-key').subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-staff' });
    const call = http.expectOne('/api/v1/copyright/cases/case-id/restriction');
    expect(call.request.headers.get('Idempotency-Key')).toBe('restriction-key');
    expect(call.request.body).toMatchObject({ expectedVersion: 3, durationHours: null, isIndefinite: true });
    call.flush({});
  });

  it('shares evidence with an empty body and no required Idempotency-Key', () => {
    api.staffShareEvidence('evidence-1').subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-share' });
    const call = http.expectOne('/api/v1/copyright/evidence/evidence-1/share');
    expect(call.request.body).toEqual({});
    expect(call.request.headers.has('Idempotency-Key')).toBe(false);
    call.flush({});
  });

  it('resolves a case appeal at the appeal route with the case version', () => {
    api.staffResolveCaseAppeal('appeal-1', {
      expectedVersion: 7,
      decision: 'accepted',
      note: 'Ошибочное ограничение',
    }, 'appeal-key').subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-appeal' });
    const call = http.expectOne('/api/v1/copyright/appeals/appeal-1/resolve');
    expect(call.request.body).toEqual({
      expectedVersion: 7,
      decision: 'accepted',
      note: 'Ошибочное ограничение',
    });
    expect(call.request.headers.get('Idempotency-Key')).toBe('appeal-key');
    call.flush({});
  });
});

import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RecommendationApiService } from './recommendation-api.service';

describe('RecommendationApiService', () => {
  let api: RecommendationApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(RecommendationApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('gets the public for-you feed with the requested limit and no XSRF request', () => {
    let personalized: boolean | undefined;
    api.getForYou(12).subscribe((feed) => (personalized = feed.isPersonalized));
    const request = http.expectOne(
      (candidate) => candidate.url === '/api/v1/recommendations/for-you',
    );
    expect(request.request.method).toBe('GET');
    expect(request.request.urlWithParams).toContain('limit=12');
    expect(request.request.headers.get('X-XSRF-TOKEN')).toBeNull();
    request.flush({ items: [], isPersonalized: false, coldStartReason: 'cold' });
    http.expectNone('/api/v1/auth/antiforgery');
    expect(personalized).toBe(false);
  });

  it('gets recommendations for an encoded work id with a limit', () => {
    api.getForWork('work/id', 6).subscribe();
    const request = http.expectOne(
      '/api/v1/recommendations/works/work%2Fid?limit=6',
    );
    expect(request.request.method).toBe('GET');
    request.flush({ items: [], isPersonalized: true, coldStartReason: null });
  });

  it('sends notInterested feedback with an explicit XSRF header', () => {
    api.setFeedback('work-1', 'notInterested').subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-1' });
    const request = http.expectOne('/api/v1/recommendations/works/work-1/feedback');
    expect(request.request.method).toBe('PUT');
    expect(request.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-1');
    expect(request.request.body).toEqual({ feedback: 'notInterested' });
    request.flush({ workId: 'work-1', feedback: 'notInterested', updatedAt: '2026-12-31' });
  });

  it('sends a literal null feedback value to restore a work', () => {
    api.setFeedback('work-1', null).subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-1' });
    const request = http.expectOne('/api/v1/recommendations/works/work-1/feedback');
    expect(request.request.body).toEqual({ feedback: null });
    request.flush({ workId: 'work-1', feedback: null, updatedAt: '2026-12-31' });
  });

  it('does not repeat a business 400 feedback request', () => {
    let receivedError: unknown;
    api.setFeedback('work-1', 'notInterested').subscribe({
      error: (error: unknown) => (receivedError = error),
    });
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-1' });
    http
      .expectOne('/api/v1/recommendations/works/work-1/feedback')
      .flush(
        { code: 'invalid_feedback_value' },
        { status: 400, statusText: 'Bad Request' },
      );
    http.expectNone('/api/v1/recommendations/works/work-1/feedback');
    http.expectNone('/api/v1/auth/antiforgery');
    expect(receivedError).toMatchObject({ status: 400 });
  });

  it('gets the not-interested list', () => {
    let count = -1;
    api.getNotInterested().subscribe((response) => (count = response.items.length));
    const request = http.expectOne('/api/v1/recommendations/not-interested');
    expect(request.request.method).toBe('GET');
    request.flush({ items: [{ workId: 'work-1', createdAt: '2026-12-31', work: null }] });
    expect(count).toBe(1);
  });
});

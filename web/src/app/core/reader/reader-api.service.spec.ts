import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ReaderApiService } from './reader-api.service';

describe('ReaderApiService', () => {
  let api: ReaderApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ReaderApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('uses the exact reader and library routes', () => {
    api.getReaderWork('work 1').subscribe();
    http.expectOne('/api/v1/reader/works/work%201').flush({});
    api.getPartContent('w1', 'p1').subscribe();
    http.expectOne('/api/v1/reader/works/w1/parts/p1/content').flush({});
    api.getLibraryItems('reading').subscribe();
    http.expectOne('/api/v1/library/items?shelf=reading').flush([]);
    api.getNotifications().subscribe();
    http.expectOne('/api/v1/library/notifications').flush({ unreadCount: 0, items: [] });
  });

  it('sends XSRF explicitly and retries only an antiforgery failure', () => {
    api.markNotificationsRead(undefined, true).subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'stale' });
    http.expectOne('/api/v1/library/notifications/read').flush(
      { code: 'antiforgery_validation_failed' },
      { status: 400, statusText: 'Bad Request' },
    );
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'fresh' });
    const repeated = http.expectOne('/api/v1/library/notifications/read');
    expect(repeated.request.headers.get('X-XSRF-TOKEN')).toBe('fresh');
    expect(repeated.request.body).toEqual({ ids: null, all: true });
    repeated.flush({ unreadCount: 0 });
  });

  it('accepts a null overall progress when only part progress exists', () => {
    let received: unknown;
    api.getReadingProgress().subscribe((value) => (received = value));
    http.expectOne('/api/v1/reading/progress').flush([
      {
        workId: 'w1',
        completedAt: null,
        completedPartsCount: 0,
        totalPartsCount: 1,
        overallProgress: null,
      },
    ]);
    expect(received).toEqual([
      {
        workId: 'w1',
        completedAt: null,
        completedPartsCount: 0,
        totalPartsCount: 1,
        overallProgress: null,
      },
    ]);
  });

  it('does not retry a business validation error', () => {
    let received: unknown;
    api.setSubscription('author-1', true).subscribe({ error: (error) => (received = error) });
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'valid' });
    http.expectOne('/api/v1/library/subscriptions/author-1').flush(
      { code: 'validation_failed' },
      { status: 400, statusText: 'Bad Request' },
    );
    expect(received).toMatchObject({ status: 400 });
    http.expectNone('/api/v1/library/subscriptions/author-1');
  });
});

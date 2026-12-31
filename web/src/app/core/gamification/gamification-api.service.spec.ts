import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { GamificationApiService } from './gamification-api.service';

describe('GamificationApiService', () => {
  let api: GamificationApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(GamificationApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('gets only the current user gamification DTO', () => {
    api.getMyGamification().subscribe();
    const request = http.expectOne('/api/v1/gamification/me');
    expect(request.request.method).toBe('GET');
    expect(request.request.headers.get('X-XSRF-TOKEN')).toBeNull();
    request.flush({
      settings: { achievementsEnabled: true, showPublic: false },
      totals: { activeHours: 0, completedWorks: 0, distinctPurchasedWorks: 0, distinctSupportedAuthors: 0, readAuthors: 0 },
      achievements: [],
      readingMap: [],
    });
  });

  it('sends only the supplied settings field with XSRF', () => {
    api.updateSettings({ showPublic: true }).subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-1' });
    const request = http.expectOne('/api/v1/gamification/settings');
    expect(request.request.method).toBe('PUT');
    expect(request.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-1');
    expect(request.request.body).toEqual({ showPublic: true });
    expect(request.request.body).not.toHaveProperty('achievementsEnabled');
    request.flush({ achievementsEnabled: true, showPublic: true });
  });

  it('does not repeat a non-antiforgery settings 400', () => {
    let receivedError: unknown;
    api.updateSettings({ achievementsEnabled: false }).subscribe({
      error: (error: unknown) => (receivedError = error),
    });
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-1' });
    http.expectOne('/api/v1/gamification/settings').flush(
      { code: 'invalid_settings' },
      { status: 400, statusText: 'Bad Request' },
    );
    http.expectNone('/api/v1/gamification/settings');
    http.expectNone('/api/v1/auth/antiforgery');
    expect(receivedError).toMatchObject({ status: 400 });
  });

  it('gets public achievements for an encoded user id', () => {
    api.getPublicAchievements('user/id').subscribe();
    const request = http.expectOne('/api/v1/users/user%2Fid/achievements');
    expect(request.request.method).toBe('GET');
    request.flush({ visible: false, userDisplayName: null, earnedCount: 0, achievements: [] });
  });
});

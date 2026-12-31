import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MediaUploadTicket, StudioVersionDto } from './studio.models';
import { StudioApiService } from './studio-api.service';

const version: StudioVersionDto = {
  id: 'version-1',
  versionNumber: 1,
  createdAt: '2026-12-31T10:00:00Z',
  changeSummary: '',
  isCurrentPublished: false,
  isDraft: true,
  workPartId: 'part-1',
  workId: 'work-1',
  blocks: [],
};

describe('StudioApiService', () => {
  let api: StudioApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(StudioApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('gets XSRF once, sends it explicitly on draft PUT and reuses the cache', () => {
    api.saveDraft('part-1', []).subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-1' });
    const first = http.expectOne('/api/v1/studio/parts/part-1/draft');
    expect(first.request.method).toBe('PUT');
    expect(first.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-1');
    first.flush(version);

    api.saveDraft('part-1', []).subscribe();
    http.expectNone('/api/v1/auth/antiforgery');
    const second = http.expectOne('/api/v1/studio/parts/part-1/draft');
    expect(second.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-1');
    second.flush(version);
  });

  it('refreshes a rejected token once and repeats the unsafe request', () => {
    api.saveDraft('part-1', []).subscribe();
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'stale' });
    http
      .expectOne('/api/v1/studio/parts/part-1/draft')
      .flush(
        { title: 'Antiforgery validation failed', code: 'antiforgery_validation_failed' },
        { status: 400, statusText: 'Bad Request' },
      );

    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'fresh' });
    const repeated = http.expectOne('/api/v1/studio/parts/part-1/draft');
    expect(repeated.request.headers.get('X-XSRF-TOKEN')).toBe('fresh');
    repeated.flush(version);
  });

  it('does not repeat a business 400 or refresh XSRF for it', () => {
    let receivedError: unknown;
    api.saveDraft('part-1', []).subscribe({
      error: (error: unknown) => (receivedError = error),
    });
    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'valid-xsrf' });
    http
      .expectOne('/api/v1/studio/parts/part-1/draft')
      .flush(
        { title: 'Invalid draft', code: 'duplicate_block_id' },
        { status: 400, statusText: 'Bad Request' },
      );

    http.expectNone('/api/v1/auth/antiforgery');
    http.expectNone('/api/v1/studio/parts/part-1/draft');
    expect(receivedError).toMatchObject({ status: 400 });

    api.saveDraft('part-1', []).subscribe();
    http.expectNone('/api/v1/auth/antiforgery');
    http
      .expectOne('/api/v1/studio/parts/part-1/draft')
      .flush(version, { status: 200, statusText: 'OK' });
  });

  it('sends direct storage upload without our XSRF header or credentials', () => {
    const ticket: MediaUploadTicket = {
      asset: {
        id: 'media-1',
        ownerUserId: 'user-1',
        sourceType: 'managedS3',
        url: '/api/v1/media/media-1/file',
        contentType: 'image/png',
        sizeBytes: 3,
        width: null,
        height: null,
        sha256: null,
        alt: 'Alt',
        caption: '',
        source: '',
        rights: 'Моё фото',
        status: 'pendingUpload',
        isPrivate: true,
        isExternal: false,
        createdAt: '2026-12-31T10:00:00Z',
      },
      uploadUrl: 'https://storage.example.com/upload/presigned',
      expiresAt: '2026-12-31T10:10:00Z',
      headers: { 'Content-Type': 'image/png' },
    };
    api
      .uploadImageToStorage(ticket, new File(['png'], 'image.png', { type: 'image/png' }))
      .subscribe();
    const upload = http.expectOne(ticket.uploadUrl);
    expect(upload.request.method).toBe('PUT');
    expect(upload.request.headers.get('X-XSRF-TOKEN')).toBeNull();
    expect(upload.request.headers.get('Content-Type')).toBe('image/png');
    expect(upload.request.withCredentials).toBe(false);
    expect(upload.request.responseType).toBe('text');
    upload.flush('');
  });
});

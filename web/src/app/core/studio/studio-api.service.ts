import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, switchMap, throwError } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../config/api-config';
import {
  CreateStudioWorkRequest,
  DeletionPreviewDto,
  DeletionResult,
  ExternalMediaRequest,
  MediaAssetDto,
  MediaUploadTicket,
  ModerationSubmissionDetailResponse,
  RequestMediaUpload,
  StudioBlockDto,
  StudioPartDetailResponse,
  StudioPartDto,
  StudioVersionDto,
  StudioWorkDetailResponse,
  StudioWorkDto,
  SubmissionQueueItemDto,
  SubmitReviewRequest,
  UpdateStudioWorkRequest,
} from './studio.models';

interface AntiforgeryResponse {
  token: string;
}

interface HardDeleteRequest {
  confirmationToken: string;
  exactTitle: string;
  password?: string | null;
  reauthToken?: string | null;
}

@Injectable({ providedIn: 'root' })
export class StudioApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private xsrfToken: string | null = null;

  getWorks(): Observable<StudioWorkDto[]> {
    return this.http.get<StudioWorkDto[]>(this.url('/api/v1/studio/works'));
  }

  createWork(request: CreateStudioWorkRequest): Observable<StudioWorkDto> {
    return this.withXsrf('POST', '/api/v1/studio/works', request);
  }

  getWork(workId: string): Observable<StudioWorkDetailResponse> {
    return this.http.get<StudioWorkDetailResponse>(
      this.url(`/api/v1/studio/works/${encodeURIComponent(workId)}`),
    );
  }

  updateWork(workId: string, request: UpdateStudioWorkRequest): Observable<StudioWorkDto> {
    return this.withXsrf('PUT', `/api/v1/studio/works/${encodeURIComponent(workId)}`, request);
  }

  submitReview(workId: string, request: SubmitReviewRequest): Observable<StudioWorkDto> {
    return this.withXsrf(
      'POST',
      `/api/v1/studio/works/${encodeURIComponent(workId)}/submit-review`,
      request,
    );
  }

  createPart(workId: string, title: string, isPreview = false): Observable<StudioPartDto> {
    return this.withXsrf('POST', `/api/v1/studio/works/${encodeURIComponent(workId)}/parts`, {
      title,
      isPreview,
    });
  }

  updatePart(
    partId: string,
    request: { title?: string; slug?: string | null; isPreview?: boolean },
  ): Observable<StudioPartDto> {
    return this.withXsrf('PUT', `/api/v1/studio/parts/${encodeURIComponent(partId)}`, request);
  }

  movePart(partId: string, direction: 'up' | 'down'): Observable<StudioPartDto[]> {
    return this.withXsrf('POST', `/api/v1/studio/parts/${encodeURIComponent(partId)}/move`, {
      direction,
    });
  }

  getPart(partId: string): Observable<StudioPartDetailResponse> {
    return this.http.get<StudioPartDetailResponse>(
      this.url(`/api/v1/studio/parts/${encodeURIComponent(partId)}`),
    );
  }

  saveDraft(
    partId: string,
    blocks: StudioBlockDto[],
    changeSummary = '',
  ): Observable<StudioVersionDto> {
    return this.withXsrf('PUT', `/api/v1/studio/parts/${encodeURIComponent(partId)}/draft`, {
      blocks: blocks.map((block) => ({ ...block })),
      changeSummary,
    });
  }

  getVersion(partId: string, versionId: string): Observable<StudioVersionDto> {
    return this.http.get<StudioVersionDto>(
      this.url(
        `/api/v1/studio/parts/${encodeURIComponent(partId)}/versions/${encodeURIComponent(versionId)}`,
      ),
    );
  }

  restoreVersion(partId: string, versionId: string): Observable<StudioVersionDto> {
    return this.withXsrf(
      'POST',
      `/api/v1/studio/parts/${encodeURIComponent(partId)}/restore-version`,
      { versionId },
    );
  }

  softDeleteWork(workId: string, reason: string | null): Observable<StudioWorkDto> {
    return this.withXsrf('POST', `/api/v1/studio/works/${encodeURIComponent(workId)}/soft-delete`, {
      reason,
    });
  }

  restoreWork(workId: string): Observable<StudioWorkDto> {
    return this.withXsrf('POST', `/api/v1/studio/works/${encodeURIComponent(workId)}/restore`, {});
  }

  softDeletePart(partId: string, reason: string | null): Observable<StudioPartDto> {
    return this.withXsrf('POST', `/api/v1/studio/parts/${encodeURIComponent(partId)}/soft-delete`, {
      reason,
    });
  }

  restorePart(partId: string): Observable<StudioPartDto> {
    return this.withXsrf('POST', `/api/v1/studio/parts/${encodeURIComponent(partId)}/restore`, {});
  }

  deletionPreview(
    targetKind: 'work' | 'part',
    targetId: string,
    mode: 'soft' | 'hard',
  ): Observable<DeletionPreviewDto> {
    const path = targetKind === 'work' ? 'works' : 'parts';
    return this.withXsrf(
      'POST',
      `/api/v1/studio/${path}/${encodeURIComponent(targetId)}/deletion-preview`,
      { mode },
    );
  }

  hardDeleteWork(workId: string, request: HardDeleteRequest): Observable<DeletionResult> {
    return this.withXsrf(
      'POST',
      `/api/v1/studio/works/${encodeURIComponent(workId)}/hard-delete`,
      request,
    );
  }

  hardDeletePart(partId: string, request: HardDeleteRequest): Observable<DeletionResult> {
    return this.withXsrf(
      'POST',
      `/api/v1/studio/parts/${encodeURIComponent(partId)}/hard-delete`,
      request,
    );
  }

  requestUploadTicket(request: RequestMediaUpload): Observable<MediaUploadTicket> {
    return this.withXsrf('POST', '/api/v1/media/uploads', request);
  }

  completeMedia(assetId: string): Observable<MediaAssetDto> {
    return this.withXsrf('POST', `/api/v1/media/${encodeURIComponent(assetId)}/complete`, {});
  }

  createExternalMedia(request: ExternalMediaRequest): Observable<MediaAssetDto> {
    return this.withXsrf('POST', '/api/v1/media/external', request);
  }

  setMediaVisibility(assetId: string, isPrivate: boolean): Observable<MediaAssetDto> {
    return this.withXsrf('POST', `/api/v1/media/${encodeURIComponent(assetId)}/visibility`, {
      isPrivate,
    });
  }

  getMedia(assetId: string): Observable<MediaAssetDto> {
    return this.http.get<MediaAssetDto>(this.url(`/api/v1/media/${encodeURIComponent(assetId)}`));
  }

  uploadImageToStorage(ticket: MediaUploadTicket, file: File): Observable<void> {
    return this.http
      .put(ticket.uploadUrl, file, {
        headers: new HttpHeaders(ticket.headers || {}),
        withCredentials: false,
        responseType: 'text',
      })
      .pipe(map(() => void 0));
  }

  getModerationSubmissions(): Observable<SubmissionQueueItemDto[]> {
    return this.http.get<SubmissionQueueItemDto[]>(this.url('/api/v1/moderation/submissions'));
  }

  getModerationSubmission(workId: string): Observable<ModerationSubmissionDetailResponse> {
    return this.http.get<ModerationSubmissionDetailResponse>(
      this.url(`/api/v1/moderation/submissions/${encodeURIComponent(workId)}`),
    );
  }

  approveSubmission(workId: string, note: string | null = null): Observable<StudioWorkDto> {
    return this.withXsrf(
      'POST',
      `/api/v1/moderation/submissions/${encodeURIComponent(workId)}/approve`,
      { note },
    );
  }

  rejectSubmission(workId: string, reason: string): Observable<StudioWorkDto> {
    return this.withXsrf(
      'POST',
      `/api/v1/moderation/submissions/${encodeURIComponent(workId)}/reject`,
      { reason },
    );
  }

  clearXsrfToken(): void {
    this.xsrfToken = null;
  }

  private ensureToken(): Observable<string> {
    if (this.xsrfToken) {
      return of(this.xsrfToken);
    }
    return this.http.get<AntiforgeryResponse>(this.url('/api/v1/auth/antiforgery')).pipe(
      map(({ token }) => {
        this.xsrfToken = token;
        return token;
      }),
    );
  }

  private withXsrf<T>(
    method: 'POST' | 'PUT',
    path: string,
    body: unknown,
    retried = false,
  ): Observable<T> {
    return this.ensureToken().pipe(
      switchMap((token) =>
        this.http.request<T>(method, this.url(path), {
          body,
          headers: new HttpHeaders({ 'X-XSRF-TOKEN': token }),
        }),
      ),
      catchError((error: HttpErrorResponse) => {
        if (
          error.status === 400 &&
          error.error?.code === 'antiforgery_validation_failed' &&
          !retried
        ) {
          this.xsrfToken = null;
          return this.withXsrf<T>(method, path, body, true);
        }
        return throwError(() => error);
      }),
    );
  }

  private url(path: string): string {
    return apiUrl(path, this.baseUrl);
  }
}

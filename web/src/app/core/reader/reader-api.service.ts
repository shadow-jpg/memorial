import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, switchMap, throwError } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../config/api-config';
import {
  ActiveReadingIntervalInputDto,
  ActivitySyncResponseDto,
  AuthorSubscriptionDto,
  LibraryHistoryItemDto,
  LibraryItemDto,
  LibraryShelf,
  NotificationsResponseDto,
  PositionCommandDto,
  PositionDto,
  PositionSyncResponseDto,
  ReaderPartContentDto,
  ReaderWorkDto,
  ReadingProgressDto,
} from './reader.models';

interface AntiforgeryResponse {
  token: string;
}

@Injectable({ providedIn: 'root' })
export class ReaderApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private xsrfToken: string | null = null;

  getReaderWork(workId: string): Observable<ReaderWorkDto> {
    return this.http.get<ReaderWorkDto>(this.url(`/api/v1/reader/works/${encodeURIComponent(workId)}`));
  }

  getPartContent(workId: string, partId: string): Observable<ReaderPartContentDto> {
    return this.http.get<ReaderPartContentDto>(
      this.url(
        `/api/v1/reader/works/${encodeURIComponent(workId)}/parts/${encodeURIComponent(partId)}/content`,
      ),
    );
  }

  getPositions(since?: string): Observable<PositionDto[]> {
    const params = since ? new HttpParams().set('since', since) : undefined;
    return this.http.get<PositionDto[]>(this.url('/api/v1/reading/positions'), { params });
  }

  getReadingProgress(): Observable<ReadingProgressDto[]> {
    return this.http.get<ReadingProgressDto[]>(this.url('/api/v1/reading/progress'));
  }

  syncPositions(commands: PositionCommandDto[]): Observable<PositionSyncResponseDto> {
    return this.withXsrf('POST', '/api/v1/reading/sync', { commands });
  }

  sendActivity(intervals: ActiveReadingIntervalInputDto[]): Observable<ActivitySyncResponseDto> {
    return this.withXsrf('POST', '/api/v1/reading/activity', { intervals });
  }

  getLibraryItems(shelf?: LibraryShelf): Observable<LibraryItemDto[]> {
    const params = shelf ? new HttpParams().set('shelf', shelf) : undefined;
    return this.http.get<LibraryItemDto[]>(this.url('/api/v1/library/items'), { params });
  }

  getFavorites(): Observable<LibraryItemDto[]> {
    return this.http.get<LibraryItemDto[]>(this.url('/api/v1/library/favorites'));
  }

  setLibraryItem(
    workId: string,
    changes: { shelf?: LibraryShelf; isFavorite?: boolean },
  ): Observable<LibraryItemDto> {
    return this.withXsrf(
      'PUT',
      `/api/v1/library/items/${encodeURIComponent(workId)}`,
      changes,
    );
  }

  removeLibraryItem(workId: string): Observable<{ removed: boolean }> {
    return this.withXsrf(
      'POST',
      `/api/v1/library/items/${encodeURIComponent(workId)}/remove`,
      {},
    );
  }

  getHistory(): Observable<LibraryHistoryItemDto[]> {
    return this.http.get<LibraryHistoryItemDto[]>(this.url('/api/v1/library/history'));
  }

  setSubscription(
    authorId: string,
    subscribed: boolean,
  ): Observable<{ authorId: string; subscribed: boolean }> {
    return this.withXsrf(
      'PUT',
      `/api/v1/library/subscriptions/${encodeURIComponent(authorId)}`,
      { subscribed },
    );
  }

  getSubscriptions(): Observable<AuthorSubscriptionDto[]> {
    return this.http.get<AuthorSubscriptionDto[]>(this.url('/api/v1/library/subscriptions'));
  }

  getNotifications(): Observable<NotificationsResponseDto> {
    return this.http.get<NotificationsResponseDto>(this.url('/api/v1/library/notifications'));
  }

  markNotificationsRead(ids?: string[], all = false): Observable<{ unreadCount: number }> {
    return this.withXsrf('POST', '/api/v1/library/notifications/read', {
      ids: ids ?? null,
      all,
    });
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

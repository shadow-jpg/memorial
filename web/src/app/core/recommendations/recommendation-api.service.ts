import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, switchMap, throwError } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../config/api-config';
import {
  FeedbackResponseDto,
  NotInterestedItemDto,
  RecommendationFeedDto,
} from './recommendation.models';

interface AntiforgeryResponse {
  token: string;
}

@Injectable({ providedIn: 'root' })
export class RecommendationApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private xsrfToken: string | null = null;

  getForYou(limit = 12): Observable<RecommendationFeedDto> {
    return this.http.get<RecommendationFeedDto>(this.url('/api/v1/recommendations/for-you'), {
      params: new HttpParams().set('limit', String(limit)),
    });
  }

  getForWork(workId: string, limit = 6): Observable<RecommendationFeedDto> {
    return this.http.get<RecommendationFeedDto>(
      this.url(`/api/v1/recommendations/works/${encodeURIComponent(workId)}`),
      { params: new HttpParams().set('limit', String(limit)) },
    );
  }

  setFeedback(
    workId: string,
    feedback: 'notInterested' | null,
  ): Observable<FeedbackResponseDto> {
    return this.withXsrf(
      'PUT',
      `/api/v1/recommendations/works/${encodeURIComponent(workId)}/feedback`,
      { feedback },
    );
  }

  getNotInterested(): Observable<{ items: NotInterestedItemDto[] }> {
    return this.http.get<{ items: NotInterestedItemDto[] }>(
      this.url('/api/v1/recommendations/not-interested'),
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
    method: 'PUT',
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

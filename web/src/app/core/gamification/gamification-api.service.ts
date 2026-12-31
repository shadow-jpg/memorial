import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, switchMap, throwError } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../config/api-config';
import {
  GamificationMeDto,
  GamificationSettingsDto,
  GamificationSettingsPatch,
  PublicAchievementsDto,
} from './gamification.models';

interface AntiforgeryResponse {
  token: string;
}

@Injectable({ providedIn: 'root' })
export class GamificationApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private xsrfToken: string | null = null;

  getMyGamification(): Observable<GamificationMeDto> {
    return this.http.get<GamificationMeDto>(this.url('/api/v1/gamification/me'));
  }

  updateSettings(patch: GamificationSettingsPatch): Observable<GamificationSettingsDto> {
    return this.withXsrf('PUT', '/api/v1/gamification/settings', patch);
  }

  getPublicAchievements(userId: string): Observable<PublicAchievementsDto> {
    return this.http.get<PublicAchievementsDto>(
      this.url(`/api/v1/users/${encodeURIComponent(userId)}/achievements`),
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

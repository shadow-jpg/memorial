import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, switchMap, throwError } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../config/api-config';

interface AntiforgeryResponse {
  token: string;
}

@Injectable({ providedIn: 'root' })
export class UnsafeApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private xsrfToken: string | null = null;

  send<T>(
    method: 'POST' | 'PUT',
    path: string,
    body: unknown,
    extraHeaders: Record<string, string> = {},
    retried = false,
  ): Observable<T> {
    return this.ensureToken().pipe(
      switchMap((token) =>
        this.http.request<T>(method, apiUrl(path, this.baseUrl), {
          body,
          headers: new HttpHeaders({ ...extraHeaders, 'X-XSRF-TOKEN': token }),
          withCredentials: true,
        }),
      ),
      catchError((error: HttpErrorResponse) => {
        if (
          !retried &&
          error.status === 400 &&
          error.error?.code === 'antiforgery_validation_failed'
        ) {
          this.xsrfToken = null;
          return this.send<T>(method, path, body, extraHeaders, true);
        }
        return throwError(() => error);
      }),
    );
  }

  clearToken(): void {
    this.xsrfToken = null;
  }

  private ensureToken(): Observable<string> {
    if (this.xsrfToken) {
      return of(this.xsrfToken);
    }
    return this.http
      .get<AntiforgeryResponse>(apiUrl('/api/v1/auth/antiforgery', this.baseUrl), {
        withCredentials: true,
      })
      .pipe(
        map(({ token }) => {
          this.xsrfToken = token;
          return token;
        }),
      );
  }
}

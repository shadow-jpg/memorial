import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, switchMap } from 'rxjs';
import { API_BASE_URL, apiUrl } from '../config/api-config';
import {
  ConfirmEmailResponse,
  LoginResponse,
  MessageResponse,
  MfaDisableResponse,
  MfaEnableResponse,
  MfaSetupInfo,
  ReauthenticateResponse,
  RegisterResponse,
  ResetPasswordResponse,
  SessionStatus,
  UserSessionDto,
} from './auth.models';

interface AntiforgeryResponse {
  token: string;
}

@Injectable({ providedIn: 'root' })
export class AuthApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);

  loadSession(): Observable<SessionStatus> {
    return this.http.get<SessionStatus>(this.url('/session'));
  }

  login(email: string, password: string, rememberMe: boolean): Observable<LoginResponse> {
    return this.post<LoginResponse>('/login', { email, password, rememberMe });
  }

  mfaVerify(ticket: string, code: string): Observable<LoginResponse> {
    return this.post<LoginResponse>('/mfa', { ticket, code });
  }

  mfaRecovery(ticket: string, recoveryCode: string): Observable<LoginResponse> {
    return this.post<LoginResponse>('/mfa/recovery', { ticket, recoveryCode });
  }

  mfaSetup(ticket: string | null = null): Observable<MfaSetupInfo> {
    return this.post<MfaSetupInfo>('/mfa/setup', { ticket });
  }

  mfaEnable(code: string, ticket: string | null = null): Observable<MfaEnableResponse> {
    return this.post<MfaEnableResponse>('/mfa/enable', { code, ticket });
  }

  mfaDisable(code: string): Observable<MfaDisableResponse> {
    return this.post<MfaDisableResponse>('/mfa/disable', { code });
  }

  register(email: string, password: string, displayName: string): Observable<RegisterResponse> {
    return this.post<RegisterResponse>('/register', { email, password, displayName });
  }

  confirmEmail(userId: string, token: string): Observable<ConfirmEmailResponse> {
    return this.post<ConfirmEmailResponse>('/confirm-email', { userId, token });
  }

  resendConfirmation(email: string): Observable<MessageResponse> {
    return this.post<MessageResponse>('/resend-confirmation', { email });
  }

  forgotPassword(email: string): Observable<MessageResponse> {
    return this.post<MessageResponse>('/forgot-password', { email });
  }

  resetPassword(
    userId: string,
    token: string,
    newPassword: string,
  ): Observable<ResetPasswordResponse> {
    return this.post<ResetPasswordResponse>('/reset-password', { userId, token, newPassword });
  }

  logout(): Observable<void> {
    return this.post<void>('/logout', null);
  }

  sessions(): Observable<UserSessionDto[]> {
    return this.http.get<UserSessionDto[]>(this.url('/sessions'));
  }

  revokeSession(sessionId: string): Observable<void> {
    return this.post<void>('/sessions/revoke', { sessionId });
  }

  reauthenticate(password: string): Observable<ReauthenticateResponse> {
    return this.post<ReauthenticateResponse>('/reauthenticate', { password });
  }

  private post<T>(path: string, body: unknown): Observable<T> {
    return this.http.get<AntiforgeryResponse>(this.url('/antiforgery')).pipe(
      switchMap(({ token }) =>
        this.http.post<T>(this.url(path), body, {
          headers: new HttpHeaders({ 'X-XSRF-TOKEN': token }),
        }),
      ),
    );
  }

  private url(path: string): string {
    return apiUrl(`/api/v1/auth${path}`, this.baseUrl);
  }
}

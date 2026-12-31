import { computed, inject, Injectable, signal } from '@angular/core';
import { Observable, catchError, of, tap, throwError } from 'rxjs';
import { AuthApiService } from './auth-api.service';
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

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(AuthApiService);

  readonly account = signal<SessionStatus['account']>(null);
  readonly sessionLoaded = signal(false);
  readonly isAuthenticated = computed(() => this.account() !== null);
  readonly roles = computed(() => this.account()?.roles ?? []);
  readonly isAdmin = computed(() => this.roles().includes('Admin'));
  readonly isModerator = computed(
    () => this.roles().includes('Moderator') || this.roles().includes('Admin'),
  );

  loadSession(): Observable<SessionStatus> {
    return this.api.loadSession().pipe(
      tap((session) => {
        this.account.set(session.authenticated ? session.account : null);
        this.sessionLoaded.set(true);
      }),
      catchError(() => {
        this.account.set(null);
        this.sessionLoaded.set(true);
        return of<SessionStatus>({ authenticated: false, account: null });
      }),
    );
  }

  login(email: string, password: string, rememberMe: boolean): Observable<LoginResponse> {
    return this.api
      .login(email, password, rememberMe)
      .pipe(tap((response) => this.acceptLogin(response)));
  }

  mfaVerify(ticket: string, code: string): Observable<LoginResponse> {
    return this.api.mfaVerify(ticket, code).pipe(tap((response) => this.acceptLogin(response)));
  }

  mfaRecovery(ticket: string, recoveryCode: string): Observable<LoginResponse> {
    return this.api
      .mfaRecovery(ticket, recoveryCode)
      .pipe(tap((response) => this.acceptLogin(response)));
  }

  mfaSetup(ticket: string | null = null): Observable<MfaSetupInfo> {
    return this.clearOnUnauthorized(this.api.mfaSetup(ticket));
  }

  mfaEnable(code: string, ticket: string | null = null): Observable<MfaEnableResponse> {
    return this.clearOnUnauthorized(this.api.mfaEnable(code, ticket)).pipe(
      tap((response) => this.account.set(response.account)),
    );
  }

  mfaDisable(code: string): Observable<MfaDisableResponse> {
    return this.clearOnUnauthorized(this.api.mfaDisable(code));
  }

  register(email: string, password: string, displayName: string): Observable<RegisterResponse> {
    return this.api.register(email, password, displayName);
  }

  confirmEmail(userId: string, token: string): Observable<ConfirmEmailResponse> {
    return this.api.confirmEmail(userId, token);
  }

  resendConfirmation(email: string): Observable<MessageResponse> {
    return this.api.resendConfirmation(email);
  }

  forgotPassword(email: string): Observable<MessageResponse> {
    return this.api.forgotPassword(email);
  }

  resetPassword(
    userId: string,
    token: string,
    newPassword: string,
  ): Observable<ResetPasswordResponse> {
    return this.api.resetPassword(userId, token, newPassword);
  }

  logout(): Observable<void> {
    return this.api.logout().pipe(
      tap(() => this.clearSession()),
      catchError((error: { status?: number }) => {
        if (error.status === 401) {
          this.clearSession();
          return of(void 0);
        }
        return throwError(() => error);
      }),
    );
  }

  sessions(): Observable<UserSessionDto[]> {
    return this.clearOnUnauthorized(this.api.sessions());
  }

  revokeSession(sessionId: string): Observable<void> {
    return this.clearOnUnauthorized(this.api.revokeSession(sessionId));
  }

  reauthenticate(password: string): Observable<ReauthenticateResponse> {
    return this.clearOnUnauthorized(this.api.reauthenticate(password));
  }

  private acceptLogin(response: LoginResponse): void {
    if (response.status === 'authenticated') {
      this.account.set(response.account);
      this.sessionLoaded.set(true);
    }
  }

  private clearSession(): void {
    this.account.set(null);
    this.sessionLoaded.set(true);
  }

  private clearOnUnauthorized<T>(source: Observable<T>): Observable<T> {
    return source.pipe(
      catchError((error: { status?: number }) => {
        if (error.status === 401) {
          this.clearSession();
        }
        return throwError(() => error);
      }),
    );
  }
}

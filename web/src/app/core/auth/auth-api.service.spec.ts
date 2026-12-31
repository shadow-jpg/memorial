import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthApiService } from './auth-api.service';

describe('AuthApiService', () => {
  let api: AuthApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(AuthApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('gets antiforgery token before login and sends it explicitly with credentials in JSON', () => {
    let completed = false;
    api.login('reader@example.com', 'a-long-password', true).subscribe(() => (completed = true));

    const antiforgery = http.expectOne('/api/v1/auth/antiforgery');
    expect(antiforgery.request.method).toBe('GET');
    expect(completed).toBe(false);
    antiforgery.flush({ token: 'xsrf-1' });

    const login = http.expectOne('/api/v1/auth/login');
    expect(login.request.method).toBe('POST');
    expect(login.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-1');
    expect(login.request.body).toEqual({
      email: 'reader@example.com',
      password: 'a-long-password',
      rememberMe: true,
    });
    login.flush({ status: 'authenticated', account: null, mfaTicket: null, expiresAt: null });
    expect(completed).toBe(true);
  });

  it('keeps reset token and user id out of the URL and sends a fresh XSRF header', () => {
    api.resetPassword('user-1', 'reset-token+/=', 'new-password-15').subscribe();

    http.expectOne('/api/v1/auth/antiforgery').flush({ token: 'xsrf-reset' });
    const reset = http.expectOne('/api/v1/auth/reset-password');
    expect(reset.request.url).not.toContain('reset-token');
    expect(reset.request.url).not.toContain('user-1');
    expect(reset.request.headers.get('X-XSRF-TOKEN')).toBe('xsrf-reset');
    expect(reset.request.body).toEqual({
      userId: 'user-1',
      token: 'reset-token+/=',
      newPassword: 'new-password-15',
    });
    reset.flush({ reset: true });
  });
});

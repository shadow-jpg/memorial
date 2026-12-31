import { HttpErrorResponse } from '@angular/common/http';
import { normalizeOtp, problemCode, safeReturnUrl } from './auth.utils';

describe('auth utils', () => {
  it('accepts only same-origin absolute-path return URLs', () => {
    expect(safeReturnUrl('/library')).toBe('/library');
    expect(safeReturnUrl('/account/security?from=login')).toBe('/account/security?from=login');
    for (const unsafe of [
      '//evil.example',
      'https://evil.example',
      'javascript:alert(1)',
      '\\\\evil',
      '/\\evil',
    ]) {
      expect(safeReturnUrl(unsafe)).toBe('/');
    }
  });

  it('normalizes pasted OTP whitespace and reads both ProblemDetails code shapes', () => {
    expect(normalizeOtp(' 123- 456 ')).toBe('123456');
    expect(problemCode(new HttpErrorResponse({ error: { code: 'email_not_confirmed' } }))).toBe(
      'email_not_confirmed',
    );
    expect(
      problemCode(
        new HttpErrorResponse({ error: { extensions: { code: 'email_not_confirmed' } } }),
      ),
    ).toBe('email_not_confirmed');
  });
});

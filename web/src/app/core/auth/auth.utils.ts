import { HttpErrorResponse } from '@angular/common/http';

export function safeReturnUrl(url: string | null, fallback = '/'): string {
  if (
    !url ||
    !url.startsWith('/') ||
    url.startsWith('//') ||
    url.includes('\\') ||
    /[\u0000-\u001f\u007f]/.test(url)
  ) {
    return fallback;
  }

  try {
    const parsed = new URL(url, 'http://memorial.local');
    return parsed.origin === 'http://memorial.local' ? url : fallback;
  } catch {
    return fallback;
  }
}

export function normalizeOtp(value: string): string {
  return value.replace(/[\s-]/g, '');
}

export function problemCode(error: HttpErrorResponse): string | null {
  const body = error.error as { code?: unknown; extensions?: { code?: unknown } } | null;
  if (typeof body?.code === 'string') {
    return body.code;
  }
  return typeof body?.extensions?.code === 'string' ? body.extensions.code : null;
}

export function problemDetail(error: HttpErrorResponse, fallback: string): string {
  const body = error.error as { detail?: unknown; title?: unknown } | null;
  if (typeof body?.detail === 'string' && body.detail.trim()) {
    return body.detail;
  }
  if (typeof body?.title === 'string' && body.title.trim()) {
    return body.title;
  }
  return fallback;
}

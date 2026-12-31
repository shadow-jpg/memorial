import { RESPONSE_INIT, inject } from '@angular/core';

export function setHttpStatus(status: number, statusText?: string): boolean {
  const responseInit = inject(RESPONSE_INIT, { optional: true });
  if (!responseInit) {
    return false;
  }
  responseInit.status = status;
  if (statusText !== undefined) {
    responseInit.statusText = statusText;
  }
  return true;
}

export function setHttpRedirect(location: string, status = 301): boolean {
  const responseInit = inject(RESPONSE_INIT, { optional: true });
  if (!responseInit) {
    return false;
  }
  responseInit.status = status;
  const headers = new Headers(responseInit.headers);
  headers.set('Location', location);
  responseInit.headers = headers;
  return true;
}

import { InjectionToken, PLATFORM_ID, inject } from '@angular/core';
import { isPlatformServer } from '@angular/common';

export const API_V1_PREFIX = '/api/v1';
export const DEFAULT_INTERNAL_API_URL = 'http://127.0.0.1:5080';

export function resolveApiBaseUrl(platformId: Object, internalUrl?: string): string {
  if (isPlatformServer(platformId)) {
    return (internalUrl?.trim() || DEFAULT_INTERNAL_API_URL).replace(/\/+$/, '');
  }
  return '';
}

function defaultApiBaseUrlFactory(): string {
  const platformId = inject(PLATFORM_ID);
  const env = (globalThis as { process?: { env?: Record<string, string | undefined> } }).process?.env;
  return resolveApiBaseUrl(platformId, env?.['API_INTERNAL_URL']);
}

export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL', {
  providedIn: 'root',
  factory: defaultApiBaseUrlFactory,
});

export function buildApiUrl(baseUrl: string, path: string): string {
  const normalizedBase = baseUrl.replace(/\/+$/, '');
  const normalizedPath = path.startsWith('/') ? path : `/${path}`;
  return `${normalizedBase}${normalizedPath}`;
}

export function apiUrl(path: string, baseUrl: string = inject(API_BASE_URL)): string {
  return buildApiUrl(baseUrl, path);
}

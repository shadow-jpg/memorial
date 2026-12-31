import { DOCUMENT, DestroyRef, Injectable, PLATFORM_ID, afterNextRender, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';

export type AppTheme = 'light' | 'dark';

const STORAGE_KEY = 'memorial-theme';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  readonly isDark = signal(this.readInitialTheme());

  constructor() {
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      const onStorage = (event: StorageEvent) => {
        if (event.key === STORAGE_KEY) {
          this.applyTheme(event.newValue === 'dark' ? 'dark' : 'light', false);
        }
      };
      window.addEventListener('storage', onStorage);
      destroyRef.onDestroy(() => window.removeEventListener('storage', onStorage));
    });
  }

  toggle(): void {
    this.setTheme(this.isDark() ? 'light' : 'dark');
  }

  setTheme(theme: AppTheme): void {
    this.applyTheme(theme, true);
  }

  private applyTheme(theme: AppTheme, persist: boolean): void {
    this.isDark.set(theme === 'dark');
    const root = this.document.documentElement;
    root.setAttribute('data-theme', theme);
    root.style.colorScheme = theme;
    if (persist && this.isBrowser) {
      try {
        localStorage.setItem(STORAGE_KEY, theme);
      } catch {
        // Keep the session theme even when localStorage is blocked.
      }
    }
  }

  private readInitialTheme(): boolean {
    return this.isBrowser && this.document.documentElement.getAttribute('data-theme') === 'dark';
  }
}

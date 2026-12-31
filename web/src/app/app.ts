import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth/auth.service';
import { ThemeService } from './core/theme.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './app.html',
})
export class App {
  protected readonly theme = inject(ThemeService);
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly logoutPending = signal(false);
  protected readonly logoutError = signal<string | null>(null);

  constructor() {
    if (isPlatformBrowser(inject(PLATFORM_ID))) {
      this.auth.loadSession().subscribe();
    }
  }

  protected logout(): void {
    this.logoutPending.set(true);
    this.logoutError.set(null);
    this.auth.logout().subscribe({
      next: () => {
        this.logoutPending.set(false);
        void this.router.navigateByUrl('/');
      },
      error: () => {
        this.logoutPending.set(false);
        this.logoutError.set('Не удалось выйти. Проверьте соединение и попробуйте ещё раз.');
      },
    });
  }
}

import { DatePipe, isPlatformBrowser } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  PLATFORM_ID,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { GamificationApiService } from '../../core/gamification/gamification-api.service';
import {
  AchievementDto,
  GamificationMeDto,
  GamificationSettingsDto,
} from '../../core/gamification/gamification.models';
import { SeoService } from '../../core/seo/seo.service';

const numberFormatter = new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 2 });

@Component({
  selector: 'app-achievements-page',
  standalone: true,
  imports: [DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './achievements.page.html',
  styleUrl: './achievements.page.css',
})
export class AchievementsPageComponent implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(GamificationApiService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  private loadedAccountId: string | null = null;

  protected readonly data = signal<GamificationMeDto | null>(null);
  protected readonly isLoading = signal(false);
  protected readonly loadError = signal('');
  protected readonly sessionExpired = signal(false);
  protected readonly savingSetting = signal(false);
  protected readonly settingError = signal('');
  protected readonly earnedCount = computed(
    () => this.data()?.achievements.filter((achievement) => achievement.earned).length ?? 0,
  );

  protected readonly categories = [
    { key: 'activeHours', title: 'Активное время чтения' },
    { key: 'completedBooks', title: 'Завершённые книги и произведения' },
    { key: 'supportAuthors', title: 'Поддержка авторов' },
    { key: 'poetry', title: 'Поэзия и сборники' },
    { key: 'exploration', title: 'Исследование каталога' },
    { key: 'memorial', title: 'Страницы мемориального архива' },
  ] as const;

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Достижения',
      description: 'Личная коллекция достижений и карта чтения без рейтингов, стриков и денежных сравнений.',
      canonicalUrl: seo.absoluteUrl('/achievements'),
      robots: 'noindex, follow',
    });
    effect(() => {
      const loaded = this.auth.sessionLoaded();
      const account = this.auth.account();
      if (!this.isBrowser || !loaded) {
        return;
      }
      if (!account) {
        this.loadedAccountId = null;
        this.data.set(null);
        this.isLoading.set(false);
        return;
      }
      if (this.loadedAccountId !== account.userId) {
        this.loadedAccountId = account.userId;
        this.loadMyGamification();
      }
    });
  }

  ngOnInit(): void {
    if (this.isBrowser && !this.auth.sessionLoaded()) {
      this.auth.loadSession().pipe(takeUntilDestroyed(this.destroyRef)).subscribe();
    }
  }

  loadMyGamification(): void {
    this.isLoading.set(true);
    this.loadError.set('');
    this.sessionExpired.set(false);
    this.api
      .getMyGamification()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (data) => {
          this.data.set(data);
          this.isLoading.set(false);
        },
        error: (error: HttpErrorResponse) => {
          this.isLoading.set(false);
          this.sessionExpired.set(error.status === 401);
          this.loadError.set(
            error.status === 401
              ? 'Сессия завершена — войдите снова.'
              : 'Не удалось загрузить личные достижения.',
          );
        },
      });
  }

  achievementsFor(categoryKey: string): AchievementDto[] {
    return this.data()?.achievements.filter((achievement) => achievement.category === categoryKey) ?? [];
  }

  clampedProgress(achievement: AchievementDto): number {
    return Math.min(Math.max(0, achievement.progress), achievement.milestone);
  }

  formatProgress(achievement: AchievementDto): string {
    return `${this.formatNumber(achievement.progress)} из ${this.formatNumber(achievement.milestone)} ${achievement.unitLabel}`;
  }

  formatNumber(value: number): string {
    return numberFormatter.format(value);
  }

  toggleSetting(key: 'achievementsEnabled' | 'showPublic', event: Event): void {
    if (this.savingSetting()) {
      return;
    }
    const input = event.target as HTMLInputElement;
    const current = this.data();
    if (!current) {
      input.checked = key === 'showPublic' ? false : input.checked;
      return;
    }
    const checked = input.checked;
    const previous = current.settings[key];
    const patch = key === 'achievementsEnabled'
      ? { achievementsEnabled: checked }
      : { showPublic: checked };
    this.savingSetting.set(true);
    this.settingError.set('');
    this.data.update((value) =>
      value ? { ...value, settings: { ...value.settings, [key]: checked } } : value,
    );
    this.api
      .updateSettings(patch)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (settings: GamificationSettingsDto) => {
          this.data.update((value) => (value ? { ...value, settings } : value));
          this.savingSetting.set(false);
          if (key === 'achievementsEnabled') {
            this.loadMyGamification();
          }
        },
        error: () => {
          input.checked = previous;
          this.data.update((value) =>
            value ? { ...value, settings: { ...value.settings, [key]: previous } } : value,
          );
          this.savingSetting.set(false);
          this.settingError.set('Не удалось сохранить настройку. Попробуйте ещё раз.');
        },
      });
  }
}

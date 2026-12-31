import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MfaSetupInfo, UserSessionDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { normalizeOtp, problemDetail } from '../../core/auth/auth.utils';
import { SeoService } from '../../core/seo/seo.service';

@Component({
  selector: 'app-account-security-page',
  imports: [DatePipe, ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page-header">
      <span class="eyebrow">Аккаунт</span>
      <h1>Безопасность аккаунта</h1>
    </header>

    @if (loading()) {
      <div class="card auth-card" role="status">Загрузка…</div>
    } @else if (!auth.account()) {
      <section class="card auth-card stack">
        <p>Для управления безопасностью нужно войти.</p>
        <a
          class="btn btn-primary"
          routerLink="/login"
          [queryParams]="{ returnUrl: '/account/security' }"
          >Войти</a
        >
      </section>
    } @else {
      <div class="security-grid">
        <section class="card stack" aria-labelledby="mfa-heading">
          <h2 id="mfa-heading">Двухфакторная аутентификация (MFA)</h2>
          <p>
            <strong>Статус:</strong>
            {{ auth.account()?.twoFactorEnabled ? 'Включена' : 'Выключена' }}
          </p>

          @if (mfaError(); as message) {
            <div class="alert-error" role="alert" tabindex="-1" #mfaErrorSummary>{{ message }}</div>
          }
          @if (mfaNotice(); as message) {
            <div class="alert-success" role="status">{{ message }}</div>
          }

          @if (mfaMode() !== 'codes' && !auth.account()?.twoFactorEnabled) {
            @if (mfaMode() === 'idle') {
              <p class="muted">
                Добавьте одноразовые коды из приложения-аутентификатора для дополнительной защиты.
              </p>
              <button
                class="btn btn-primary"
                type="button"
                (click)="startMfaSetup()"
                [disabled]="mfaPending()"
              >
                {{ mfaPending() ? 'Подготавливаем…' : 'Настроить двухфакторную защиту' }}
              </button>
            }
            @if (mfaMode() === 'setup' && mfaSetupInfo(); as setup) {
              <p>
                Добавьте ключ в приложение-аутентификатор вручную. Затем введите сгенерированный
                шестизначный код.
              </p>
              <div>
                <strong>Ключ настройки</strong>
                <code class="secret-value break-anywhere">{{ setup.sharedKey }}</code>
              </div>
              <div>
                <strong>Адрес настройки</strong>
                <code class="secret-value break-anywhere">{{ setup.otpauthUri }}</code>
              </div>
              <form
                class="form-stack"
                [formGroup]="mfaSetupForm"
                (ngSubmit)="enableMfa()"
                novalidate
                aria-label="Подтверждение настройки MFA"
              >
                <div class="field">
                  <label for="security-mfa-code">Код из приложения</label>
                  <input
                    id="security-mfa-code"
                    name="code"
                    class="code-input"
                    type="text"
                    inputmode="numeric"
                    autocomplete="one-time-code"
                    pattern="[0-9]{6}"
                    maxlength="16"
                    required
                    formControlName="code"
                    [attr.aria-invalid]="setupSubmitted() && !validSetupCode()"
                    [attr.aria-describedby]="
                      setupSubmitted() && !validSetupCode() ? 'security-mfa-code-error' : null
                    "
                  />
                  @if (setupSubmitted() && !validSetupCode()) {
                    <span id="security-mfa-code-error" class="field-error"
                      >Введите 6 цифр кода.</span
                    >
                  }
                </div>
                <button class="btn btn-primary" type="submit" [disabled]="mfaPending()">
                  {{ mfaPending() ? 'Проверяем…' : 'Подтвердить и включить' }}
                </button>
              </form>
            }
          } @else if (mfaMode() !== 'codes') {
            <form
              class="form-stack"
              [formGroup]="mfaDisableForm"
              (ngSubmit)="disableMfa()"
              novalidate
              aria-labelledby="mfa-disable-heading"
            >
              <h3 id="mfa-disable-heading">Отключение MFA</h3>
              <div class="field">
                <label for="security-mfa-disable-code">Текущий код из приложения</label>
                <input
                  id="security-mfa-disable-code"
                  name="code"
                  class="code-input"
                  type="text"
                  inputmode="numeric"
                  autocomplete="one-time-code"
                  pattern="[0-9]{6}"
                  maxlength="16"
                  required
                  formControlName="code"
                  [attr.aria-invalid]="disableSubmitted() && !validDisableCode()"
                  [attr.aria-describedby]="
                    disableSubmitted() && !validDisableCode() ? 'security-mfa-disable-error' : null
                  "
                />
                @if (disableSubmitted() && !validDisableCode()) {
                  <span id="security-mfa-disable-error" class="field-error"
                    >Введите 6 цифр кода.</span
                  >
                }
              </div>
              <button class="btn btn-danger" type="submit" [disabled]="mfaPending()">
                {{ mfaPending() ? 'Отключаем…' : 'Отключить двухфакторную защиту' }}
              </button>
            </form>
          }

          @if (mfaMode() === 'codes') {
            <div class="alert-notice">
              Сохраните резервные коды в надёжном месте. Каждый код можно использовать один раз.
            </div>
            <ul class="recovery-codes">
              @for (code of recoveryCodes(); track code) {
                <li class="break-anywhere">{{ code }}</li>
              }
            </ul>
            <div class="form-actions">
              <button class="btn" type="button" (click)="copyRecoveryCodes()">
                Скопировать коды
              </button>
              <button class="btn btn-primary" type="button" (click)="finishMfaSetup()">
                Готово
              </button>
            </div>
            @if (copyStatus(); as status) {
              <p role="status">{{ status }}</p>
            }
          }
        </section>

        <section class="card stack" aria-labelledby="reauth-heading">
          <h2 id="reauth-heading">Повторная проверка пароля</h2>
          <p class="muted">
            Подтверждение понадобится для чувствительных действий, например необратимого удаления.
          </p>
          @if (reauthError(); as message) {
            <div class="alert-error" role="alert" tabindex="-1" #reauthErrorSummary>
              {{ message }}
            </div>
          }
          @if (reauthExpiresAt(); as expiresAt) {
            <div class="alert-success" role="status">
              Подтверждено до {{ expiresAt | date: 'HH:mm' }}.
            </div>
          }
          <form
            class="form-stack"
            [formGroup]="reauthForm"
            (ngSubmit)="reauthenticate()"
            novalidate
            aria-labelledby="reauth-heading"
          >
            <div class="field">
              <label for="reauth-password">Текущий пароль</label>
              <div class="password-row">
                <input
                  id="reauth-password"
                  name="password"
                  [type]="showReauthPassword() ? 'text' : 'password'"
                  autocomplete="current-password"
                  required
                  formControlName="password"
                  [attr.aria-invalid]="reauthSubmitted() && !reauthForm.controls.password.value"
                  [attr.aria-describedby]="
                    reauthSubmitted() && !reauthForm.controls.password.value
                      ? 'reauth-password-error'
                      : null
                  "
                />
                <button
                  class="password-toggle"
                  type="button"
                  [attr.aria-pressed]="showReauthPassword()"
                  [attr.aria-label]="showReauthPassword() ? 'Скрыть пароль' : 'Показать пароль'"
                  aria-controls="reauth-password"
                  (click)="showReauthPassword.set(!showReauthPassword())"
                >
                  {{ showReauthPassword() ? 'Скрыть' : 'Показать' }}
                </button>
              </div>
              @if (reauthSubmitted() && !reauthForm.controls.password.value) {
                <span id="reauth-password-error" class="field-error">Введите текущий пароль.</span>
              }
            </div>
            <button class="btn btn-primary" type="submit" [disabled]="reauthPending()">
              {{ reauthPending() ? 'Проверяем…' : 'Подтвердить пароль' }}
            </button>
          </form>
        </section>

        <section class="card stack security-sessions" aria-labelledby="sessions-heading">
          <h2 id="sessions-heading">Активные сессии</h2>
          @if (sessionsError(); as message) {
            <div class="alert-error" role="alert">{{ message }}</div>
          }
          @if (sessionsLoading()) {
            <p role="status">Загружаем сессии…</p>
          } @else if (!sessions().length) {
            <p class="muted">Активные сессии не найдены.</p>
          } @else {
            <ul class="session-list">
              @for (session of sessions(); track session.id) {
                <li class="session-item">
                  <div class="session-copy">
                    <strong>{{ session.userAgent || 'Неизвестное устройство' }}</strong>
                    @if (session.current) {
                      <span class="badge">Текущая сессия</span>
                    }
                    <dl class="session-dates">
                      <div>
                        <dt>Создана</dt>
                        <dd>{{ session.createdAt | date: 'dd.MM.yyyy, HH:mm' }}</dd>
                      </div>
                      <div>
                        <dt>Последняя активность</dt>
                        <dd>{{ session.lastSeenAt | date: 'dd.MM.yyyy, HH:mm' }}</dd>
                      </div>
                      <div>
                        <dt>Действует до</dt>
                        <dd>{{ session.expiresAt | date: 'dd.MM.yyyy, HH:mm' }}</dd>
                      </div>
                    </dl>
                  </div>
                  <button
                    class="btn"
                    type="button"
                    (click)="revokeSession(session)"
                    [disabled]="revokingSessionId() === session.id"
                  >
                    {{
                      revokingSessionId() === session.id
                        ? 'Завершаем…'
                        : session.current
                          ? 'Завершить текущую и выйти'
                          : 'Завершить сессию'
                    }}
                  </button>
                </li>
              }
            </ul>
          }
        </section>
      </div>
    }
  `,
})
export class AccountSecurityPageComponent implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly mfaErrorSummary = viewChild<ElementRef<HTMLElement>>('mfaErrorSummary');
  private readonly reauthErrorSummary = viewChild<ElementRef<HTMLElement>>('reauthErrorSummary');

  readonly mfaSetupForm = this.fb.group({ code: this.fb.control('') });
  readonly mfaDisableForm = this.fb.group({ code: this.fb.control('') });
  readonly reauthForm = this.fb.group({ password: this.fb.control('') });
  readonly loading = signal(true);
  readonly sessionsLoading = signal(false);
  readonly sessions = signal<UserSessionDto[]>([]);
  readonly sessionsError = signal<string | null>(null);
  readonly revokingSessionId = signal<string | null>(null);
  readonly mfaPending = signal(false);
  readonly mfaMode = signal<'idle' | 'setup' | 'codes'>('idle');
  readonly mfaSetupInfo = signal<MfaSetupInfo | null>(null);
  readonly recoveryCodes = signal<string[]>([]);
  readonly mfaError = signal<string | null>(null);
  readonly mfaNotice = signal<string | null>(null);
  readonly setupSubmitted = signal(false);
  readonly disableSubmitted = signal(false);
  readonly copyStatus = signal<string | null>(null);
  readonly reauthPending = signal(false);
  readonly reauthSubmitted = signal(false);
  readonly reauthError = signal<string | null>(null);
  readonly reauthExpiresAt = signal<string | null>(null);
  readonly showReauthPassword = signal(false);

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Безопасность аккаунта',
      description: 'Управление двухфакторной защитой и активными сессиями Memorial.',
      canonicalUrl: seo.absoluteUrl('/account/security'),
      robots: 'noindex, nofollow',
    });
  }

  ngOnInit(): void {
    this.auth.loadSession().subscribe(() => {
      this.loading.set(false);
      if (this.auth.account()) {
        this.loadSessions();
      }
    });
  }

  validSetupCode(): boolean {
    return /^\d{6}$/.test(normalizeOtp(this.mfaSetupForm.controls.code.value));
  }

  validDisableCode(): boolean {
    return /^\d{6}$/.test(normalizeOtp(this.mfaDisableForm.controls.code.value));
  }

  startMfaSetup(): void {
    this.mfaPending.set(true);
    this.mfaError.set(null);
    this.mfaNotice.set(null);
    this.auth.mfaSetup(null).subscribe({
      next: (setup) => {
        this.mfaPending.set(false);
        this.mfaSetupInfo.set(setup);
        this.mfaMode.set('setup');
      },
      error: () => {
        this.mfaPending.set(false);
        this.failMfa('Не удалось начать настройку MFA. Попробуйте ещё раз.');
      },
    });
  }

  enableMfa(): void {
    this.setupSubmitted.set(true);
    this.mfaError.set(null);
    if (!this.validSetupCode()) {
      this.failMfa('Введите 6 цифр кода из приложения.');
      return;
    }
    this.mfaPending.set(true);
    this.auth.mfaEnable(normalizeOtp(this.mfaSetupForm.controls.code.value), null).subscribe({
      next: (response) => {
        this.mfaPending.set(false);
        this.recoveryCodes.set(response.recoveryCodes ?? []);
        this.mfaMode.set('codes');
        this.mfaSetupInfo.set(null);
        this.mfaSetupForm.reset();
      },
      error: () => {
        this.mfaPending.set(false);
        this.failMfa('Код не принят. Проверьте код и время на устройстве.');
      },
    });
  }

  finishMfaSetup(): void {
    this.recoveryCodes.set([]);
    this.mfaMode.set('idle');
    this.copyStatus.set(null);
    this.mfaNotice.set('Двухфакторная защита включена.');
  }

  disableMfa(): void {
    this.disableSubmitted.set(true);
    this.mfaError.set(null);
    this.mfaNotice.set(null);
    if (!this.validDisableCode()) {
      this.failMfa('Введите 6 цифр текущего кода.');
      return;
    }
    this.mfaPending.set(true);
    const code = normalizeOtp(this.mfaDisableForm.controls.code.value);
    this.auth.mfaDisable(code).subscribe({
      next: () => {
        this.mfaPending.set(false);
        this.mfaDisableForm.reset();
        this.mfaNotice.set('Двухфакторная защита отключена.');
        this.auth.loadSession().subscribe();
      },
      error: (error: HttpErrorResponse) => {
        this.mfaPending.set(false);
        this.failMfa(
          error.status === 403
            ? this.auth.isAdmin()
              ? 'Для администраторов отключение двухфакторной защиты запрещено.'
              : problemDetail(error, 'Отключить двухфакторную защиту не удалось.')
            : 'Код не принят. Проверьте код и попробуйте ещё раз.',
        );
      },
    });
  }

  reauthenticate(): void {
    this.reauthSubmitted.set(true);
    this.reauthError.set(null);
    this.reauthExpiresAt.set(null);
    const password = this.reauthForm.controls.password.value;
    if (!password) {
      this.failReauth('Введите текущий пароль.');
      return;
    }
    this.reauthPending.set(true);
    this.reauthForm.reset();
    this.reauthSubmitted.set(false);
    this.auth.reauthenticate(password).subscribe({
      next: (response) => {
        this.reauthPending.set(false);
        this.reauthExpiresAt.set(response.expiresAt);
      },
      error: () => {
        this.reauthPending.set(false);
        this.failReauth('Пароль не подтверждён. Проверьте пароль и попробуйте ещё раз.');
      },
    });
  }

  loadSessions(): void {
    this.sessionsLoading.set(true);
    this.sessionsError.set(null);
    this.auth.sessions().subscribe({
      next: (sessions) => {
        this.sessionsLoading.set(false);
        this.sessions.set(sessions);
      },
      error: () => {
        this.sessionsLoading.set(false);
        this.sessionsError.set(
          'Не удалось загрузить активные сессии. Обновите страницу и попробуйте ещё раз.',
        );
      },
    });
  }

  revokeSession(session: UserSessionDto): void {
    this.revokingSessionId.set(session.id);
    this.sessionsError.set(null);
    this.auth.revokeSession(session.id).subscribe({
      next: () => {
        this.revokingSessionId.set(null);
        if (session.current) {
          this.sessions.set([]);
          this.auth.loadSession().subscribe();
        } else {
          this.loadSessions();
        }
      },
      error: () => {
        this.revokingSessionId.set(null);
        this.sessionsError.set(
          'Сессию завершить не удалось. Возможно, она уже недействительна; список обновлён.',
        );
        this.loadSessions();
      },
    });
  }

  async copyRecoveryCodes(): Promise<void> {
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      try {
        await navigator.clipboard.writeText(this.recoveryCodes().join('\n'));
        this.copyStatus.set('Резервные коды скопированы.');
        return;
      } catch {
        this.copyStatus.set(
          'Не удалось скопировать автоматически. Выделите коды и скопируйте вручную.',
        );
        return;
      }
    }
    this.copyStatus.set('Выделите коды и скопируйте их вручную.');
  }

  private failMfa(message: string): void {
    this.mfaError.set(message);
    setTimeout(() => this.mfaErrorSummary()?.nativeElement.focus());
  }

  private failReauth(message: string): void {
    this.reauthError.set(message);
    setTimeout(() => this.reauthErrorSummary()?.nativeElement.focus());
  }
}

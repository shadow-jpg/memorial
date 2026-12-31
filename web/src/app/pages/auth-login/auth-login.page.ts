import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { LoginResponse, MfaSetupInfo } from '../../core/auth/auth.models';
import { normalizeOtp, problemCode, safeReturnUrl } from '../../core/auth/auth.utils';
import { SeoService } from '../../core/seo/seo.service';

@Component({
  selector: 'app-auth-login-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card auth-card" aria-labelledby="login-heading">
      <span class="eyebrow">Аккаунт</span>
      <h1 id="login-heading" tabindex="-1" #stepHeading>
        @switch (step()) {
          @case ('credentials') {
            Вход
          }
          @case ('mfa') {
            Двухфакторная проверка
          }
          @case ('mfaSetup') {
            Настройка двухфакторной защиты
          }
          @case ('recoveryCodes') {
            Сохраните резервные коды
          }
        }
      </h1>

      @if (error(); as message) {
        <div class="alert-error" role="alert" tabindex="-1" #errorSummary>{{ message }}</div>
      }
      @if (notice(); as message) {
        <div class="alert-success" role="status">{{ message }}</div>
      }

      @switch (step()) {
        @case ('credentials') {
          <form
            class="form-stack"
            [formGroup]="credentialsForm"
            (ngSubmit)="submitCredentials()"
            novalidate
            aria-labelledby="login-heading"
          >
            <div class="field">
              <label for="login-email">Email</label>
              <input
                id="login-email"
                name="email"
                type="email"
                inputmode="email"
                autocomplete="username"
                autocapitalize="none"
                spellcheck="false"
                required
                enterkeyhint="next"
                formControlName="email"
                [attr.aria-invalid]="submitted() && credentialsForm.controls.email.invalid"
                [attr.aria-describedby]="
                  submitted() && credentialsForm.controls.email.invalid ? 'login-email-error' : null
                "
              />
              @if (submitted() && credentialsForm.controls.email.invalid) {
                <span id="login-email-error" class="field-error">Введите корректный email.</span>
              }
            </div>

            <div class="field">
              <label for="login-password">Пароль</label>
              <small id="login-password-hint"
                >Минимум 15 символов. Вставка и менеджер паролей разрешены.</small
              >
              <div class="password-row">
                <input
                  id="login-password"
                  name="password"
                  [type]="showPassword() ? 'text' : 'password'"
                  autocomplete="current-password"
                  required
                  minlength="15"
                  enterkeyhint="done"
                  formControlName="password"
                  [attr.aria-invalid]="submitted() && credentialsForm.controls.password.invalid"
                  [attr.aria-describedby]="
                    submitted() && credentialsForm.controls.password.invalid
                      ? 'login-password-hint login-password-error'
                      : 'login-password-hint'
                  "
                />
                <button
                  class="password-toggle"
                  type="button"
                  [attr.aria-pressed]="showPassword()"
                  [attr.aria-label]="showPassword() ? 'Скрыть пароль' : 'Показать пароль'"
                  aria-controls="login-password"
                  (click)="showPassword.set(!showPassword())"
                >
                  {{ showPassword() ? 'Скрыть' : 'Показать' }}
                </button>
              </div>
              @if (submitted() && credentialsForm.controls.password.invalid) {
                <span id="login-password-error" class="field-error"
                  >Введите пароль длиной не менее 15 символов.</span
                >
              }
            </div>

            <div class="check-field">
              <input
                id="login-remember"
                name="rememberMe"
                type="checkbox"
                formControlName="rememberMe"
              />
              <label for="login-remember">Запомнить меня</label>
            </div>

            <button class="btn btn-primary" type="submit" [disabled]="pending()">
              {{ pending() ? 'Входим…' : 'Войти' }}
            </button>
          </form>

          @if (emailNotConfirmed()) {
            <button
              class="btn"
              type="button"
              (click)="resendConfirmation()"
              [disabled]="resendPending()"
            >
              {{ resendPending() ? 'Отправляем…' : 'Отправить письмо подтверждения повторно' }}
            </button>
          }

          <div class="auth-links">
            <a routerLink="/forgot-password">Забыли пароль?</a>
            <a routerLink="/register">Нет аккаунта? Зарегистрироваться</a>
          </div>
        }

        @case ('mfa') {
          <p class="muted">
            Введите код, чтобы завершить вход. Пароль повторно отправлять не нужно.
          </p>
          <form
            class="form-stack"
            [formGroup]="mfaForm"
            (ngSubmit)="submitMfa()"
            novalidate
            aria-labelledby="login-heading"
          >
            @if (!useRecoveryCode()) {
              <div class="field">
                <label for="mfa-code">Код из приложения-аутентификатора</label>
                <small id="mfa-code-hint"
                  >6 цифр. Пробелы и дефисы при вставке будут удалены.</small
                >
                <input
                  id="mfa-code"
                  name="code"
                  class="code-input"
                  type="text"
                  inputmode="numeric"
                  autocomplete="one-time-code"
                  autocapitalize="none"
                  autocorrect="off"
                  spellcheck="false"
                  pattern="[0-9]{6}"
                  maxlength="16"
                  required
                  enterkeyhint="done"
                  formControlName="code"
                  [attr.aria-invalid]="mfaSubmitted() && !validTotp()"
                  [attr.aria-describedby]="
                    mfaSubmitted() && !validTotp()
                      ? 'mfa-code-hint mfa-code-error'
                      : 'mfa-code-hint'
                  "
                />
                @if (mfaSubmitted() && !validTotp()) {
                  <span id="mfa-code-error" class="field-error">Введите 6 цифр кода.</span>
                }
              </div>
            } @else {
              <div class="field">
                <label for="mfa-recovery-code">Резервный код</label>
                <input
                  id="mfa-recovery-code"
                  name="recoveryCode"
                  class="code-input"
                  type="text"
                  autocomplete="off"
                  autocapitalize="none"
                  autocorrect="off"
                  spellcheck="false"
                  required
                  formControlName="recoveryCode"
                  [attr.aria-invalid]="
                    mfaSubmitted() && !mfaForm.controls.recoveryCode.value.trim()
                  "
                  [attr.aria-describedby]="
                    mfaSubmitted() && !mfaForm.controls.recoveryCode.value.trim()
                      ? 'mfa-recovery-error'
                      : null
                  "
                />
                @if (mfaSubmitted() && !mfaForm.controls.recoveryCode.value.trim()) {
                  <span id="mfa-recovery-error" class="field-error">Введите резервный код.</span>
                }
              </div>
            }
            <button class="btn btn-primary" type="submit" [disabled]="pending()">
              {{ pending() ? 'Проверяем…' : 'Подтвердить и войти' }}
            </button>
          </form>
          <div class="form-actions">
            <button
              class="btn"
              type="button"
              (click)="useRecoveryCode.set(!useRecoveryCode()); clearError()"
            >
              {{ useRecoveryCode() ? 'Использовать код приложения' : 'Использовать резервный код' }}
            </button>
            <button class="btn" type="button" (click)="backToCredentials()">
              Вернуться к вводу пароля
            </button>
          </div>
        }

        @case ('mfaSetup') {
          @if (setupPending()) {
            <p role="status">Подготавливаем настройку…</p>
          } @else if (setupInfo(); as setup) {
            <div class="stack">
              <p>
                Добавьте Memorial в приложение-аутентификатор. Введите ключ вручную или используйте
                показанный ниже otpauth-адрес в приложении, которое его поддерживает.
              </p>
              <div>
                <strong>Ключ настройки</strong>
                <code class="secret-value break-anywhere">{{ setup.sharedKey }}</code>
              </div>
              <div>
                <strong>Адрес настройки</strong>
                <code class="secret-value break-anywhere">{{ setup.otpauthUri }}</code>
              </div>
            </div>
            <form
              class="form-stack"
              [formGroup]="setupForm"
              (ngSubmit)="enableMfa()"
              novalidate
              aria-labelledby="login-heading"
            >
              <div class="field">
                <label for="mfa-setup-code">Код из приложения</label>
                <small id="mfa-setup-hint">Введите 6 цифр после добавления ключа.</small>
                <input
                  id="mfa-setup-code"
                  name="code"
                  class="code-input"
                  type="text"
                  inputmode="numeric"
                  autocomplete="one-time-code"
                  pattern="[0-9]{6}"
                  maxlength="16"
                  required
                  formControlName="code"
                  [attr.aria-invalid]="setupSubmitted() && !validSetupTotp()"
                  [attr.aria-describedby]="
                    setupSubmitted() && !validSetupTotp()
                      ? 'mfa-setup-hint mfa-setup-error'
                      : 'mfa-setup-hint'
                  "
                />
                @if (setupSubmitted() && !validSetupTotp()) {
                  <span id="mfa-setup-error" class="field-error">Введите 6 цифр кода.</span>
                }
              </div>
              <button class="btn btn-primary" type="submit" [disabled]="pending()">
                {{ pending() ? 'Проверяем…' : 'Подтвердить и включить' }}
              </button>
            </form>
          } @else {
            <p class="muted">
              Не удалось подготовить ключ. Попробуйте ещё раз или вернитесь к вводу пароля.
            </p>
            <button class="btn" type="button" (click)="loadMfaSetup()">Повторить настройку</button>
          }
          <button class="btn" type="button" (click)="backToCredentials()">
            Вернуться к вводу пароля
          </button>
        }

        @case ('recoveryCodes') {
          <p>
            Двухфакторная защита включена. Сохраните каждый резервный код в надёжном месте: он
            понадобится, если приложение-аутентификатор недоступно.
          </p>
          @if (recoveryCodes().length) {
            <ul class="recovery-codes">
              @for (code of recoveryCodes(); track code) {
                <li class="break-anywhere">{{ code }}</li>
              }
            </ul>
            <button class="btn" type="button" (click)="copyRecoveryCodes()">
              Скопировать коды
            </button>
          } @else {
            <p class="muted">Сервер не вернул новые резервные коды.</p>
          }
          @if (copyStatus(); as status) {
            <p role="status">{{ status }}</p>
          }
          <button class="btn btn-primary" type="button" (click)="finishLogin()">
            Я сохранил коды — продолжить
          </button>
        }
      }
    </section>
  `,
})
export class AuthLoginPageComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly returnUrl = safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl'));
  private readonly errorSummary = viewChild<ElementRef<HTMLElement>>('errorSummary');
  private readonly stepHeading = viewChild<ElementRef<HTMLElement>>('stepHeading');
  private mfaTicket: string | null = null;
  private mfaExpiresAt: string | null = null;

  readonly credentialsForm = this.fb.group({
    email: this.fb.control('', [Validators.required, Validators.email]),
    password: this.fb.control('', [Validators.required, Validators.minLength(15)]),
    rememberMe: this.fb.control(false),
  });
  readonly mfaForm = this.fb.group({
    code: this.fb.control(''),
    recoveryCode: this.fb.control(''),
  });
  readonly setupForm = this.fb.group({ code: this.fb.control('') });
  readonly step = signal<'credentials' | 'mfa' | 'mfaSetup' | 'recoveryCodes'>('credentials');
  readonly pending = signal(false);
  readonly resendPending = signal(false);
  readonly submitted = signal(false);
  readonly mfaSubmitted = signal(false);
  readonly setupSubmitted = signal(false);
  readonly showPassword = signal(false);
  readonly useRecoveryCode = signal(false);
  readonly error = signal<string | null>(null);
  readonly notice = signal<string | null>(null);
  readonly emailNotConfirmed = signal(false);
  readonly setupPending = signal(false);
  readonly setupInfo = signal<MfaSetupInfo | null>(null);
  readonly recoveryCodes = signal<string[]>([]);
  readonly copyStatus = signal<string | null>(null);

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Вход',
      description: 'Вход в аккаунт литературной платформы Memorial.',
      canonicalUrl: seo.absoluteUrl('/login'),
      robots: 'index, follow',
    });
  }

  validTotp(): boolean {
    return /^\d{6}$/.test(normalizeOtp(this.mfaForm.controls.code.value));
  }

  validSetupTotp(): boolean {
    return /^\d{6}$/.test(normalizeOtp(this.setupForm.controls.code.value));
  }

  submitCredentials(): void {
    this.submitted.set(true);
    this.clearError();
    this.notice.set(null);
    this.emailNotConfirmed.set(false);
    if (this.credentialsForm.invalid) {
      this.fail('Проверьте email и пароль. Исправьте отмеченные поля.');
      return;
    }

    const { email, password, rememberMe } = this.credentialsForm.getRawValue();
    this.pending.set(true);
    this.auth.login(email.trim(), password, rememberMe).subscribe({
      next: (response) => {
        this.pending.set(false);
        if (response.status === 'authenticated') {
          this.finishLogin();
          return;
        }
        this.mfaTicket = response.mfaTicket;
        this.mfaExpiresAt = response.expiresAt;
        this.step.set(response.status === 'mfaRequired' ? 'mfa' : 'mfaSetup');
        this.focusStep();
        if (response.status === 'mfaSetupRequired') {
          this.loadMfaSetup();
        }
      },
      error: (error: HttpErrorResponse) => {
        this.pending.set(false);
        if (error.status === 401) {
          this.fail('Неверный email или пароль.');
        } else if (error.status === 403 && problemCode(error) === 'email_not_confirmed') {
          this.emailNotConfirmed.set(true);
          this.fail(
            'Email не подтверждён. Подтвердите адрес из письма или отправьте письмо повторно.',
          );
        } else {
          this.fail('Не удалось выполнить вход. Попробуйте позже.');
        }
      },
    });
  }

  resendConfirmation(): void {
    const email = this.credentialsForm.controls.email.value.trim();
    if (!email) {
      this.fail('Введите email, чтобы повторно отправить письмо.');
      return;
    }
    this.resendPending.set(true);
    this.auth.resendConfirmation(email).subscribe({
      next: (response) => {
        this.resendPending.set(false);
        this.notice.set(response.message);
      },
      error: () => {
        this.resendPending.set(false);
        this.notice.set('Если адрес можно использовать, письмо подтверждения будет отправлено.');
      },
    });
  }

  submitMfa(): void {
    this.mfaSubmitted.set(true);
    this.clearError();
    if (!this.mfaTicket || this.ticketExpired()) {
      this.fail('Сессия проверки истекла, войдите заново. Вернитесь к вводу пароля.');
      return;
    }
    if (this.useRecoveryCode()) {
      if (!this.mfaForm.controls.recoveryCode.value.trim()) {
        this.fail('Введите резервный код.');
        return;
      }
    } else if (!this.validTotp()) {
      this.fail('Введите 6 цифр кода из приложения.');
      return;
    }

    this.pending.set(true);
    const request = this.useRecoveryCode()
      ? this.auth.mfaRecovery(this.mfaTicket, this.mfaForm.controls.recoveryCode.value.trim())
      : this.auth.mfaVerify(this.mfaTicket, normalizeOtp(this.mfaForm.controls.code.value));
    request.subscribe({
      next: (response) => this.acceptMfaResponse(response),
      error: () => {
        this.pending.set(false);
        this.fail('Код не принят или сессия проверки истекла. Проверьте код либо войдите заново.');
      },
    });
  }

  loadMfaSetup(): void {
    if (!this.mfaTicket) {
      this.fail('Сессия настройки истекла, войдите заново.');
      return;
    }
    this.setupPending.set(true);
    this.clearError();
    this.auth.mfaSetup(this.mfaTicket).subscribe({
      next: (setup) => {
        this.setupPending.set(false);
        this.setupInfo.set(setup);
      },
      error: () => {
        this.setupPending.set(false);
        this.setupInfo.set(null);
        this.fail(
          'Не удалось подготовить двухфакторную защиту. Повторите попытку или войдите заново.',
        );
      },
    });
  }

  enableMfa(): void {
    this.setupSubmitted.set(true);
    this.clearError();
    if (!this.mfaTicket || this.ticketExpired()) {
      this.fail('Сессия настройки истекла, войдите заново.');
      return;
    }
    if (!this.validSetupTotp()) {
      this.fail('Введите 6 цифр кода из приложения.');
      return;
    }
    this.pending.set(true);
    this.auth
      .mfaEnable(normalizeOtp(this.setupForm.controls.code.value), this.mfaTicket)
      .subscribe({
        next: (response) => {
          this.pending.set(false);
          this.recoveryCodes.set(response.recoveryCodes ?? []);
          this.step.set('recoveryCodes');
          this.focusStep();
        },
        error: () => {
          this.pending.set(false);
          this.fail('Код не принят. Проверьте время на устройстве и попробуйте ещё раз.');
        },
      });
  }

  backToCredentials(): void {
    this.mfaTicket = null;
    this.mfaExpiresAt = null;
    this.step.set('credentials');
    this.mfaForm.reset();
    this.setupForm.reset();
    this.setupInfo.set(null);
    this.mfaSubmitted.set(false);
    this.setupSubmitted.set(false);
    this.clearError();
    this.focusStep();
  }

  finishLogin(): void {
    void this.router.navigateByUrl(this.returnUrl);
  }

  clearError(): void {
    this.error.set(null);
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

  private acceptMfaResponse(response: LoginResponse): void {
    this.pending.set(false);
    if (response.status === 'authenticated') {
      this.finishLogin();
    } else {
      this.fail('Проверка не завершена. Войдите заново.');
    }
  }

  private ticketExpired(): boolean {
    return this.mfaExpiresAt !== null && Date.parse(this.mfaExpiresAt) <= Date.now();
  }

  private fail(message: string): void {
    this.error.set(message);
    setTimeout(() => this.errorSummary()?.nativeElement.focus());
  }

  private focusStep(): void {
    setTimeout(() => this.stepHeading()?.nativeElement.focus());
  }
}

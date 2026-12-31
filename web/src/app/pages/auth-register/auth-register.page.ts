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
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { problemDetail } from '../../core/auth/auth.utils';
import { SeoService } from '../../core/seo/seo.service';

@Component({
  selector: 'app-auth-register-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card auth-card" aria-labelledby="register-heading">
      <span class="eyebrow">Аккаунт</span>
      @if (!registered()) {
        <h1 id="register-heading" tabindex="-1">Регистрация</h1>
        <p class="muted">Открытые произведения и правовая жалоба доступны без регистрации.</p>

        @if (error(); as message) {
          <div class="alert-error" role="alert" tabindex="-1" #errorSummary>{{ message }}</div>
        }

        <form
          class="form-stack"
          [formGroup]="form"
          (ngSubmit)="submit()"
          novalidate
          aria-labelledby="register-heading"
        >
          <div class="field">
            <label for="register-name">Отображаемое имя</label>
            <input
              id="register-name"
              name="displayName"
              type="text"
              autocomplete="name"
              maxlength="100"
              required
              enterkeyhint="next"
              formControlName="displayName"
              [attr.aria-invalid]="submitted() && form.controls.displayName.invalid"
              [attr.aria-describedby]="
                submitted() && form.controls.displayName.invalid ? 'register-name-error' : null
              "
            />
            @if (submitted() && form.controls.displayName.invalid) {
              <span id="register-name-error" class="field-error"
                >Введите имя длиной от 1 до 100 символов.</span
              >
            }
          </div>

          <div class="field">
            <label for="register-email">Email</label>
            <input
              id="register-email"
              name="email"
              type="email"
              inputmode="email"
              autocomplete="email"
              autocapitalize="none"
              spellcheck="false"
              required
              enterkeyhint="next"
              formControlName="email"
              [attr.aria-invalid]="submitted() && form.controls.email.invalid"
              [attr.aria-describedby]="
                submitted() && form.controls.email.invalid ? 'register-email-error' : null
              "
            />
            @if (submitted() && form.controls.email.invalid) {
              <span id="register-email-error" class="field-error">Введите корректный email.</span>
            }
          </div>

          <div class="field">
            <label for="register-password">Пароль</label>
            <p id="password-rules" class="field-hint">
              Не менее 15 символов, без ограничения на набор символов — можно длинную фразу или
              менеджер паролей. Вставка разрешена.
            </p>
            <div class="password-row">
              <input
                id="register-password"
                name="password"
                [type]="showPassword() ? 'text' : 'password'"
                autocomplete="new-password"
                minlength="15"
                required
                enterkeyhint="done"
                formControlName="password"
                (input)="passwordLength.set($any($event.target).value.length)"
                [attr.aria-invalid]="submitted() && form.controls.password.invalid"
                [attr.aria-describedby]="
                  submitted() && form.controls.password.invalid
                    ? 'password-rules password-readiness register-password-error'
                    : 'password-rules password-readiness'
                "
              />
              <button
                class="password-toggle"
                type="button"
                [attr.aria-pressed]="showPassword()"
                [attr.aria-label]="showPassword() ? 'Скрыть пароль' : 'Показать пароль'"
                aria-controls="register-password"
                (click)="showPassword.set(!showPassword())"
              >
                {{ showPassword() ? 'Скрыть' : 'Показать' }}
              </button>
            </div>
            <small id="password-readiness">
              @if (passwordLength() === 0) {
                Проверяется только длина, без оценки «силы» пароля.
              } @else if (passwordLength() >= 15) {
                Длина достаточна: {{ passwordLength() }} символов.
              } @else {
                Добавьте ещё {{ 15 - passwordLength() }} символов до минимальной длины.
              }
            </small>
            @if (submitted() && form.controls.password.invalid) {
              <span id="register-password-error" class="field-error"
                >Пароль должен содержать не менее 15 символов.</span
              >
            }
          </div>

          <button class="btn btn-primary" type="submit" [disabled]="pending()">
            {{ pending() ? 'Создаём аккаунт…' : 'Создать аккаунт' }}
          </button>
        </form>
        <a routerLink="/login">Уже есть аккаунт? Войти</a>
      } @else {
        <h1 id="register-heading" tabindex="-1">Проверьте почту</h1>
        <div class="alert-success" role="status">{{ message() }}</div>
        <p>
          До подтверждения адреса вход и публикация могут быть ограничены. Чтение открытых
          произведений доступно без аккаунта.
        </p>
        @if (resendMessage(); as resend) {
          <p role="status">{{ resend }}</p>
        }
        <div class="form-actions">
          <button class="btn" type="button" (click)="resend()" [disabled]="resendPending()">
            {{ resendPending() ? 'Отправляем…' : 'Повторно отправить письмо' }}
          </button>
          <a class="btn btn-primary" routerLink="/login">Перейти ко входу</a>
        </div>
      }
    </section>
  `,
})
export class AuthRegisterPageComponent {
  private readonly auth = inject(AuthService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly errorSummary = viewChild<ElementRef<HTMLElement>>('errorSummary');
  private registeredEmail = '';

  readonly form = this.fb.group({
    displayName: this.fb.control('', [Validators.required, Validators.maxLength(100)]),
    email: this.fb.control('', [Validators.required, Validators.email]),
    password: this.fb.control('', [Validators.required, Validators.minLength(15)]),
  });
  readonly submitted = signal(false);
  readonly pending = signal(false);
  readonly resendPending = signal(false);
  readonly registered = signal(false);
  readonly showPassword = signal(false);
  readonly passwordLength = signal(0);
  readonly error = signal<string | null>(null);
  readonly message = signal('');
  readonly resendMessage = signal<string | null>(null);

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Регистрация',
      description: 'Создание аккаунта читателя и автора Memorial.',
      canonicalUrl: seo.absoluteUrl('/register'),
      robots: 'index, follow',
    });
  }

  submit(): void {
    this.submitted.set(true);
    this.error.set(null);
    const value = this.form.getRawValue();
    if (!value.displayName.trim()) {
      this.form.controls.displayName.setErrors({ required: true });
    }
    if (this.form.invalid) {
      this.fail('Проверьте отмеченные поля и правила пароля.');
      return;
    }

    this.registeredEmail = value.email.trim();
    this.pending.set(true);
    this.auth.register(this.registeredEmail, value.password, value.displayName.trim()).subscribe({
      next: (response) => {
        this.pending.set(false);
        this.message.set(response.message);
        this.registered.set(true);
      },
      error: (error: HttpErrorResponse) => {
        this.pending.set(false);
        this.fail(
          problemDetail(error, 'Не удалось создать аккаунт. Проверьте поля и попробуйте ещё раз.'),
        );
      },
    });
  }

  resend(): void {
    this.resendPending.set(true);
    this.resendMessage.set(null);
    this.auth.resendConfirmation(this.registeredEmail).subscribe({
      next: (response) => {
        this.resendPending.set(false);
        this.resendMessage.set(response.message);
      },
      error: () => {
        this.resendPending.set(false);
        this.resendMessage.set(
          'Если адрес можно использовать, письмо подтверждения будет отправлено.',
        );
      },
    });
  }

  private fail(message: string): void {
    this.error.set(message);
    setTimeout(() => this.errorSummary()?.nativeElement.focus());
  }
}

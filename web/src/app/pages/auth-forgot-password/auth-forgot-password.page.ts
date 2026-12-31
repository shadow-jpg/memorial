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
import { SeoService } from '../../core/seo/seo.service';

@Component({
  selector: 'app-auth-forgot-password-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card auth-card" aria-labelledby="forgot-heading">
      <span class="eyebrow">Восстановление доступа</span>
      <h1 id="forgot-heading">Восстановление пароля</h1>
      <p class="muted">
        Мы покажем одинаковый ответ независимо от того, зарегистрирован ли этот адрес.
      </p>

      @if (error(); as message) {
        <div class="alert-error" role="alert" tabindex="-1" #errorSummary>{{ message }}</div>
      }
      @if (message(); as message) {
        <div class="alert-success" role="status">{{ message }}</div>
      }

      <form
        class="form-stack"
        [formGroup]="form"
        (ngSubmit)="submit()"
        novalidate
        aria-labelledby="forgot-heading"
      >
        <div class="field">
          <label for="forgot-email">Email</label>
          <input
            id="forgot-email"
            name="email"
            type="email"
            inputmode="email"
            autocomplete="email"
            autocapitalize="none"
            spellcheck="false"
            required
            formControlName="email"
            [attr.aria-invalid]="submitted() && form.controls.email.invalid"
            [attr.aria-describedby]="
              submitted() && form.controls.email.invalid ? 'forgot-email-error' : null
            "
          />
          @if (submitted() && form.controls.email.invalid) {
            <span id="forgot-email-error" class="field-error">Введите корректный email.</span>
          }
        </div>
        <button class="btn btn-primary" type="submit" [disabled]="pending()">
          {{ pending() ? 'Отправляем…' : 'Отправить ссылку для сброса' }}
        </button>
      </form>
      <a routerLink="/login">Вернуться ко входу</a>
    </section>
  `,
})
export class AuthForgotPasswordPageComponent {
  private readonly auth = inject(AuthService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly errorSummary = viewChild<ElementRef<HTMLElement>>('errorSummary');

  readonly form = this.fb.group({
    email: this.fb.control('', [Validators.required, Validators.email]),
  });
  readonly submitted = signal(false);
  readonly pending = signal(false);
  readonly message = signal<string | null>(null);
  readonly error = signal<string | null>(null);

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Восстановление пароля',
      description: 'Запрос ссылки для безопасного восстановления доступа к аккаунту Memorial.',
      canonicalUrl: seo.absoluteUrl('/forgot-password'),
      robots: 'noindex, follow',
    });
  }

  submit(): void {
    this.submitted.set(true);
    this.message.set(null);
    this.error.set(null);
    if (this.form.invalid) {
      this.fail('Введите корректный email.');
      return;
    }
    this.pending.set(true);
    this.auth.forgotPassword(this.form.controls.email.value.trim()).subscribe({
      next: (response) => {
        this.pending.set(false);
        this.message.set(
          response.message ||
            'Если для этого адреса есть учётная запись, мы отправили письмо с инструкциями. Проверьте почту.',
        );
      },
      error: () => {
        this.pending.set(false);
        this.fail('Не удалось отправить запрос. Попробуйте позже.');
      },
    });
  }

  private fail(message: string): void {
    this.error.set(message);
    setTimeout(() => this.errorSummary()?.nativeElement.focus());
  }
}

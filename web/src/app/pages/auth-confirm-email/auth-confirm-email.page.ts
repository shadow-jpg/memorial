import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { SeoService } from '../../core/seo/seo.service';

@Component({
  selector: 'app-auth-confirm-email-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card auth-card" aria-labelledby="confirm-heading">
      <span class="eyebrow">Аккаунт</span>
      <h1 id="confirm-heading">Подтверждение email</h1>

      @if (status() === 'ready') {
        <p>
          Нажмите, чтобы подтвердить этот адрес. Действие выполняется только по вашему явному
          запросу.
        </p>
        <button class="btn btn-primary" type="button" (click)="confirm()">Подтвердить email</button>
      }
      @if (status() === 'pending') {
        <p role="status">Подтверждаем адрес…</p>
      }
      @if (status() === 'success') {
        <div class="alert-success" role="status">{{ message() || 'Email подтверждён.' }}</div>
        <a class="btn btn-primary" routerLink="/login">Перейти ко входу</a>
      }
      @if (status() === 'missing') {
        <p class="alert-notice">
          Ссылка не содержит параметров подтверждения. Можно запросить новое письмо ниже.
        </p>
      }
      @if (status() === 'error') {
        <div class="alert-error" role="alert" tabindex="-1" #errorSummary>
          Ссылка недействительна или истекла. Запросите новое письмо.
        </div>
      }

      @if (status() === 'missing' || status() === 'error') {
        <form
          class="form-stack"
          [formGroup]="form"
          (ngSubmit)="resend()"
          novalidate
          aria-labelledby="resend-heading"
        >
          <h2 id="resend-heading">Получить новое письмо</h2>
          @if (resendMessage(); as message) {
            <div class="alert-success" role="status">{{ message }}</div>
          }
          <div class="field">
            <label for="confirm-resend-email">Email</label>
            <input
              id="confirm-resend-email"
              name="email"
              type="email"
              inputmode="email"
              autocomplete="email"
              required
              formControlName="email"
              [attr.aria-invalid]="submitted() && form.controls.email.invalid"
              [attr.aria-describedby]="
                submitted() && form.controls.email.invalid ? 'confirm-resend-email-error' : null
              "
            />
            @if (submitted() && form.controls.email.invalid) {
              <span id="confirm-resend-email-error" class="field-error"
                >Введите корректный email.</span
              >
            }
          </div>
          <button class="btn btn-primary" type="submit" [disabled]="resendPending()">
            {{ resendPending() ? 'Отправляем…' : 'Отправить письмо повторно' }}
          </button>
        </form>
      }
    </section>
  `,
})
export class AuthConfirmEmailPageComponent {
  private readonly auth = inject(AuthService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly errorSummary = viewChild<ElementRef<HTMLElement>>('errorSummary');
  private readonly userId = inject(ActivatedRoute).snapshot.queryParamMap.get('userId');
  private readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token');

  readonly form = this.fb.group({
    email: this.fb.control('', [Validators.required, Validators.email]),
  });
  readonly status = signal<'ready' | 'pending' | 'success' | 'error' | 'missing'>(
    this.userId && this.token ? 'ready' : 'missing',
  );
  readonly submitted = signal(false);
  readonly resendPending = signal(false);
  readonly message = signal('');
  readonly resendMessage = signal<string | null>(null);

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Подтверждение email',
      description: 'Подтверждение адреса электронной почты аккаунта Memorial.',
      canonicalUrl: seo.absoluteUrl('/confirm-email'),
      robots: 'noindex, follow',
    });
  }

  confirm(): void {
    if (!this.userId || !this.token || this.status() === 'pending') {
      return;
    }
    this.status.set('pending');
    this.auth.confirmEmail(this.userId, this.token).subscribe({
      next: (response) => {
        this.message.set(response.message);
        this.status.set('success');
      },
      error: () => {
        this.status.set('error');
        setTimeout(() => this.errorSummary()?.nativeElement.focus());
      },
    });
  }

  resend(): void {
    this.submitted.set(true);
    this.resendMessage.set(null);
    if (this.form.invalid) {
      return;
    }
    this.resendPending.set(true);
    this.auth.resendConfirmation(this.form.controls.email.value.trim()).subscribe({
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
}

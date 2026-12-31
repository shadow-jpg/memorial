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
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { problemDetail } from '../../core/auth/auth.utils';
import { SeoService } from '../../core/seo/seo.service';

@Component({
  selector: 'app-auth-reset-password-page',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card auth-card" aria-labelledby="reset-heading">
      <span class="eyebrow">Восстановление доступа</span>
      <h1 id="reset-heading">Новый пароль</h1>

      @if (!hasToken) {
        <div class="alert-error" role="alert">
          Ссылка для сброса неполная. Запросите новую ссылку — форма нового пароля недоступна без
          одноразового токена.
        </div>
        <a class="btn btn-primary" routerLink="/forgot-password">Запросить новую ссылку</a>
      } @else if (resetComplete()) {
        <div class="alert-success" role="status">Пароль обновлён. Старые сессии завершены.</div>
        <a class="btn btn-primary" routerLink="/login">Войти с новым паролем</a>
      } @else {
        @if (error(); as message) {
          <div class="alert-error" role="alert" tabindex="-1" #errorSummary>{{ message }}</div>
        }
        <form
          class="form-stack"
          [formGroup]="form"
          (ngSubmit)="submit()"
          novalidate
          aria-labelledby="reset-heading"
        >
          <div class="field">
            <label for="reset-password">Новый пароль</label>
            <p id="reset-password-rules" class="field-hint">
              Не менее 15 символов. Можно использовать длинную фразу, вставку и менеджер паролей.
            </p>
            <div class="password-row">
              <input
                id="reset-password"
                name="newPassword"
                [type]="showPassword() ? 'text' : 'password'"
                autocomplete="new-password"
                minlength="15"
                required
                formControlName="newPassword"
                [attr.aria-invalid]="submitted() && form.controls.newPassword.invalid"
                [attr.aria-describedby]="
                  submitted() && form.controls.newPassword.invalid
                    ? 'reset-password-rules reset-password-error'
                    : 'reset-password-rules'
                "
              />
              <button
                class="password-toggle"
                type="button"
                [attr.aria-pressed]="showPassword()"
                [attr.aria-label]="showPassword() ? 'Скрыть пароль' : 'Показать пароль'"
                aria-controls="reset-password"
                (click)="showPassword.set(!showPassword())"
              >
                {{ showPassword() ? 'Скрыть' : 'Показать' }}
              </button>
            </div>
            @if (submitted() && form.controls.newPassword.invalid) {
              <span id="reset-password-error" class="field-error"
                >Пароль должен содержать не менее 15 символов.</span
              >
            }
          </div>
          <button class="btn btn-primary" type="submit" [disabled]="pending()">
            {{ pending() ? 'Сохраняем…' : 'Сохранить новый пароль' }}
          </button>
        </form>
        @if (error()) {
          <a routerLink="/forgot-password">Запросить новую ссылку для сброса</a>
        }
      }
    </section>
  `,
})
export class AuthResetPasswordPageComponent {
  private readonly auth = inject(AuthService);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly errorSummary = viewChild<ElementRef<HTMLElement>>('errorSummary');
  private readonly userId = inject(ActivatedRoute).snapshot.queryParamMap.get('userId');
  private readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token');

  readonly hasToken = Boolean(this.userId && this.token);
  readonly form = this.fb.group({
    newPassword: this.fb.control('', [Validators.required, Validators.minLength(15)]),
  });
  readonly submitted = signal(false);
  readonly pending = signal(false);
  readonly resetComplete = signal(false);
  readonly showPassword = signal(false);
  readonly error = signal<string | null>(null);

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Новый пароль',
      description: 'Установка нового пароля аккаунта Memorial по одноразовой ссылке.',
      canonicalUrl: seo.absoluteUrl('/reset-password'),
      robots: 'noindex, follow',
    });
  }

  submit(): void {
    this.submitted.set(true);
    this.error.set(null);
    if (!this.userId || !this.token) {
      return;
    }
    if (this.form.invalid) {
      this.fail('Введите новый пароль длиной не менее 15 символов.');
      return;
    }
    this.pending.set(true);
    this.auth
      .resetPassword(this.userId, this.token, this.form.controls.newPassword.value)
      .subscribe({
        next: () => {
          this.pending.set(false);
          this.form.reset();
          this.resetComplete.set(true);
        },
        error: (error: HttpErrorResponse) => {
          this.pending.set(false);
          this.fail(
            problemDetail(error, 'Ссылка недействительна или истекла. Запросите новую ссылку.'),
          );
        },
      });
  }

  private fail(message: string): void {
    this.error.set(message);
    setTimeout(() => this.errorSummary()?.nativeElement.focus());
  }
}

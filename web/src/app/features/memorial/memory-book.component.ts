import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { PublicMemoryBookEntryDto } from '../../core/moderation/moderation.models';
import { newOperationKey } from '../copyright/copyright-ui.utils';
import { MemoryBookApiService } from './memory-book-api.service';

@Component({
  selector: 'app-memory-book',
  imports: [DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './memory-book.component.html',
  styleUrl: './memory-book.component.css',
})
export class MemoryBookComponent implements OnInit {
  private readonly api = inject(MemoryBookApiService);
  private readonly auth = inject(AuthService);
  protected readonly account = this.auth.account;
  protected readonly sessionLoaded = this.auth.sessionLoaded;
  protected readonly items = signal<PublicMemoryBookEntryDto[]>([]);
  protected readonly loading = signal(false);
  protected readonly loadFailed = signal(false);
  protected readonly draft = signal('');
  protected readonly honeypotWebsite = signal('');
  protected readonly submitting = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly idempotencyKey = signal(newOperationKey());

  ngOnInit(): void {
    this.loadApproved();
  }

  protected loadApproved(): void {
    this.loading.set(true);
    this.loadFailed.set(false);
    this.api.getApproved().pipe(
      catchError(() => {
        this.loadFailed.set(true);
        return of(null);
      }),
    ).subscribe((response) => {
      this.items.set(response?.items ?? []);
      this.loading.set(false);
    });
  }

  protected updateDraft(event: Event): void {
    this.draft.set((event.target as HTMLTextAreaElement).value);
  }

  protected updateHoneypot(event: Event): void {
    this.honeypotWebsite.set((event.target as HTMLInputElement).value);
  }

  protected submit(event: Event): void {
    event.preventDefault();
    const text = this.draft().trim();
    if (text.length < 10 || text.length > 2000) {
      this.error.set('Запись должна содержать от 10 до 2000 символов.');
      return;
    }
    if (this.submitting()) return;
    this.submitting.set(true);
    this.error.set('');
    this.notice.set('');
    this.api.submit(text, this.honeypotWebsite(), this.idempotencyKey()).subscribe({
      next: () => {
        this.submitting.set(false);
        this.draft.set('');
        this.honeypotWebsite.set('');
        this.idempotencyKey.set(newOperationKey());
        this.notice.set('Запись принята и ожидает проверки модератором. Она не публикуется автоматически и появится на странице после проверки.');
      },
      error: (error: HttpErrorResponse) => {
        this.submitting.set(false);
        this.error.set(typeof error.error?.detail === 'string'
          ? error.error.detail
          : 'Не удалось отправить запись. Проверьте соединение и повторите.');
      },
    });
  }
}

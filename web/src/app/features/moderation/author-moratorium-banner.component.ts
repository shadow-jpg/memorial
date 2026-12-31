import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  ViewChild,
  computed,
  inject,
  output,
  signal,
} from '@angular/core';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { AuthorMoratoriumDto } from '../../core/moderation/moderation.models';
import { moderationApiError } from './moderation-ui.utils';

@Component({
  selector: 'app-author-moratorium-banner',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './author-moratorium-banner.component.html',
  styleUrl: './author-moratorium-banner.component.css',
})
export class AuthorMoratoriumBannerComponent implements OnInit {
  private readonly api = inject(ModerationApiService);
  readonly activeChange = output<AuthorMoratoriumDto[]>();
  protected readonly moratoriums = signal<AuthorMoratoriumDto[]>([]);
  protected readonly activeMoratoriums = computed(() =>
    this.moratoriums().filter((item) => item.status === 'active'));
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly appealText = signal('');
  protected readonly submitting = signal(false);
  private selected: AuthorMoratoriumDto | null = null;

  @ViewChild('appealDialog') private appealDialog?: ElementRef<HTMLDialogElement>;

  ngOnInit(): void {
    this.api.getMyMoratoriums().subscribe({
      next: (items) => {
        this.moratoriums.set(items);
        this.activeChange.emit(this.activeMoratoriums());
      },
      error: (error: HttpErrorResponse) => {
        this.error.set(moderationApiError(error, 'Не удалось проверить ограничения ваших произведений.'));
        this.activeChange.emit([]);
      },
    });
  }

  protected openAppeal(item: AuthorMoratoriumDto): void {
    this.selected = item;
    this.appealText.set('');
    this.error.set('');
    this.notice.set('');
    this.appealDialog?.nativeElement.showModal();
  }

  protected updateAppealText(event: Event): void {
    this.appealText.set((event.target as HTMLTextAreaElement).value);
  }

  protected submitAppeal(event: Event): void {
    event.preventDefault();
    const text = this.appealText().trim();
    if (!this.selected || this.submitting()) return;
    if (text.length < 10) {
      this.error.set('Текст апелляции должен содержать не менее 10 символов.');
      return;
    }
    this.submitting.set(true);
    this.error.set('');
    this.api.submitMoratoriumAppeal(this.selected.id, text).subscribe({
      next: () => {
        this.submitting.set(false);
        this.appealDialog?.nativeElement.close();
        this.notice.set('Апелляция отправлена и ожидает рассмотрения модератором.');
        this.appealText.set('');
      },
      error: (error: HttpErrorResponse) => {
        this.submitting.set(false);
        this.error.set(moderationApiError(error, 'Не удалось отправить апелляцию.'));
      },
    });
  }
}

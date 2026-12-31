import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  ViewChild,
  inject,
  signal,
} from '@angular/core';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { StaffMemoryBookEntryDto } from '../../core/moderation/moderation.models';
import { memoryBookStatusLabel, moderationApiError } from './moderation-ui.utils';

@Component({
  selector: 'app-memory-book-moderation-panel',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './memory-book-moderation-panel.component.html',
  styleUrl: './moderation-panels.css',
})
export class MemoryBookModerationPanelComponent implements OnInit {
  private readonly api = inject(ModerationApiService);
  protected readonly items = signal<StaffMemoryBookEntryDto[]>([]);
  protected readonly statusFilter = signal('pending');
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly rejectReason = signal('');
  private selectedId: string | null = null;
  readonly memoryBookStatusLabel = memoryBookStatusLabel;

  @ViewChild('rejectDialog') private rejectDialog?: ElementRef<HTMLDialogElement>;

  ngOnInit(): void {
    this.loadItems();
  }

  protected loadItems(): void {
    this.loading.set(true);
    this.error.set('');
    this.api.listMemoryBookForStaff(this.statusFilter() || undefined).subscribe({
      next: (response) => {
        this.items.set(response.items);
        this.loading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.error.set(moderationApiError(error, 'Не удалось загрузить записи книги памяти.'));
      },
    });
  }

  protected updateStatus(event: Event): void {
    this.statusFilter.set((event.target as HTMLSelectElement).value);
    this.loadItems();
  }

  protected approve(entry: StaffMemoryBookEntryDto): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.api.approveMemoryBookEntry(entry.id).subscribe({
      next: () => this.completeAction('Запись одобрена и опубликована в книге памяти.'),
      error: (error) => this.failAction(error, 'Не удалось одобрить запись.'),
    });
  }

  protected openReject(entry: StaffMemoryBookEntryDto): void {
    this.selectedId = entry.id;
    this.rejectReason.set('');
    this.error.set('');
    this.rejectDialog?.nativeElement.showModal();
  }

  protected updateRejectReason(event: Event): void {
    this.rejectReason.set((event.target as HTMLTextAreaElement).value);
  }

  protected submitReject(event: Event): void {
    event.preventDefault();
    const reason = this.rejectReason().trim();
    if (!this.selectedId || reason.length < 3 || this.busy()) return;
    this.busy.set(true);
    this.api.rejectMemoryBookEntry(this.selectedId, reason).subscribe({
      next: () => {
        this.rejectDialog?.nativeElement.close();
        this.completeAction('Запись отклонена с причиной и не показывается публично.');
      },
      error: (error) => this.failAction(error, 'Не удалось отклонить запись.'),
    });
  }

  protected returnToPending(entry: StaffMemoryBookEntryDto): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.api.returnMemoryBookEntryToPending(entry.id).subscribe({
      next: () => this.completeAction('Запись возвращена на премодерацию и скрыта с публичной страницы.'),
      error: (error) => this.failAction(error, 'Не удалось вернуть запись на проверку.'),
    });
  }

  private completeAction(message: string): void {
    this.busy.set(false);
    this.notice.set(message);
    this.selectedId = null;
    this.rejectReason.set('');
    this.loadItems();
  }

  private failAction(error: unknown, fallback: string): void {
    this.busy.set(false);
    this.error.set(moderationApiError(error, fallback));
  }
}

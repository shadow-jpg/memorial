import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { ModerationAppealDto } from '../../core/moderation/moderation.models';
import { moderationApiError } from './moderation-ui.utils';

@Component({
  selector: 'app-moratorium-appeals-panel',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './moratorium-appeals-panel.component.html',
  styleUrl: './moderation-panels.css',
})
export class MoratoriumAppealsPanelComponent implements OnInit {
  private readonly api = inject(ModerationApiService);
  protected readonly items = signal<ModerationAppealDto[]>([]);
  protected readonly statusFilter = signal('pending');
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');

  ngOnInit(): void {
    this.loadItems();
  }

  protected loadItems(): void {
    this.loading.set(true);
    this.error.set('');
    this.api.listMoratoriumAppeals(this.statusFilter() || undefined).subscribe({
      next: (items) => {
        this.items.set(items);
        this.loading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.error.set(moderationApiError(error, 'Не удалось загрузить апелляции.'));
      },
    });
  }

  protected updateStatus(event: Event): void {
    this.statusFilter.set((event.target as HTMLSelectElement).value);
    this.loadItems();
  }

  protected resolve(
    appeal: ModerationAppealDto,
    decision: 'accepted' | 'rejected',
    note: string,
  ): void {
    if (this.busy()) return;
    if (!note.trim()) {
      this.error.set('Укажите мотивировку решения.');
      return;
    }
    this.busy.set(true);
    this.error.set('');
    this.api.resolveMoratoriumAppeal(appeal.id, { decision, note: note.trim() }).subscribe({
      next: () => {
        this.busy.set(false);
        this.notice.set(decision === 'accepted'
          ? 'Апелляция удовлетворена, мораторий снят при отсутствии других ограничений.'
          : 'Апелляция отклонена с указанной мотивировкой.');
        this.loadItems();
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.error.set(moderationApiError(error, 'Не удалось сохранить решение по апелляции.'));
      },
    });
  }

  protected statusLabel(status: string): string {
    return status === 'pending' ? 'Ожидает решения' : status === 'accepted' ? 'Удовлетворена' : 'Отклонена';
  }
}

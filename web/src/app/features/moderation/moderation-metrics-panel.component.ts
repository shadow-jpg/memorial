import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { ModerationMetricsDto, UserReputationDto } from '../../core/moderation/moderation.models';
import { moderationApiError } from './moderation-ui.utils';

@Component({
  selector: 'app-moderation-metrics-panel',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './moderation-metrics-panel.component.html',
  styleUrl: './moderation-panels.css',
})
export class ModerationMetricsPanelComponent implements OnInit {
  private readonly api = inject(ModerationApiService);
  protected readonly metrics = signal<ModerationMetricsDto | null>(null);
  protected readonly reputation = signal<UserReputationDto | null>(null);
  protected readonly reputationUserId = signal('');
  protected readonly loading = signal(false);
  protected readonly error = signal('');

  ngOnInit(): void {
    this.loadMetrics();
  }

  protected loadMetrics(): void {
    this.loading.set(true);
    this.error.set('');
    this.api.getModerationMetrics().subscribe({
      next: (value) => {
        this.metrics.set(value);
        this.loading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.error.set(moderationApiError(error, 'Не удалось загрузить метрики.'));
      },
    });
  }

  protected loadReputation(): void {
    const userId = this.reputationUserId().trim();
    if (!userId) {
      this.error.set('Укажите GUID пользователя.');
      return;
    }
    this.error.set('');
    this.api.getUserReputation(userId).subscribe({
      next: (value) => this.reputation.set(value),
      error: (error: HttpErrorResponse) => {
        this.error.set(moderationApiError(error, 'Не удалось загрузить внутренний профиль.'));
      },
    });
  }

  protected updateReputationUserId(event: Event): void {
    this.reputationUserId.set((event.target as HTMLInputElement).value);
  }

  protected hoursLabel(value: number | null): string {
    return value === null ? 'недостаточно данных' : `${value.toFixed(1)} ч`;
  }

  protected rateLabel(value: number | null): string {
    return value === null ? 'недостаточно данных' : `${(value * 100).toFixed(1)}%`;
  }
}

import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  Input,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { RecommendationApiService } from '../../core/recommendations/recommendation-api.service';
import {
  NotInterestedItemDto,
  RecommendationFeedDto,
  RecommendationItemDto,
} from '../../core/recommendations/recommendation.models';

export interface DismissedRecommendation {
  item: RecommendationItemDto;
  removedAt: number;
}

let nextShelfId = 0;

export function workTypeLabel(type: string): string {
  const labels: Record<string, string> = {
    poem: 'Стихотворение',
    longPoem: 'Поэма',
    prose: 'Проза',
    collection: 'Сборник',
    book: 'Книга',
  };
  return labels[type] ?? type;
}

@Component({
  selector: 'app-recommendation-shelf',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './recommendation-shelf.component.html',
  styleUrl: './recommendation-shelf.component.css',
})
export class RecommendationShelfComponent implements OnInit {
  @Input() source: 'forYou' | 'work' = 'forYou';
  @Input() workId?: string;
  @Input() title = 'Рекомендации для вас';

  protected readonly auth = inject(AuthService);
  private readonly api = inject(RecommendationApiService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly headingId = `recommendation-shelf-${++nextShelfId}`;
  protected readonly feed = signal<RecommendationFeedDto | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal(false);
  protected readonly feedbackError = signal('');
  protected readonly feedbackStatus = signal('');
  protected readonly dismissed = signal<DismissedRecommendation[]>([]);
  protected readonly hiddenLocallyIds = signal<Set<string>>(new Set());
  protected readonly notInterestedItems = signal<NotInterestedItemDto[]>([]);
  protected readonly showHiddenList = signal(false);
  protected readonly hiddenListLoading = signal(false);
  protected readonly hiddenListError = signal(false);
  protected readonly isAuthenticated = computed(() => this.auth.account() !== null);
  protected readonly visibleItems = computed(
    () =>
      this.feed()?.items.filter((item) => !this.hiddenLocallyIds().has(item.work.id)) ?? [],
  );

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(false);
    this.feedbackError.set('');
    const request =
      this.source === 'work' && this.workId
        ? this.api.getForWork(this.workId, 6)
        : this.api.getForYou(12);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (feed) => {
        this.feed.set(feed);
        this.hiddenLocallyIds.set(new Set());
        this.dismissed.set([]);
        this.loading.set(false);
      },
      error: () => {
        this.feed.set(null);
        this.loading.set(false);
        this.error.set(true);
      },
    });
  }

  dismiss(item: RecommendationItemDto): void {
    const workId = item.work.id;
    this.feedbackError.set('');
    this.feedbackStatus.set('');
    this.hiddenLocallyIds.update((ids) => new Set(ids).add(workId));
    this.dismissed.update((entries) => [
      { item, removedAt: Date.now() },
      ...entries.filter((entry) => entry.item.work.id !== workId),
    ]);
    this.api
      .setFeedback(workId, 'notInterested')
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        error: (error: HttpErrorResponse) => {
          this.hiddenLocallyIds.update((ids) => {
            const restored = new Set(ids);
            restored.delete(workId);
            return restored;
          });
          this.dismissed.update((entries) =>
            entries.filter((entry) => entry.item.work.id !== workId),
          );
          this.feedbackError.set(
            error.status === 401
              ? 'Войдите, чтобы скрывать рекомендации.'
              : 'Не удалось сохранить отметку — попробуйте ещё раз.',
          );
        },
      });
  }

  undoDismiss(entry: DismissedRecommendation): void {
    const workId = entry.item.work.id;
    this.feedbackError.set('');
    this.api
      .setFeedback(workId, null)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.removeLocalDismissal(workId);
          this.feedbackStatus.set('Отметка снята — рекомендация возвращена.');
        },
        error: () => this.feedbackError.set('Не удалось снять отметку — попробуйте ещё раз.'),
      });
  }

  loadNotInterested(): void {
    this.showHiddenList.set(true);
    this.hiddenListLoading.set(true);
    this.hiddenListError.set(false);
    this.api
      .getNotInterested()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          this.notInterestedItems.set(response.items ?? []);
          this.hiddenListLoading.set(false);
        },
        error: () => {
          this.hiddenListLoading.set(false);
          this.hiddenListError.set(true);
        },
      });
  }

  restoreFromHidden(workId: string): void {
    this.feedbackError.set('');
    this.api
      .setFeedback(workId, null)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.notInterestedItems.update((entries) =>
            entries.filter((entry) => entry.workId !== workId),
          );
          this.removeLocalDismissal(workId);
          this.feedbackStatus.set('Отметка снята — рекомендация снова может появляться.');
        },
        error: () => this.feedbackError.set('Не удалось снять отметку — попробуйте ещё раз.'),
      });
  }

  protected readonly workTypeLabel = workTypeLabel;

  private removeLocalDismissal(workId: string): void {
    this.hiddenLocallyIds.update((ids) => {
      const restored = new Set(ids);
      restored.delete(workId);
      return restored;
    });
    this.dismissed.update((entries) => entries.filter((entry) => entry.item.work.id !== workId));
  }
}

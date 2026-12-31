import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ViewChild,
  computed,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { SeoService } from '../../core/seo/seo.service';
import { StudioWorkDto } from '../../core/studio/studio.models';
import { StudioApiService } from '../../core/studio/studio-api.service';
import { canUserDeleteInUi, workStatusLabel, workTypeLabel } from '../../core/studio/studio.utils';
import { AuthorMoratoriumDto } from '../../core/moderation/moderation.models';
import { AuthorMoratoriumBannerComponent } from '../../features/moderation/author-moratorium-banner.component';
import {
  DeletionCompletedEvent,
  DeletionDialogsComponent,
} from '../../shared/deletion/deletion-dialogs.component';

export type StudioStatusFilter = 'all' | 'draft' | 'review' | 'rejected' | 'published' | 'deleted';

@Component({
  selector: 'app-studio-page',
  imports: [RouterLink, DatePipe, DeletionDialogsComponent, AuthorMoratoriumBannerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './studio.page.html',
  styleUrl: './studio.page.css',
})
export class StudioPageComponent {
  private readonly api = inject(StudioApiService);
  private readonly auth = inject(AuthService);
  private readonly seo = inject(SeoService);
  protected readonly works = signal<StudioWorkDto[]>([]);
  protected readonly loading = signal(false);
  protected readonly loadError = signal('');
  protected readonly status = signal('');
  protected readonly actionError = signal('');
  protected readonly filter = signal<StudioStatusFilter>('all');
  protected readonly activeMoratoriums = signal<AuthorMoratoriumDto[]>([]);
  protected readonly account = this.auth.account;
  protected readonly sessionLoaded = this.auth.sessionLoaded;
  protected readonly isModerationStaff = computed(() => {
    const roles = this.account()?.roles ?? [];
    return roles.includes('Moderator') || roles.includes('Admin');
  });
  protected readonly filteredWorks = computed(() =>
    this.works().filter((work) => this.matchesFilter(work, this.filter())),
  );
  readonly workStatusLabel = workStatusLabel;
  readonly workTypeLabel = workTypeLabel;

  @ViewChild('deletionDialogs') private deletionDialogs?: DeletionDialogsComponent;

  constructor() {
    this.seo.setMeta({
      title: 'Студия автора',
      description: 'Личная рабочая область автора: произведения, черновики и статусы модерации.',
      canonicalUrl: this.seo.absoluteUrl('/studio'),
      robots: 'noindex, nofollow',
    });
    if (this.sessionLoaded()) {
      if (this.account()) {
        this.loadWorks();
      }
    } else {
      this.auth.loadSession().subscribe(() => {
        if (this.account()) {
          this.loadWorks();
        }
      });
    }
  }

  setFilter(filter: StudioStatusFilter): void {
    this.filter.set(filter);
  }

  loadWorks(): void {
    if (!this.account()) {
      return;
    }
    this.loading.set(true);
    this.loadError.set('');
    this.api.getWorks().subscribe({
      next: (works) => {
        this.works.set(works);
        this.loading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.loading.set(false);
        this.loadError.set(
          typeof error.error?.detail === 'string'
            ? error.error.detail
            : 'Не удалось загрузить произведения. Проверьте соединение и повторите.',
        );
      },
    });
  }

  canDelete(work: StudioWorkDto): boolean {
    return canUserDeleteInUi(this.account()?.roles ?? [], work, this.account()?.userId);
  }

  hasActiveMoratorium(work: StudioWorkDto): boolean {
    return this.activeMoratoriums().some((item) => item.workId === work.id);
  }

  openDeletion(work: StudioWorkDto, mode: 'soft' | 'hard', trigger: HTMLElement): void {
    this.status.set('');
    this.actionError.set('');
    this.deletionDialogs?.open('work', work.id, mode, trigger);
  }

  onDeletionCompleted(event: DeletionCompletedEvent): void {
    if (event.targetKind !== 'work') {
      return;
    }
    if (event.kind === 'soft' && event.work) {
      const updated = event.work;
      this.works.update((works) => works.map((work) => (work.id === updated.id ? updated : work)));
      this.status.set('Произведение убрано из публичного доступа — его можно восстановить.');
    } else if (event.kind === 'hard') {
      this.works.update((works) => works.filter((work) => work.id !== event.targetId));
      this.status.set('Произведение удалено полностью.');
    }
  }

  restore(work: StudioWorkDto): void {
    this.status.set('');
    this.actionError.set('');
    this.api.restoreWork(work.id).subscribe({
      next: (restored) => {
        this.works.update((works) =>
          works.map((item) => (item.id === restored.id ? restored : item)),
        );
        this.status.set('Произведение восстановлено.');
      },
      error: (error: HttpErrorResponse) => {
        this.actionError.set(
          typeof error.error?.detail === 'string'
            ? error.error.detail
            : 'Не удалось восстановить произведение.',
        );
      },
    });
  }

  private matchesFilter(work: StudioWorkDto, filter: StudioStatusFilter): boolean {
    if (filter === 'all') {
      return true;
    }
    if (filter === 'deleted') {
      return work.deletedAt !== null;
    }
    if (work.deletedAt !== null) {
      return false;
    }
    if (filter === 'review') {
      return work.isSubmittedForReview || work.submissionStatus === 'pendingReview';
    }
    if (filter === 'rejected') {
      return work.submissionStatus === 'rejected';
    }
    if (filter === 'published') {
      return workStatusLabel(work) === 'Опубликована';
    }
    return workStatusLabel(work) === 'Черновик';
  }
}

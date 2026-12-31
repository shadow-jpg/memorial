import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, Injector, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { SeoService } from '../../core/seo/seo.service';
import {
  ModerationSubmissionDetailResponse,
  SubmissionQueueItemDto,
} from '../../core/studio/studio.models';
import { StudioApiService } from '../../core/studio/studio-api.service';
import { BlockViewComponent } from '../../shared/blocks/block-view.component';
import { CopyrightApiService } from '../../core/moderation/copyright-api.service';
import { CopyrightCaseSummaryDto } from '../../core/moderation/copyright.models';
import { MoratoriumsPanelComponent } from '../../features/moderation/moratoriums-panel.component';
import { MoratoriumAppealsPanelComponent } from '../../features/moderation/moratorium-appeals-panel.component';
import { MemoryBookModerationPanelComponent } from '../../features/moderation/memory-book-moderation-panel.component';
import { ModerationMetricsPanelComponent } from '../../features/moderation/moderation-metrics-panel.component';
import { caseStatusLabel, targetActionLabel } from '../../features/copyright/copyright-ui.utils';

@Component({
  selector: 'app-moderation-page',
  imports: [
    FormsModule,
    RouterLink,
    BlockViewComponent,
    MoratoriumsPanelComponent,
    MoratoriumAppealsPanelComponent,
    MemoryBookModerationPanelComponent,
    ModerationMetricsPanelComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page-header">
      <span class="eyebrow">Редакционный контур</span>
      <h1>Очередь публикаций</h1>
      <p class="lead">
        Прочитайте последнюю поданную редакцию каждой части перед решением. Уже опубликованная
        версия остаётся доступной читателям до одобрения новой.
      </p>
    </header>

    @if (status()) {
      <p class="alert-success" role="status">{{ status() }}</p>
    }

    @if (!sessionLoaded()) {
      <p role="status">Проверяем сессию…</p>
    } @else if (!account()) {
      <section class="card stack" aria-labelledby="moderation-login-title">
        <h2 id="moderation-login-title">Требуется вход модератора</h2>
        <a class="btn btn-primary" routerLink="/login" [queryParams]="{ returnUrl: '/moderation' }">
          Войти
        </a>
      </section>
    } @else if (!canModerate() && !canReviewCopyright()) {
      <section class="card stack" aria-labelledby="moderation-denied-title">
        <h2 id="moderation-denied-title">Недостаточно прав</h2>
        <p>Недостаточно прав для раздела модерации (нужна роль Moderator, Admin или LegalReviewer). Права проверяются также на сервере.</p>
      </section>
    } @else {
      @if (canModerate()) {
        <nav class="moderation-tabs" aria-label="Разделы модерации">
          <button class="btn" type="button" [attr.aria-pressed]="activeTab() === 'submissions'" (click)="setTab('submissions')">Очередь публикаций</button>
          <button class="btn" type="button" [attr.aria-pressed]="activeTab() === 'moratoriums'" (click)="setTab('moratoriums')">Моратории</button>
          <button class="btn" type="button" [attr.aria-pressed]="activeTab() === 'appeals'" (click)="setTab('appeals')">Апелляции на моратории</button>
          <button class="btn" type="button" [attr.aria-pressed]="activeTab() === 'memory-book'" (click)="setTab('memory-book')">Книга памяти</button>
          <button class="btn" type="button" [attr.aria-pressed]="activeTab() === 'metrics'" (click)="setTab('metrics')">Метрики и репутация</button>
        </nav>
      }
      @if (canReviewCopyright()) {
        <section class="card stack copyright-queue" aria-labelledby="copyright-queue-title">
          <h2 id="copyright-queue-title">Дела об авторских правах (copyright)</h2>
          <p>Список загружается только по запросу. Действия специалиста доступны на странице конкретного дела.</p>
          <button class="btn" type="button" [disabled]="copyrightLoading()" (click)="loadCopyrightCases()">Загрузить дела</button>
          @if (copyrightError()) {<p class="alert-error" role="alert">{{ copyrightError() }}</p>}
          @if (copyrightLoading()) {<p role="status">Загружаем дела…</p>}
          <ul class="submission-list">
            @for (item of copyrightCases(); track item.id) {
              <li class="card">
                <strong>{{ item.caseNumber }}</strong>
                <p>{{ caseStatusLabel(item.caseStatus) }} · {{ targetActionLabel(item.targetAction) }}</p>
                @if (item.requiresEnhancedReview) {<span class="badge">Доп. проверка</span>}
                <a class="btn" [routerLink]="['/copyright/case', item.caseNumber]">Открыть дело</a>
              </li>
            }
          </ul>
        </section>
      }
      @if (canModerate() && activeTab() === 'submissions') {
      <div class="moderation-workspace">
        <div class="moderation-grid">
          <section class="card queue-panel" aria-labelledby="submission-queue-title">
            <div class="panel-heading">
              <h2 id="submission-queue-title">Ожидают проверки</h2>
              <span class="badge">{{ submissions().length }}</span>
            </div>
            @if (queueError()) {
              <div class="alert-error" role="alert">
                <p>{{ queueError() }}</p>
                <button class="btn" type="button" (click)="loadQueue()">Повторить</button>
              </div>
            }
            @if (queueLoading()) {
              <p role="status">Загружаем очередь…</p>
            } @else if (!queueError() && !submissions().length) {
              <p class="muted">Новых редакций на проверку нет.</p>
            }
            <ul class="submission-list">
              @for (item of submissions(); track item.work.id) {
                <li>
                  <button
                    class="submission-select"
                    type="button"
                    [class.selected]="selectedWorkId() === item.work.id"
                    [attr.aria-pressed]="selectedWorkId() === item.work.id"
                    (click)="selectSubmission(item)"
                  >
                    <strong>{{ item.work.title }}</strong>
                    <span>{{ item.authorDisplayName }}</span>
                    <small>Частей: {{ item.work.partCount }} · {{ item.work.accessModel }}</small>
                  </button>
                </li>
              }
            </ul>
          </section>

          <section class="card review-panel" aria-labelledby="review-panel-title">
            @if (detailLoading()) {
              <p role="status">Загружаем поданный текст…</p>
            }
            @if (detailError()) {
              <p class="alert-error" role="alert">{{ detailError() }}</p>
            }
            @if (detail(); as current) {
              <div class="review-heading">
                <div>
                  <span class="eyebrow">Проверка редакции</span>
                  <h2 id="review-panel-title">{{ current.work.title }}</h2>
                  @if (selectedSubmission(); as selected) {
                    <p class="muted">Автор: {{ selected.authorDisplayName }}</p>
                  }
                </div>
                <span class="badge">{{ current.parts.length }} ч.</span>
              </div>

              @if (current.work.annotation) {
                <p>{{ current.work.annotation }}</p>
              }
              <div class="submitted-parts">
                @for (item of current.parts; track item.part.id) {
                  <article class="submitted-part">
                    <h3>{{ item.part.order }}. {{ item.part.title }}</h3>
                    @if (item.version; as version) {
                      <p class="version-meta">
                        Версия {{ version.versionNumber }} ·
                        {{ version.isDraft ? 'новый черновик' : 'снимок версии' }}
                      </p>
                      <app-block-view [blocks]="version.blocks" />
                    } @else {
                      <p class="alert-notice">В этой части нет сохранённой версии.</p>
                    }
                  </article>
                }
              </div>

              <div class="decision-panel">
                <div class="field">
                  <label for="approval-note">Комментарий к одобрению (необязательно)</label>
                  <textarea
                    id="approval-note"
                    name="approvalNote"
                    [ngModel]="approvalNote()"
                    (ngModelChange)="approvalNote.set($event)"
                    [disabled]="decisionPending()"
                  ></textarea>
                </div>
                <button
                  class="btn btn-primary approve-btn"
                  type="button"
                  [disabled]="decisionPending()"
                  (click)="approve()"
                >
                  {{ decisionPending() ? 'Сохраняем решение…' : 'Одобрить публикацию' }}
                </button>
                <div class="field reject-field">
                  <label for="rejection-reason">Причина отклонения (от 5 символов)</label>
                  <textarea
                    id="rejection-reason"
                    name="rejectionReason"
                    [ngModel]="rejectionReason()"
                    (ngModelChange)="rejectionReason.set($event)"
                    [disabled]="decisionPending()"
                    required
                    minlength="5"
                    maxlength="2000"
                  ></textarea>
                </div>
                <button
                  class="btn btn-danger reject-btn"
                  type="button"
                  [disabled]="decisionPending() || !validRejectionReason()"
                  (click)="reject()"
                >
                  Отклонить редакцию
                </button>
              </div>
            } @else if (!detailLoading() && !detailError()) {
              <div class="empty-review">
                <h2 id="review-panel-title">Выберите произведение</h2>
                <p class="muted">
                  Здесь появятся все неудалённые части и их последние поданные версии.
                </p>
              </div>
            }
          </section>
        </div>
      </div>
      }
      @if (canModerate() && activeTab() === 'moratoriums') {
        <app-moratoriums-panel />
      }
      @if (canModerate() && activeTab() === 'appeals') {
        <app-moratorium-appeals-panel />
      }
      @if (canModerate() && activeTab() === 'memory-book') {
        <app-memory-book-moderation-panel />
      }
      @if (canModerate() && activeTab() === 'metrics') {
        <app-moderation-metrics-panel />
      }
    }
  `,
  styles: `
    .moderation-workspace {
      container-type: inline-size;
    }
    .moderation-tabs {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
      margin-block-end: 1.25rem;
    }
    .moderation-tabs [aria-pressed='true'] {
      background: var(--cta);
      border-color: var(--cta);
      color: var(--on-cta);
    }
    .copyright-queue {
      margin-block-end: 1.25rem;
    }
    .moderation-grid {
      display: grid;
      grid-template-columns: minmax(15rem, 0.34fr) minmax(0, 1fr);
      gap: 1.25rem;
      align-items: start;
    }
    .queue-panel,
    .review-panel {
      min-inline-size: 0;
    }
    .panel-heading,
    .review-heading {
      display: flex;
      justify-content: space-between;
      gap: 1rem;
      align-items: start;
    }
    .submission-list {
      display: grid;
      gap: 0.65rem;
      padding: 0;
      list-style: none;
    }
    .submission-select {
      display: grid;
      gap: 0.3rem;
      inline-size: 100%;
      min-block-size: var(--target-size);
      padding: 0.85rem;
      border: 1px solid var(--border);
      border-radius: var(--radius-small);
      background: var(--surface-muted);
      color: var(--text);
      text-align: start;
    }
    .submission-select.selected {
      border-color: var(--accent);
      outline: 2px solid var(--accent);
      outline-offset: 1px;
    }
    .submission-select span,
    .submission-select small,
    .version-meta {
      color: var(--muted);
    }
    .submitted-parts {
      display: grid;
      gap: 1rem;
      margin-block: 1.5rem;
    }
    .submitted-part {
      min-inline-size: 0;
      padding-block: 1rem;
      border-block-start: 1px solid var(--border);
      overflow-wrap: anywhere;
    }
    .decision-panel {
      display: grid;
      gap: 1rem;
      padding-block-start: 1.25rem;
      border-block-start: 2px solid var(--border-strong);
    }
    .decision-panel .btn {
      justify-self: start;
    }
    .reject-field {
      padding-block-start: 0.5rem;
    }
    .empty-review {
      padding-block: 2rem;
    }
    @container (max-width: 48rem) {
      .moderation-grid {
        grid-template-columns: minmax(0, 1fr);
      }
    }
  `,
})
export class ModerationPageComponent {
  private readonly api = inject(StudioApiService);
  private readonly auth = inject(AuthService);
  private readonly injector = inject(Injector);
  protected readonly account = this.auth.account;
  protected readonly sessionLoaded = this.auth.sessionLoaded;
  protected readonly canModerate = computed(() => {
    const roles = this.account()?.roles ?? [];
    return roles.includes('Moderator') || roles.includes('Admin');
  });
  protected readonly submissions = signal<SubmissionQueueItemDto[]>([]);
  protected readonly detail = signal<ModerationSubmissionDetailResponse | null>(null);
  protected readonly selectedWorkId = signal<string | null>(null);
  protected readonly selectedSubmission = computed(
    () => this.submissions().find((item) => item.work.id === this.selectedWorkId()) ?? null,
  );
  protected readonly queueLoading = signal(false);
  protected readonly detailLoading = signal(false);
  protected readonly decisionPending = signal(false);
  protected readonly queueError = signal('');
  protected readonly detailError = signal('');
  protected readonly status = signal('');
  protected readonly approvalNote = signal('');
  protected readonly rejectionReason = signal('');
  protected readonly activeTab = signal<'submissions' | 'moratoriums' | 'appeals' | 'memory-book' | 'metrics'>('submissions');
  protected readonly canReviewCopyright = computed(() => {
    const roles = this.account()?.roles ?? [];
    return roles.includes('LegalReviewer') || roles.includes('Admin');
  });
  protected readonly copyrightCases = signal<CopyrightCaseSummaryDto[]>([]);
  protected readonly copyrightLoading = signal(false);
  protected readonly copyrightError = signal('');
  readonly caseStatusLabel = caseStatusLabel;
  readonly targetActionLabel = targetActionLabel;

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Очередь публикаций',
      description: 'Проверка поданных авторских редакций перед публикацией.',
      canonicalUrl: seo.absoluteUrl('/moderation'),
      robots: 'noindex, nofollow',
    });
    if (this.sessionLoaded()) {
      this.loadQueueIfAllowed();
    } else {
      this.auth.loadSession().subscribe(() => this.loadQueueIfAllowed());
    }
  }

  protected setTab(tab: 'submissions' | 'moratoriums' | 'appeals' | 'memory-book' | 'metrics'): void {
    this.activeTab.set(tab);
  }

  protected loadCopyrightCases(): void {
    if (!this.canReviewCopyright() || this.copyrightLoading()) {
      return;
    }
    this.copyrightLoading.set(true);
    this.copyrightError.set('');
    this.injector.get(CopyrightApiService).listStaffCases({ page: 1, pageSize: 20 }).subscribe({
      next: (response) => {
        this.copyrightCases.set(response.items);
        this.copyrightLoading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.copyrightLoading.set(false);
        this.copyrightError.set(this.errorMessage(error, 'Не удалось загрузить дела об авторских правах.'));
      },
    });
  }

  protected loadQueue(): void {
    if (!this.canModerate() || this.queueLoading()) {
      return;
    }
    this.queueLoading.set(true);
    this.queueError.set('');
    this.api.getModerationSubmissions().subscribe({
      next: (submissions) => {
        this.submissions.set(submissions);
        this.queueLoading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.queueLoading.set(false);
        this.queueError.set(this.errorMessage(error, 'Не удалось загрузить очередь публикаций.'));
      },
    });
  }

  protected selectSubmission(item: SubmissionQueueItemDto): void {
    if (this.decisionPending()) {
      return;
    }
    this.selectedWorkId.set(item.work.id);
    this.detail.set(null);
    this.detailError.set('');
    this.detailLoading.set(true);
    this.approvalNote.set('');
    this.rejectionReason.set('');
    this.api.getModerationSubmission(item.work.id).subscribe({
      next: (detail) => {
        if (this.selectedWorkId() !== item.work.id) {
          return;
        }
        this.detail.set(detail);
        this.detailLoading.set(false);
      },
      error: (error: HttpErrorResponse) => {
        if (this.selectedWorkId() !== item.work.id) {
          return;
        }
        this.detailLoading.set(false);
        this.detailError.set(this.errorMessage(error, 'Не удалось загрузить поданную редакцию.'));
      },
    });
  }

  protected validRejectionReason(): boolean {
    const length = this.rejectionReason().trim().length;
    return length >= 5 && length <= 2000;
  }

  protected approve(): void {
    const workId = this.selectedWorkId();
    if (!workId || this.decisionPending()) {
      return;
    }
    this.decide(
      this.api.approveSubmission(workId, this.approvalNote().trim() || null),
      'Редакция одобрена и опубликована по правилам доступа произведения.',
    );
  }

  protected reject(): void {
    const workId = this.selectedWorkId();
    if (!workId || !this.validRejectionReason() || this.decisionPending()) {
      return;
    }
    this.decide(
      this.api.rejectSubmission(workId, this.rejectionReason().trim()),
      'Редакция отклонена. Автор увидит причину в своей студии.',
    );
  }

  private decide(request: ReturnType<StudioApiService['approveSubmission']>, message: string): void {
    const workId = this.selectedWorkId();
    if (!workId) {
      return;
    }
    this.decisionPending.set(true);
    this.detailError.set('');
    this.status.set('');
    request.subscribe({
      next: () => {
        this.submissions.update((items) => items.filter((item) => item.work.id !== workId));
        this.selectedWorkId.set(null);
        this.detail.set(null);
        this.decisionPending.set(false);
        this.status.set(message);
      },
      error: (error: HttpErrorResponse) => {
        this.decisionPending.set(false);
        this.detailError.set(this.errorMessage(error, 'Не удалось сохранить решение модерации.'));
      },
    });
  }

  private loadQueueIfAllowed(): void {
    if (this.canModerate()) {
      this.loadQueue();
    }
  }

  private errorMessage(error: HttpErrorResponse, fallback: string): string {
    return typeof error.error?.detail === 'string' ? error.error.detail : fallback;
  }
}

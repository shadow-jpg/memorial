import { DatePipe, DecimalPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { READER_LOCAL_STORE } from '../../core/reader/reader-local-store';
import { ReaderApiService } from '../../core/reader/reader-api.service';
import { ReaderSyncService } from '../../core/reader/reader-sync.service';
import {
  AuthorSubscriptionDto,
  LibraryHistoryItemDto,
  LibraryItemDto,
  LibraryShelf,
  NotificationsResponseDto,
} from '../../core/reader/reader.models';
import { LocalPositionRecord } from '../../core/reader/reader-local-store';
import { SeoService } from '../../core/seo/seo.service';
import { RecommendationShelfComponent } from '../../features/recommendations/recommendation-shelf.component';

type LibrarySection = 'shelves' | 'favorites' | 'history' | 'subscriptions';

@Component({
  selector: 'app-library-page',
  imports: [RouterLink, DatePipe, DecimalPipe, RecommendationShelfComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './library.page.html',
  styleUrl: './library.page.css',
})
export class LibraryPageComponent {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ReaderApiService);
  private readonly sync = inject(ReaderSyncService);
  private readonly store = inject(READER_LOCAL_STORE);
  private readonly seo = inject(SeoService);

  protected readonly section = signal<LibrarySection>('shelves');
  protected readonly shelf = signal<LibraryShelf | 'all'>('all');
  protected readonly items = signal<LibraryItemDto[]>([]);
  protected readonly history = signal<LibraryHistoryItemDto[]>([]);
  protected readonly subscriptions = signal<AuthorSubscriptionDto[]>([]);
  protected readonly notifications = signal<NotificationsResponseDto>({ unreadCount: 0, items: [] });
  protected readonly localPositions = signal<LocalPositionRecord[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal('');
  protected readonly status = signal('');
  private loadedAccountId: string | null = null;

  constructor() {
    this.seo.setMeta({
      title: 'Моя библиотека',
      description: 'Личные полки, избранное, история чтения, подписки и уведомления.',
      canonicalUrl: this.seo.absoluteUrl('/library'),
      robots: 'noindex, nofollow',
    });
    void this.store.getAllPositions().then((positions) => this.localPositions.set(positions));
    if (!this.auth.sessionLoaded()) {
      this.auth.loadSession().pipe(takeUntilDestroyed()).subscribe();
    }
    effect(() => {
      const account = this.auth.account();
      const loaded = this.auth.sessionLoaded();
      if (!loaded) {
        return;
      }
      if (!account) {
        this.loadedAccountId = null;
        this.loading.set(false);
        return;
      }
      if (this.loadedAccountId !== account.userId) {
        this.loadedAccountId = account.userId;
        void this.loadAccount();
      }
    });
    inject(DestroyRef).onDestroy(() => {
      this.loadedAccountId = null;
    });
  }

  async selectSection(section: LibrarySection): Promise<void> {
    this.section.set(section);
    this.error.set('');
    if (!this.auth.account()) {
      return;
    }
    if (section === 'shelves') {
      await this.loadItems();
    } else if (section === 'favorites') {
      await this.loadFavorites();
    } else if (section === 'history') {
      await this.loadHistory();
    } else {
      await this.loadSubscriptions();
    }
  }

  async selectShelf(shelf: LibraryShelf | 'all'): Promise<void> {
    this.shelf.set(shelf);
    await this.loadItems();
  }

  async changeShelf(item: LibraryItemDto, event: Event): Promise<void> {
    const shelf = (event.target as HTMLSelectElement).value as LibraryShelf;
    await this.performAction(async () => {
      const updated = await firstValueFrom(this.api.setLibraryItem(item.workId, { shelf }));
      this.replaceItem(updated);
      if (this.shelf() !== 'all' && updated.shelf !== this.shelf()) {
        this.items.update((items) => items.filter((candidate) => candidate.workId !== item.workId));
      }
      this.status.set(`«${updated.work?.title ?? 'Материал'}» перемещён на выбранную полку.`);
    });
  }

  async toggleFavorite(item: LibraryItemDto): Promise<void> {
    await this.performAction(async () => {
      const updated = await firstValueFrom(
        this.api.setLibraryItem(item.workId, { isFavorite: !item.isFavorite }),
      );
      this.replaceItem(updated);
      if (this.section() === 'favorites' && !updated.isFavorite) {
        this.items.update((items) => items.filter((candidate) => candidate.workId !== item.workId));
      }
      this.status.set(updated.isFavorite ? 'Добавлено в избранное.' : 'Убрано из избранного.');
    });
  }

  async removeItem(item: LibraryItemDto): Promise<void> {
    await this.performAction(async () => {
      await firstValueFrom(this.api.removeLibraryItem(item.workId));
      this.items.update((items) => items.filter((candidate) => candidate.workId !== item.workId));
      this.status.set('Материал убран из библиотеки.');
    });
  }

  async unsubscribe(subscription: AuthorSubscriptionDto): Promise<void> {
    await this.performAction(async () => {
      await firstValueFrom(this.api.setSubscription(subscription.authorId, false));
      this.subscriptions.update((items) =>
        items.filter((candidate) => candidate.authorId !== subscription.authorId),
      );
      this.status.set(`Подписка на автора ${subscription.authorName} отменена.`);
    });
  }

  async markAllRead(): Promise<void> {
    await this.performAction(async () => {
      await firstValueFrom(this.api.markNotificationsRead(undefined, true));
      await this.loadNotifications();
      this.status.set('Все уведомления отмечены прочитанными.');
    });
  }

  async markRead(id: string): Promise<void> {
    await this.performAction(async () => {
      await firstValueFrom(this.api.markNotificationsRead([id], false));
      await this.loadNotifications();
    });
  }

  async retry(): Promise<void> {
    this.error.set('');
    await this.selectSection(this.section());
    await this.loadNotifications();
  }

  protected safeNotificationUrl(url: string, available: boolean): string | null {
    return available && url.startsWith('/') && !url.startsWith('//') ? url : null;
  }

  private async loadAccount(): Promise<void> {
    this.status.set('');
    await Promise.all([this.loadItems(), this.loadNotifications()]);
    void this.sync.syncPendingForUser().then(() => {
      this.status.set('Локальные позиции синхронизированы с аккаунтом.');
    });
  }

  private async loadItems(): Promise<void> {
    await this.loadList(async () => {
      const shelf = this.shelf();
      this.items.set(await firstValueFrom(this.api.getLibraryItems(shelf === 'all' ? undefined : shelf)));
    });
  }

  private async loadFavorites(): Promise<void> {
    await this.loadList(async () => this.items.set(await firstValueFrom(this.api.getFavorites())));
  }

  private async loadHistory(): Promise<void> {
    await this.loadList(async () => this.history.set(await firstValueFrom(this.api.getHistory())));
  }

  private async loadSubscriptions(): Promise<void> {
    await this.loadList(async () =>
      this.subscriptions.set(await firstValueFrom(this.api.getSubscriptions())),
    );
  }

  private async loadNotifications(): Promise<void> {
    if (!this.auth.account()) {
      return;
    }
    try {
      this.notifications.set(await firstValueFrom(this.api.getNotifications()));
    } catch {
      this.error.set('Не удалось загрузить уведомления. Попробуйте ещё раз.');
    }
  }

  private async loadList(load: () => Promise<void>): Promise<void> {
    this.loading.set(true);
    this.error.set('');
    try {
      await load();
    } catch {
      this.error.set('Не удалось загрузить раздел библиотеки. Попробуйте ещё раз.');
    } finally {
      this.loading.set(false);
    }
  }

  private async performAction(action: () => Promise<void>): Promise<void> {
    this.error.set('');
    try {
      await action();
    } catch {
      this.error.set('Изменение не сохранено. Проверьте соединение и повторите.');
    }
  }

  private replaceItem(updated: LibraryItemDto): void {
    this.items.update((items) =>
      items.map((item) => (item.workId === updated.workId ? updated : item)),
    );
  }
}

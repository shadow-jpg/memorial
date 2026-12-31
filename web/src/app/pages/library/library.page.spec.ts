import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AccountDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { WorkSummaryDto } from '../../core/public-api/public-api.models';
import { InMemoryReaderStore, READER_LOCAL_STORE } from '../../core/reader/reader-local-store';
import { ReaderApiService } from '../../core/reader/reader-api.service';
import { ReaderSyncService } from '../../core/reader/reader-sync.service';
import { RecommendationApiService } from '../../core/recommendations/recommendation-api.service';
import { LibraryItemDto, NotificationDto, PositionCommandDto } from '../../core/reader/reader.models';
import { LibraryPageComponent } from './library.page';

const accountDto: AccountDto = {
  userId: 'user-1',
  email: 'reader@example.test',
  displayName: 'Reader',
  roles: [],
  emailConfirmed: true,
  twoFactorEnabled: false,
};

const work: WorkSummaryDto = {
  id: 'w1',
  slug: 'open-work',
  title: 'Видимая книга',
  type: 'book',
  authorId: 'a1',
  authorName: 'Марта Верескова',
  authorSlug: 'martha',
  annotation: '',
  isbn: null,
  publicationYear: 2026,
  isCompleted: true,
  accessModel: 'free',
  isMemorial: false,
  hasPublicText: true,
  rightsStatus: 'confirmed',
  publishedAt: '2026-12-01T00:00:00Z',
  updatedAt: '2026-12-30T00:00:00Z',
  tags: [],
  coverUrl: null,
  coverAlt: null,
  sourceUrl: null,
  partCount: 1,
};

function item(overrides: Partial<LibraryItemDto> = {}): LibraryItemDto {
  return {
    workId: 'w1',
    shelf: 'reading',
    isFavorite: false,
    addedAt: '2026-12-01T00:00:00Z',
    updatedAt: '2026-12-30T00:00:00Z',
    work,
    progress: 42,
    ...overrides,
  };
}

function notification(): NotificationDto {
  return {
    id: 'n1',
    type: 'newWork',
    title: 'Новая книга',
    body: 'Автор опубликовал открытую книгу.',
    url: '/works/open-work',
    workId: 'w1',
    createdAt: '2026-12-30T10:00:00Z',
    readAt: null,
    isWorkAvailable: true,
  };
}

function positionCommand(): PositionCommandDto {
  return {
    commandId: 'c1', workId: 'w1', workPartId: 'p1', workVersionId: 'v1', blockId: 'b1',
    characterOffset: 1, textPrefix: '', textSuffix: '', blockScrollRatio: 0,
    viewportWidth: 320, viewportHeight: 700, readerSettingsHash: 'hash', deviceId: 'd1',
    clientRevision: 1, updatedAt: '2026-12-30T10:00:00Z', overallProgress: 10,
  };
}

describe('LibraryPageComponent', () => {
  let fixture: ComponentFixture<LibraryPageComponent> | null;
  let store: InMemoryReaderStore;
  let account: ReturnType<typeof signal<AccountDto | null>>;
  let getLibraryItems: ReturnType<typeof vi.fn>;
  let setLibraryItem: ReturnType<typeof vi.fn>;
  let getNotifications: ReturnType<typeof vi.fn>;
  let getHistory: ReturnType<typeof vi.fn>;
  let notificationState: { unreadCount: number; items: NotificationDto[] };

  beforeEach(async () => {
    store = new InMemoryReaderStore();
    account = signal<AccountDto | null>(null);
    notificationState = { unreadCount: 1, items: [notification()] };
    getLibraryItems = vi.fn(() => of([
      item(),
      item({ workId: 'hidden-work', work: null, progress: null }),
    ]));
    setLibraryItem = vi.fn((workId: string, changes: Partial<LibraryItemDto>) =>
      of({ ...item({ workId, work: workId === 'w1' ? work : null }), ...changes }),
    );
    getNotifications = vi.fn(() => of({
      unreadCount: notificationState.unreadCount,
      items: notificationState.items.map((entry) => ({ ...entry })),
    }));
    getHistory = vi.fn(() => of([]));
    await TestBed.configureTestingModule({
      imports: [LibraryPageComponent],
      providers: [
        provideRouter([]),
        { provide: READER_LOCAL_STORE, useValue: store },
        {
          provide: AuthService,
          useValue: { account, sessionLoaded: signal(true), loadSession: vi.fn() },
        },
        {
          provide: ReaderApiService,
          useValue: {
            getLibraryItems,
            getFavorites: vi.fn(() => of([item({ isFavorite: true })])),
            setLibraryItem,
            removeLibraryItem: vi.fn(() => of({ removed: true })),
            getHistory,
            getSubscriptions: vi.fn(() => of([])),
            setSubscription: vi.fn(() => of({ authorId: 'a1', subscribed: false })),
            getNotifications,
            markNotificationsRead: vi.fn(() => of({ unreadCount: 0 })),
          },
        },
        { provide: ReaderSyncService, useValue: { syncPendingForUser: vi.fn(() => Promise.resolve()) } },
        {
          provide: RecommendationApiService,
          useValue: {
            getForYou: () => of({
              items: [{
                work,
                reason: 'Причина рекомендации в библиотеке',
                reasonCode: 'sharedTag',
                matchedTags: [],
              }],
              isPersonalized: true,
              coldStartReason: null,
            }),
            getForWork: () => of({ items: [], isPersonalized: false, coldStartReason: null }),
            setFeedback: vi.fn(),
            getNotInterested: () => of({ items: [] }),
          },
        },
      ],
    }).compileComponents();
  });

  afterEach(() => {
    fixture?.destroy();
    fixture = null;
  });

  async function createAndSettle(): Promise<ComponentFixture<LibraryPageComponent>> {
    fixture = TestBed.createComponent(LibraryPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));
    fixture.detectChanges();
    return fixture;
  }

  it('shows local recent reading to a guest without private library requests', async () => {
    await store.putPosition({
      workId: 'w1', workPartId: 'p1', command: positionCommand(), localSavedAt: 1,
      dirtyToServer: true, workTitle: 'Локальная книга', partTitle: 'Локальная глава',
    });
    const current = await createAndSettle();
    expect(current.nativeElement.textContent).toContain('Библиотека и синхронизация доступны после входа');
    expect(current.nativeElement.textContent).toContain('Локальная книга');
    const link = [...current.nativeElement.querySelectorAll('a')].find((candidate) => candidate.textContent === 'Продолжить');
    expect(link?.getAttribute('href')).toBe('/read/w1/part/p1');
    expect(getLibraryItems).not.toHaveBeenCalled();
    expect(getNotifications).not.toHaveBeenCalled();
  });

  it('renders a hidden work neutrally while retaining its remove action', async () => {
    account.set(accountDto);
    const current = await createAndSettle();
    expect(current.nativeElement.textContent).toContain('Этот материал сейчас скрыт или удалён');
    expect(current.nativeElement.textContent).toContain('Видимая книга');
    expect(current.nativeElement.querySelectorAll('.library-item a[href^="/works/"]')).toHaveLength(1);
    const hiddenCard = [...current.nativeElement.querySelectorAll('.library-item')].find((candidate) => candidate.textContent?.includes('скрыт или удалён'))!;
    expect(hiddenCard.querySelector('a')).toBeNull();
    expect(hiddenCard.querySelector('button')?.textContent).toContain('Убрать из библиотеки');
  });

  it('changes a shelf through the API with the selected value', async () => {
    account.set(accountDto);
    const current = await createAndSettle();
    const select = current.nativeElement.querySelector('.library-shelf-select select') as HTMLSelectElement;
    select.value = 'later';
    select.dispatchEvent(new Event('change', { bubbles: true }));
    await current.whenStable();
    expect(setLibraryItem).toHaveBeenCalledWith('w1', { shelf: 'later' });
  });

  it('toggles favorite with aria-pressed state and updates the item', async () => {
    account.set(accountDto);
    const current = await createAndSettle();
    const button = [...current.nativeElement.querySelectorAll('button')].find((candidate) => candidate.textContent === 'В избранное') as HTMLButtonElement;
    expect(button.getAttribute('aria-pressed')).toBe('false');
    button.click();
    await current.whenStable();
    current.detectChanges();
    expect(setLibraryItem).toHaveBeenCalledWith('w1', { isFavorite: true });
    expect(current.nativeElement.textContent).toContain('Добавлено в избранное.');
  });

  it('marks all notifications read and refreshes the visible unread counter', async () => {
    account.set(accountDto);
    const api = TestBed.inject(ReaderApiService);
    vi.mocked(api.markNotificationsRead).mockImplementation(() => {
      notificationState = {
        unreadCount: 0,
        items: notificationState.items.map((entry) => ({ ...entry, readAt: '2026-12-31T12:00:00Z' })),
      };
      return of({ unreadCount: 0 });
    });
    const current = await createAndSettle();
    expect(current.nativeElement.textContent).toContain('Уведомления (непрочитано: 1)');
    const button = [...current.nativeElement.querySelectorAll('button')].find((candidate) => candidate.textContent === 'Отметить все прочитанными') as HTMLButtonElement;
    button.click();
    await current.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));
    current.detectChanges();
    expect(api.markNotificationsRead).toHaveBeenCalledWith(undefined, true);
    expect(current.nativeElement.textContent).toContain('Уведомления (непрочитано: 0)');
  });

  it('does not reveal a hidden part title in reading history', async () => {
    getHistory.mockReturnValue(of([{
      workId: 'hidden-work', workPartId: 'hidden-part', lastReadAt: '2026-12-30T10:00:00Z',
      work: null, partTitle: 'Секретное название главы',
    }]));
    account.set(accountDto);
    const current = await createAndSettle();
    const historyButton = [...current.nativeElement.querySelectorAll('button')].find((candidate) => candidate.textContent === 'История') as HTMLButtonElement;
    historyButton.click();
    await current.whenStable();
    current.detectChanges();
    expect(current.nativeElement.textContent).toContain('Этот материал сейчас скрыт или удалён');
    expect(current.nativeElement.textContent).not.toContain('Секретное название главы');
  });

  it('shows explained recommendations inside the existing shelves section', async () => {
    account.set(accountDto);
    const current = await createAndSettle();
    expect(current.nativeElement.querySelector('app-recommendation-shelf')).not.toBeNull();
    expect(current.nativeElement.textContent).toContain('Причина рекомендации в библиотеке');
    expect(current.nativeElement.querySelectorAll('.library-sections > button')).toHaveLength(4);
  });
});

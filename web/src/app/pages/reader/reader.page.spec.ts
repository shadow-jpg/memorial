import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { ActivatedRoute, ParamMap, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { AccountDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { PublicBlockDto } from '../../core/public-api/public-api.models';
import { InMemoryReaderStore, READER_LOCAL_STORE } from '../../core/reader/reader-local-store';
import { ReaderApiService } from '../../core/reader/reader-api.service';
import { PositionCommandDto, ReaderPartContentDto, ReaderWorkDto } from '../../core/reader/reader.models';
import { ReaderPageComponent } from './reader.page';

function block(blockId: string, text: string): PublicBlockDto {
  return {
    blockId,
    type: 'text',
    text,
    level: null,
    mediaAssetId: null,
    imageUrl: null,
    alt: null,
    caption: null,
    source: null,
    rights: null,
    width: null,
    height: null,
  };
}

const work: ReaderWorkDto = {
  workId: 'w1',
  workSlug: 'open-work',
  title: 'Открытая книга',
  authorId: 'author-1',
  authorName: 'Марта Верескова',
  accessModel: 'free',
  isMemorial: false,
  isAuthenticated: false,
  canReadFullText: true,
  parts: [
    { id: 'p1', slug: 'one', title: 'Первая часть', order: 1, hasPublicText: true, accessible: true },
    { id: 'p2', slug: 'two', title: 'Вторая часть', order: 2, hasPublicText: true, accessible: true },
  ],
  defaultPartId: 'p1',
};

function content(overrides: Partial<ReaderPartContentDto> = {}): ReaderPartContentDto {
  return {
    workId: 'w1',
    workSlug: 'open-work',
    workTitle: 'Открытая книга',
    authorName: 'Марта Верескова',
    workPartId: 'p1',
    partSlug: 'one',
    partTitle: 'Первая часть',
    order: 1,
    workVersionId: 'v1',
    accessModel: 'free',
    isPreview: false,
    restrictCopying: false,
    deliveryToken: null,
    blocks: [block('b1', 'Первая строка текста.'), block('b2', 'Вторая строка текста.'), block('b3', 'Третья строка текста.')],
    isPaidFullContent: false,
    ...overrides,
  };
}

const accountDto: AccountDto = {
  userId: 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
  email: 'private-reader@example.test',
  displayName: 'Reader',
  roles: [],
  emailConfirmed: true,
  twoFactorEnabled: false,
};

function command(overrides: Partial<PositionCommandDto> = {}): PositionCommandDto {
  return {
    commandId: 'command-1',
    workId: 'w1',
    workPartId: 'p1',
    workVersionId: 'v1',
    blockId: 'b2',
    characterOffset: 5,
    textPrefix: 'торая',
    textSuffix: ' строка',
    blockScrollRatio: 0,
    viewportWidth: 1280,
    viewportHeight: 800,
    readerSettingsHash: 'hash',
    deviceId: 'device',
    clientRevision: 1,
    updatedAt: '2026-12-31T10:00:00.000Z',
    overallProgress: 20,
    ...overrides,
  };
}

describe('ReaderPageComponent', () => {
  let fixture: ComponentFixture<ReaderPageComponent> | null;
  let store: InMemoryReaderStore;
  let account: ReturnType<typeof signal<AccountDto | null>>;
  let params: BehaviorSubject<ParamMap>;
  let getPartContent: ReturnType<typeof vi.fn>;
  let scrollTo: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    store = new InMemoryReaderStore();
    account = signal<AccountDto | null>(null);
    params = new BehaviorSubject(convertToParamMap({ workId: 'w1', partId: 'p1' }));
    getPartContent = vi.fn(() => of(content()));
    await TestBed.configureTestingModule({
      imports: [ReaderPageComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: params.asObservable() } },
        { provide: READER_LOCAL_STORE, useValue: store },
        {
          provide: AuthService,
          useValue: { account, sessionLoaded: signal(true), loadSession: vi.fn() },
        },
        {
          provide: ReaderApiService,
          useValue: {
            getReaderWork: vi.fn(() => of(work)),
            getPartContent,
            getPositions: vi.fn(() => of([])),
          },
        },
      ],
    }).compileComponents();
    scrollTo = vi.fn();
    Object.defineProperty(window, 'scrollTo', { value: scrollTo, configurable: true });
    Object.defineProperty(document, 'fonts', {
      value: { ready: Promise.resolve() },
      configurable: true,
    });
    Object.defineProperty(Range.prototype, 'getBoundingClientRect', {
      value: vi.fn(() => ({ top: 0, bottom: 0, left: 0, right: 0, width: 0, height: 0, x: 0, y: 0, toJSON: () => ({}) })),
      configurable: true,
    });
  });

  afterEach(() => {
    fixture?.destroy();
    fixture = null;
    vi.restoreAllMocks();
  });

  async function createAndSettle(): Promise<ComponentFixture<ReaderPageComponent>> {
    fixture = TestBed.createComponent(ReaderPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 360));
    fixture.detectChanges();
    return fixture;
  }

  it('renders free text with block anchors and leaves copy/contextmenu untouched', async () => {
    const current = await createAndSettle();
    const element: HTMLElement = current.nativeElement;
    expect(element.querySelectorAll('[data-block-id]')).toHaveLength(3);
    expect(element.querySelector('[data-block-id="b2"]')?.textContent).toContain('Вторая строка');
    expect(element.querySelector('[data-delivery-token]')).toBeNull();
    expect(element.querySelectorAll('.reader-protect-overlay')).toHaveLength(0);
    expect(element.querySelector('.reader-copy-limited')).toBeNull();
    const surface = element.querySelector('.reader-protection-surface')!;
    const copy = new Event('copy', { bubbles: true, cancelable: true });
    const menu = new Event('contextmenu', { bubbles: true, cancelable: true });
    surface.dispatchEvent(copy);
    surface.dispatchEvent(menu);
    expect(copy.defaultPrevented).toBe(false);
    expect(menu.defaultPrevented).toBe(false);
  });

  it('renders exactly one opaque delivery token and one accessible paid overlay without PII', async () => {
    account.set(accountDto);
    const token = 'a'.repeat(64);
    getPartContent.mockReturnValue(of(content({
      accessModel: 'paid',
      isPaidFullContent: true,
      restrictCopying: true,
      deliveryToken: token,
    })));
    const current = await createAndSettle();
    const element: HTMLElement = current.nativeElement;
    const tokens = element.querySelectorAll('[data-delivery-token]');
    expect(tokens).toHaveLength(1);
    expect(tokens[0].getAttribute('data-delivery-token')).toBe(token);
    expect(tokens[0].hasAttribute('hidden')).toBe(true);
    expect(element.innerHTML).not.toContain(accountDto.userId);
    expect(element.innerHTML).not.toContain(accountDto.email!);
    const overlays = element.querySelectorAll('.reader-protect-overlay');
    expect(overlays).toHaveLength(1);
    expect(overlays[0].getAttribute('aria-hidden')).toBe('true');
    expect(overlays[0].hasAttribute('tabindex')).toBe(false);
  });

  it('keeps the paid delivery token without an overlay when copying is allowed', async () => {
    getPartContent.mockReturnValue(of(content({
      accessModel: 'paid',
      isPaidFullContent: true,
      restrictCopying: false,
      deliveryToken: 'b'.repeat(64),
    })));
    const current = await createAndSettle();
    expect(current.nativeElement.querySelectorAll('[data-delivery-token]')).toHaveLength(1);
    expect(current.nativeElement.querySelectorAll('.reader-protect-overlay')).toHaveLength(0);
    expect(current.nativeElement.querySelector('.reader-copy-limited')).toBeNull();
  });

  it('does not add paid protection to a free preview', async () => {
    getPartContent.mockReturnValue(of(content({ accessModel: 'paid', isPreview: true })));
    const current = await createAndSettle();
    expect(current.nativeElement.querySelector('[data-delivery-token]')).toBeNull();
    expect(current.nativeElement.querySelectorAll('.reader-protect-overlay')).toHaveLength(0);
  });

  it('shows a paid access message on 403 without putting text blocks in DOM', async () => {
    getPartContent.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 403,
      error: { code: 'paid_access_required' },
    })));
    const current = await createAndSettle();
    expect(current.nativeElement.querySelectorAll('[data-block-id]')).toHaveLength(0);
    expect(current.nativeElement.textContent).toContain('доступна при полном доступе');
  });

  it('shows an unavailable-part message on 404', async () => {
    getPartContent.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
    const current = await createAndSettle();
    expect(current.nativeElement.querySelectorAll('[data-block-id]')).toHaveLength(0);
    expect(current.nativeElement.textContent).toContain('скрыта, удалена или временно недоступна');
  });

  it('restores the stored block and never overwrites it during intermediate layout', async () => {
    await store.putPosition({
      workId: 'w1',
      workPartId: 'p1',
      command: command(),
      localSavedAt: 100,
      dirtyToServer: true,
    });
    await createAndSettle();
    expect(scrollTo).toHaveBeenCalled();
    const stored = await store.getPartPosition('w1', 'p1');
    expect(stored?.command.blockId).toBe('b2');
    expect(stored?.command.characterOffset).toBe(5);
  });

  it('uses context after a new edition and announces approximate restoration politely', async () => {
    getPartContent.mockReturnValue(of(content({
      workVersionId: 'new-version',
      blocks: [block('new-1', 'Новое начало.'), block('new-2', 'Перед target line после.')],
    })));
    await store.putPosition({
      workId: 'w1',
      workPartId: 'p1',
      command: command({
        workVersionId: 'old-version',
        blockId: 'missing-block',
        textPrefix: 'target ',
        textSuffix: 'line',
      }),
      localSavedAt: 100,
      dirtyToServer: true,
    });
    const current = await createAndSettle();
    expect(current.nativeElement.querySelector('[role="status"]')?.textContent).toContain('обновился');
    expect(scrollTo).toHaveBeenCalled();
  });

  it('copies a quote with author and source through the clipboard API', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    const current = await createAndSettle();
    const buttons = [...current.nativeElement.querySelectorAll('button')] as HTMLButtonElement[];
    buttons.find((button) => button.textContent?.includes('Скопировать цитату'))!.click();
    await current.whenStable();
    current.detectChanges();
    expect(writeText).toHaveBeenCalledOnce();
    expect(writeText.mock.calls[0][0]).toContain('Марта Верескова');
    expect(writeText.mock.calls[0][0]).toContain('http');
    expect(current.nativeElement.querySelector('[role="status"]')?.textContent).toContain('скопирована');
  });

  it('persists the old part before loading a newly routed part', async () => {
    getPartContent.mockImplementation((_workId: string, partId: string) =>
      of(partId === 'p1' ? content() : content({ workPartId: 'p2', partSlug: 'two', partTitle: 'Вторая часть' })),
    );
    const current = await createAndSettle();
    const firstBlock = current.nativeElement.querySelector('[data-block-id="b1"]') as HTMLElement;
    const rect = { top: 100, bottom: 400, height: 300, width: 600, left: 0, right: 600, x: 0, y: 100, toJSON: () => ({}) };
    vi.spyOn(firstBlock, 'getBoundingClientRect').mockReturnValue(rect);
    Object.defineProperty(Range.prototype, 'getBoundingClientRect', {
      value: vi.fn(() => ({ ...rect, bottom: 120, height: 20 })),
      configurable: true,
    });
    params.next(convertToParamMap({ workId: 'w1', partId: 'p2' }));
    await new Promise((resolve) => setTimeout(resolve, 20));
    const oldPosition = await store.getPartPosition('w1', 'p1');
    expect(oldPosition?.command.blockId).toBe('b1');
    await new Promise((resolve) => setTimeout(resolve, 360));
  });
});

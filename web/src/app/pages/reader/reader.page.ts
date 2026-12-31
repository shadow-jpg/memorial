import { isPlatformBrowser } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  DestroyRef,
  DOCUMENT,
  ElementRef,
  PLATFORM_ID,
  ViewChild,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { PublicBlockDto } from '../../core/public-api/public-api.models';
import { ReaderActivityTracker } from '../../core/reader/reader-activity';
import { ReaderApiService } from '../../core/reader/reader-api.service';
import { ReaderSyncService } from '../../core/reader/reader-sync.service';
import {
  NewPositionCommand,
  PositionDto,
  ReaderPartContentDto,
  ReaderPartDto,
  ReaderWorkDto,
  ReadingAnchorFields,
} from '../../core/reader/reader.models';
import {
  DEFAULT_READER_SETTINGS,
  ReaderDisplaySettings,
  computeCharacterOffsetInElement,
  createRangeAtCharacterOffset,
  findAnchorBlockIndex,
  hashReaderSettings,
  pickFirstVisibleBlock,
} from '../../core/reader/reading-locator';
import { SeoService } from '../../core/seo/seo.service';

type StoredAnchor = ReadingAnchorFields & {
  workId: string;
  workPartId: string;
  updatedAt: string;
  clientRevision: number;
};

const SETTINGS_KEY = 'memorial-reader-settings';

@Component({
  selector: 'app-reader-page',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reader.page.html',
  styleUrls: ['./reader.page.css', './reader-content.css'],
})
export class ReaderPageComponent {
  private readonly api = inject(ReaderApiService);
  protected readonly auth = inject(AuthService);
  private readonly sync = inject(ReaderSyncService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoService);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly document = inject(DOCUMENT);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly isBrowser = isPlatformBrowser(this.platformId);

  @ViewChild('contentContainer') private contentContainer?: ElementRef<HTMLElement>;
  @ViewChild('topBar') private topBar?: ElementRef<HTMLElement>;

  protected readonly work = signal<ReaderWorkDto | null>(null);
  protected readonly content = signal<ReaderPartContentDto | null>(null);
  protected readonly selectedPart = signal<ReaderPartDto | null>(null);
  protected readonly loadingWork = signal(true);
  protected readonly loadingPart = signal(false);
  protected readonly workError = signal<'not-found' | 'unavailable' | null>(null);
  protected readonly partError = signal<'paid' | 'not-found' | 'unavailable' | null>(null);
  protected readonly settingsOpen = signal(false);
  protected readonly settings = signal<ReaderDisplaySettings>(loadReaderSettings());
  protected readonly statusMessage = signal('');
  protected readonly manualQuote = signal<string | null>(null);
  protected readonly imageErrors = signal<ReadonlySet<string>>(new Set());
  protected readonly copyLimited = computed(() => {
    const content = this.content();
    return (
      content?.accessModel === 'paid' &&
      content.restrictCopying === true &&
      content.isPaidFullContent === true &&
      !content.isPreview
    );
  });
  protected readonly readerClasses = computed(() => {
    const settings = this.settings();
    return [
      `reader-font-${settings.font}`,
      `reader-size-${settings.fontSize}`,
      `reader-leading-${String(settings.lineHeight).replace('.', '-')}`,
      `reader-margins-${settings.margins}`,
      `reader-column-${settings.column}`,
      `reader-theme-${settings.theme}`,
    ].join(' ');
  });
  protected readonly previousPart = computed(() => this.adjacentPart(-1));
  protected readonly nextPart = computed(() => this.adjacentPart(1));

  private serverPositions: PositionDto[] = [];
  private sessionPromise: Promise<unknown> | null = null;
  private routeOperation = 0;
  private restoreOperation = 0;
  private hasRestoredInitialPosition = false;
  private isRestoring = false;
  private suppressSaveUntil = 0;
  private saveTimer: ReturnType<typeof setTimeout> | null = null;
  private resizeTimer: ReturnType<typeof setTimeout> | null = null;
  private lastAnchor: NewPositionCommand | null = null;
  private lastViewport = { width: 0, height: 0 };
  private activity: ReaderActivityTracker | null = null;
  private destroyed = false;

  private readonly onScroll = () => {
    const content = this.content();
    if (!this.isRestoring && content) {
      this.activity?.noteInteraction(content.workId, content.workPartId);
    }
    if (
      !this.hasRestoredInitialPosition ||
      this.isRestoring ||
      this.now() < this.suppressSaveUntil
    ) {
      return;
    }
    if (this.saveTimer) {
      clearTimeout(this.saveTimer);
    }
    this.saveTimer = setTimeout(() => this.captureAndPersistCurrentPosition(), 500);
  };

  private readonly onInteraction = () => {
    const content = this.content();
    if (content && !this.isRestoring) {
      this.activity?.noteInteraction(content.workId, content.workPartId);
    }
  };

  private readonly onVisibilityChange = () => {
    if (this.document.visibilityState === 'hidden') {
      this.persistPositionNow();
      this.activity?.closeCurrent(Date.now(), true);
    }
  };

  private readonly onPageHide = () => {
    this.persistPositionNow();
    this.activity?.pagehide();
  };

  private readonly onResize = () => {
    const window = this.document.defaultView;
    if (!window || !this.hasRestoredInitialPosition) {
      return;
    }
    const width = window.innerWidth;
    const height = window.innerHeight;
    if (width === this.lastViewport.width && height === this.lastViewport.height) {
      return;
    }
    this.lastViewport = { width, height };
    const anchor = this.lastAnchor ?? this.captureAnchor();
    if (!anchor) {
      return;
    }
    if (this.resizeTimer) {
      clearTimeout(this.resizeTimer);
    }
    this.resizeTimer = setTimeout(() => void this.restoreAnchor(anchor, false), 250);
  };

  constructor() {
    this.seo.setMeta({
      title: 'Читалка',
      description: 'Интерактивная читалка произведения.',
      canonicalUrl: this.seo.absoluteUrl(this.router.url),
      robots: 'noindex, nofollow',
      ogType: 'article',
    });
    if (this.isBrowser) {
      this.activity = new ReaderActivityTracker(this.document, this.sync);
      const window = this.document.defaultView!;
      this.lastViewport = { width: window.innerWidth, height: window.innerHeight };
      window.addEventListener('scroll', this.onScroll, { passive: true });
      window.addEventListener('keydown', this.onInteraction, { passive: true });
      window.addEventListener('pointerdown', this.onInteraction, { passive: true });
      window.addEventListener('touchstart', this.onInteraction, { passive: true });
      window.addEventListener('pagehide', this.onPageHide);
      window.addEventListener('resize', this.onResize, { passive: true });
      window.addEventListener('orientationchange', this.onResize, { passive: true });
      this.document.addEventListener('visibilitychange', this.onVisibilityChange);
    }
    this.route.paramMap
      .pipe(takeUntilDestroyed())
      .subscribe((params) => void this.handleParameters(params));
    inject(DestroyRef).onDestroy(() => this.destroy());
  }

  async loadPart(partId: string): Promise<void> {
    const work = this.work();
    if (work) {
      await this.router.navigate(['/read', work.workId, 'part', partId]);
    }
  }

  captureAndPersistCurrentPosition(): void {
    if (!this.hasRestoredInitialPosition || this.isRestoring) {
      return;
    }
    const anchor = this.captureAnchor();
    if (!anchor) {
      return;
    }
    this.lastAnchor = anchor;
    const work = this.work();
    const content = this.content();
    void this.sync.saveLocalPosition(anchor, {
      workTitle: work?.title ?? content?.workTitle,
      partTitle: this.selectedPart()?.title ?? content?.partTitle,
    });
  }

  persistPositionNow(): void {
    if (this.saveTimer) {
      clearTimeout(this.saveTimer);
      this.saveTimer = null;
    }
    this.captureAndPersistCurrentPosition();
  }

  protected toggleSettings(): void {
    this.settingsOpen.update((open) => !open);
  }

  protected adjustFontSize(direction: -1 | 1): void {
    const next = {
      ...this.settings(),
      fontSize: Math.max(0, Math.min(4, this.settings().fontSize + direction)),
    };
    this.applySettingsWithAnchorKeep(next);
  }

  protected updateFont(event: Event): void {
    this.applySettingsWithAnchorKeep({
      ...this.settings(),
      font: selectValue(event) === 'sans' ? 'sans' : 'serif',
    });
  }

  protected updateLineHeight(event: Event): void {
    const value = Number(selectValue(event));
    this.applySettingsWithAnchorKeep({
      ...this.settings(),
      lineHeight: value === 1.5 || value === 2 ? value : 1.7,
    });
  }

  protected updateMargins(event: Event): void {
    const value = selectValue(event);
    this.applySettingsWithAnchorKeep({
      ...this.settings(),
      margins: value === 'narrow' || value === 'wide' ? value : 'medium',
    });
  }

  protected updateColumn(event: Event): void {
    const value = selectValue(event);
    this.applySettingsWithAnchorKeep({
      ...this.settings(),
      column: value === 'narrow' || value === 'wide' ? value : 'medium',
    });
  }

  protected updateTheme(event: Event): void {
    const value = selectValue(event);
    this.applySettingsWithAnchorKeep({
      ...this.settings(),
      theme: value === 'paper' || value === 'dark' ? value : 'app',
    });
  }

  applySettingsWithAnchorKeep(next: ReaderDisplaySettings): void {
    const anchor = this.hasRestoredInitialPosition ? this.captureAnchor() : this.lastAnchor;
    this.settings.set(next);
    saveReaderSettings(next);
    this.cdr.detectChanges();
    if (anchor && this.isBrowser) {
      void this.restoreAnchor(anchor, false);
    }
  }

  protected onRestrictedEvent(event: Event): void {
    if (this.copyLimited()) {
      event.preventDefault();
    }
  }

  protected safeImageUrl(block: PublicBlockDto): string | null {
    const url = block.imageUrl;
    return url && (url.startsWith('https://') || url.startsWith('/')) ? url : null;
  }

  protected markImageError(blockId: string): void {
    this.imageErrors.update((errors) => new Set(errors).add(blockId));
  }

  protected async copyQuote(): Promise<void> {
    const quote = this.buildQuote();
    if (!quote) {
      return;
    }
    let copied = false;
    try {
      const clipboard = this.document.defaultView?.navigator.clipboard;
      if (!clipboard) {
        throw new Error('Clipboard unavailable');
      }
      await clipboard.writeText(quote);
      copied = true;
    } catch {
      copied = this.copyWithTextarea(quote);
    }
    this.manualQuote.set(copied ? null : quote);
    this.statusMessage.set(
      copied
        ? 'Цитата с указанием источника скопирована.'
        : 'Автоматическое копирование недоступно. Выделите цитату в поле и скопируйте вручную.',
    );
  }

  protected selectQuote(field: HTMLTextAreaElement): void {
    field.focus();
    field.select();
  }

  private async handleParameters(params: ParamMap): Promise<void> {
    const workId = params.get('workId') ?? '';
    const requestedPartId = params.get('partId');
    if (!workId) {
      this.workError.set('not-found');
      this.loadingWork.set(false);
      return;
    }
    const operation = ++this.routeOperation;
    this.persistPositionNow();
    this.restoreOperation += 1;
    this.hasRestoredInitialPosition = false;
    this.isRestoring = false;
    this.statusMessage.set('');
    this.manualQuote.set(null);
    this.partError.set(null);

    if (this.work()?.workId !== workId) {
      this.work.set(null);
      this.content.set(null);
      this.selectedPart.set(null);
      this.loadingWork.set(true);
      this.workError.set(null);
      this.serverPositions = [];
      try {
        await this.ensureSession();
        const work = await firstValueFrom(this.api.getReaderWork(workId));
        if (operation !== this.routeOperation) {
          return;
        }
        this.work.set(work);
        this.loadingWork.set(false);
        this.seo.setMeta({
          title: `${work.title} — читалка`,
          description: `Чтение произведения «${work.title}» автора ${work.authorName}.`,
          canonicalUrl: this.seo.absoluteUrl(`/works/${work.workSlug}`),
          robots: 'noindex, nofollow',
          ogType: 'article',
        });
        if (this.auth.account()) {
          try {
            this.serverPositions = await firstValueFrom(this.api.getPositions());
          } catch {
            this.serverPositions = [];
          }
        }
      } catch (error) {
        if (operation === this.routeOperation) {
          this.loadingWork.set(false);
          this.workError.set(
            error instanceof HttpErrorResponse && error.status === 404
              ? 'not-found'
              : 'unavailable',
          );
        }
        return;
      }
    }

    const work = this.work();
    if (!work || work.accessModel === 'metadataOnly' || operation !== this.routeOperation) {
      return;
    }
    let part = requestedPartId
      ? work.parts.find((candidate) => candidate.id === requestedPartId || candidate.slug === requestedPartId)
      : undefined;
    if (!requestedPartId) {
      const serverPosition = this.serverPositions
        .filter((position) => position.workId === workId)
        .sort((a, b) => Date.parse(b.updatedAt) - Date.parse(a.updatedAt))[0];
      const serverPart = serverPosition
        ? work.parts.find((candidate) => candidate.id === serverPosition.workPartId && candidate.accessible)
        : undefined;
      const local = await this.sync.getLastPosition(workId);
      const localPart = local
        ? work.parts.find((candidate) => candidate.id === local.workPartId && candidate.accessible)
        : undefined;
      part = serverPart ?? localPart ?? work.parts.find((candidate) => candidate.id === work.defaultPartId);
      if (part && operation === this.routeOperation) {
        await this.router.navigate(['/read', workId, 'part', part.id], { replaceUrl: true });
      } else if (operation === this.routeOperation) {
        this.partError.set(work.accessModel === 'paid' ? 'paid' : 'not-found');
      }
      return;
    }
    if (!part) {
      this.content.set(null);
      this.selectedPart.set(null);
      this.partError.set('not-found');
      return;
    }

    this.selectedPart.set(part);
    this.content.set(null);
    this.lastAnchor = null;
    if (!part.accessible) {
      this.partError.set('paid');
      return;
    }
    this.loadingPart.set(true);
    try {
      const [local, content] = await Promise.all([
        this.sync.getPositionForPart(workId, part.id),
        firstValueFrom(this.api.getPartContent(workId, part.id)),
      ]);
      if (operation !== this.routeOperation) {
        return;
      }
      this.content.set(content);
      this.loadingPart.set(false);
      this.imageErrors.set(new Set());
      const server = this.serverPositions.find(
        (position) => position.workId === workId && position.workPartId === part.id,
      );
      const anchor = this.selectNewestAnchor(local?.command ?? null, server ?? null);
      this.cdr.detectChanges();
      await this.restoreAnchor(anchor, true);
    } catch (error) {
      if (operation === this.routeOperation) {
        this.loadingPart.set(false);
        this.content.set(null);
        this.partError.set(this.partErrorKind(error));
      }
    }
  }

  private selectNewestAnchor(
    local: (StoredAnchor & { commandId?: string }) | null,
    server: PositionDto | null,
  ): StoredAnchor | null {
    if (!local) {
      return server;
    }
    if (!server) {
      return local;
    }
    return Date.parse(local.updatedAt) >= Date.parse(server.updatedAt) ? local : server;
  }

  private async restoreAnchor(anchor: StoredAnchor | NewPositionCommand | null, showNotice: boolean): Promise<void> {
    if (!this.isBrowser) {
      this.hasRestoredInitialPosition = true;
      return;
    }
    const operation = ++this.restoreOperation;
    this.isRestoring = true;
    this.hasRestoredInitialPosition = false;
    this.suppressSaveUntil = this.now() + 5000;
    await this.waitForStableLayout();
    const content = this.content();
    const container = this.contentContainer?.nativeElement;
    const window = this.document.defaultView;
    if (operation !== this.restoreOperation || !content || !container || !window || this.destroyed) {
      return;
    }

    let match = anchor
      ? findAnchorBlockIndex(content.blocks, anchor, content.workVersionId, anchor.workVersionId)
      : null;
    if (match) {
      const element = this.findBlockElement(container, match.blockId);
      const range = element ? createRangeAtCharacterOffset(element, match.characterOffset) : null;
      if (range && typeof range.getBoundingClientRect === 'function') {
        const rect = range.getBoundingClientRect();
        window.scrollTo({
          top: Math.max(0, window.scrollY + rect.top - this.anchorLineTop()),
          behavior: 'auto',
        });
      }
      this.lastAnchor = anchor
        ? {
            ...this.commandFieldsFromAnchor(anchor, content),
            blockId: match.blockId,
            characterOffset: match.characterOffset,
          }
        : null;
    } else {
      window.scrollTo({ top: 0, behavior: 'auto' });
    }

    if (showNotice && (match?.reason === 'context-fallback' || match?.reason === 'adjusted-offset')) {
      this.statusMessage.set(
        'Текст произведения обновился — место восстановлено по соседнему фрагменту приблизительно.',
      );
    } else if (showNotice && match?.reason === 'fallback-start') {
      this.statusMessage.set(
        'Текст произведения изменился, сохранённое место не найдено. Показано начало части.',
      );
    }

    await delay(300);
    if (operation !== this.restoreOperation || this.destroyed) {
      return;
    }
    if (match && anchor) {
      const element = this.findBlockElement(container, match.blockId);
      const range = element ? createRangeAtCharacterOffset(element, match.characterOffset) : null;
      if (range && typeof range.getBoundingClientRect === 'function') {
        const delta = range.getBoundingClientRect().top - this.anchorLineTop();
        if (Math.abs(delta) > 1 && Math.abs(delta) < 120) {
          window.scrollTo({ top: Math.max(0, window.scrollY + delta), behavior: 'auto' });
        }
      }
    }
    match = null;
    this.isRestoring = false;
    this.hasRestoredInitialPosition = true;
    this.suppressSaveUntil = this.now() + 300;
  }

  private async waitForStableLayout(): Promise<void> {
    await delay(0);
    const window = this.document.defaultView;
    if (!window) {
      return;
    }
    const images = [...(this.contentContainer?.nativeElement.querySelectorAll('img') ?? [])];
    const waits: Promise<unknown>[] = images.map(
      (image) =>
        image.complete
          ? Promise.resolve()
          : new Promise<void>((resolve) => {
              image.addEventListener('load', () => resolve(), { once: true });
              image.addEventListener('error', () => resolve(), { once: true });
            }),
    );
    const fonts = this.document.fonts;
    if (fonts) {
      waits.push(fonts.ready.catch(() => undefined));
    }
    if (waits.length > 0) {
      await Promise.race([Promise.all(waits), delay(1500)]);
    }
  }

  private captureAnchor(): NewPositionCommand | null {
    const content = this.content();
    const container = this.contentContainer?.nativeElement;
    const window = this.document.defaultView;
    if (!content || !container || !window) {
      return null;
    }
    const candidates = [...container.querySelectorAll<HTMLElement>('[data-block-id]')]
      .filter((element) => {
        const blockId = element.dataset['blockId'];
        return content.blocks.some(
          (block) =>
            block.blockId === blockId &&
            ['text', 'heading', 'quote', 'footnote'].includes(block.type),
        );
      })
      .map((element) => {
        const rect = element.getBoundingClientRect();
        return {
          blockId: element.dataset['blockId'] ?? '',
          top: rect.top,
          bottom: rect.bottom,
          textLength: (element.textContent ?? '').trim().length,
          element,
          height: rect.height,
        };
      });
    const anchorTop = this.anchorLineTop();
    const visible = pickFirstVisibleBlock(candidates, anchorTop);
    const selected = candidates.find((candidate) => candidate.blockId === visible?.blockId);
    if (!selected) {
      return null;
    }
    const blockIndex = content.blocks.findIndex((block) => block.blockId === selected.blockId);
    const block = content.blocks[blockIndex];
    if (!block) {
      return null;
    }
    const characterOffset = computeCharacterOffsetInElement(selected.element, anchorTop);
    const text = block.text ?? '';
    const textBlocks = content.blocks.filter((candidate) =>
      ['text', 'heading', 'quote', 'footnote'].includes(candidate.type),
    );
    const textBlockIndex = textBlocks.findIndex((candidate) => candidate.blockId === block.blockId);
    const accessibleParts = this.work()?.parts.filter((part) => part.accessible) ?? [];
    const partIndex = accessibleParts.findIndex((part) => part.id === content.workPartId);
    const blockRatio = selected.height > window.innerHeight
      ? clamp((anchorTop - selected.top) / selected.height, 0, 1)
      : 0;
    const partRatio = (textBlockIndex + blockRatio) / Math.max(1, textBlocks.length);
    return {
      workId: content.workId,
      workPartId: content.workPartId,
      workVersionId: content.workVersionId,
      blockId: block.blockId,
      characterOffset,
      textPrefix: text.slice(Math.max(0, characterOffset - 40), characterOffset),
      textSuffix: text.slice(characterOffset, characterOffset + 40),
      blockScrollRatio: blockRatio,
      viewportWidth: window.innerWidth,
      viewportHeight: window.innerHeight,
      readerSettingsHash: hashReaderSettings(this.settings()),
      overallProgress: clamp(
        ((Math.max(0, partIndex) + partRatio) / Math.max(1, accessibleParts.length)) * 100,
        0,
        100,
      ),
    };
  }

  private commandFieldsFromAnchor(
    anchor: StoredAnchor | NewPositionCommand,
    content: ReaderPartContentDto,
  ): NewPositionCommand {
    return {
      workId: content.workId,
      workPartId: content.workPartId,
      workVersionId: anchor.workVersionId,
      blockId: anchor.blockId,
      characterOffset: anchor.characterOffset,
      textPrefix: anchor.textPrefix,
      textSuffix: anchor.textSuffix,
      blockScrollRatio: anchor.blockScrollRatio,
      viewportWidth: anchor.viewportWidth,
      viewportHeight: anchor.viewportHeight,
      readerSettingsHash: anchor.readerSettingsHash,
      overallProgress: 'overallProgress' in anchor ? anchor.overallProgress : 0,
    };
  }

  private findBlockElement(container: HTMLElement, blockId: string): HTMLElement | null {
    return (
      [...container.querySelectorAll<HTMLElement>('[data-block-id]')].find(
        (element) => element.dataset['blockId'] === blockId,
      ) ?? null
    );
  }

  private anchorLineTop(): number {
    const rect = this.topBar?.nativeElement.getBoundingClientRect();
    return rect && rect.height > 0 ? rect.bottom + 12 : 96;
  }

  private adjacentPart(direction: -1 | 1): ReaderPartDto | null {
    const work = this.work();
    const selected = this.selectedPart();
    if (!work || !selected) {
      return null;
    }
    const accessible = work.parts
      .filter((part) => part.accessible)
      .sort((a, b) => a.order - b.order);
    const index = accessible.findIndex((part) => part.id === selected.id);
    return index < 0 ? null : accessible[index + direction] ?? null;
  }

  private partErrorKind(error: unknown): 'paid' | 'not-found' | 'unavailable' {
    if (error instanceof HttpErrorResponse) {
      if (error.status === 403 || error.error?.code === 'paid_access_required') {
        return 'paid';
      }
      if (error.status === 404) {
        return 'not-found';
      }
    }
    return 'unavailable';
  }

  private buildQuote(): string {
    const content = this.content();
    if (!content) {
      return '';
    }
    this.lastAnchor = this.captureAnchor() ?? this.lastAnchor;
    const block =
      content.blocks.find(
        (candidate) => candidate.blockId === this.lastAnchor?.blockId && candidate.text,
      ) ?? content.blocks.find((candidate) => candidate.type === 'text' && candidate.text);
    if (!block?.text) {
      return '';
    }
    const excerpt = block.text.trim().replace(/\s+/g, ' ').slice(0, 250);
    const origin = this.document.location?.origin ?? '';
    return `«${excerpt}» — ${content.authorName}. ${content.workTitle}, ${content.partTitle}. Источник: ${origin}/works/${content.workSlug}`;
  }

  private copyWithTextarea(quote: string): boolean {
    if (typeof this.document.execCommand !== 'function') {
      return false;
    }
    const textarea = this.document.createElement('textarea');
    textarea.value = quote;
    textarea.className = 'sr-only';
    this.document.body.appendChild(textarea);
    try {
      textarea.select();
      return this.document.execCommand('copy');
    } catch {
      return false;
    } finally {
      textarea.remove();
    }
  }

  private ensureSession(): Promise<unknown> {
    if (this.auth.sessionLoaded()) {
      return Promise.resolve();
    }
    this.sessionPromise ??= firstValueFrom(this.auth.loadSession());
    return this.sessionPromise;
  }

  private now(): number {
    return this.document.defaultView?.performance.now() ?? Date.now();
  }

  private destroy(): void {
    if (this.destroyed) {
      return;
    }
    this.persistPositionNow();
    this.destroyed = true;
    this.restoreOperation += 1;
    this.activity?.destroy();
    if (this.saveTimer) {
      clearTimeout(this.saveTimer);
    }
    if (this.resizeTimer) {
      clearTimeout(this.resizeTimer);
    }
    const window = this.document.defaultView;
    if (window && this.isBrowser) {
      window.removeEventListener('scroll', this.onScroll);
      window.removeEventListener('keydown', this.onInteraction);
      window.removeEventListener('pointerdown', this.onInteraction);
      window.removeEventListener('touchstart', this.onInteraction);
      window.removeEventListener('pagehide', this.onPageHide);
      window.removeEventListener('resize', this.onResize);
      window.removeEventListener('orientationchange', this.onResize);
      this.document.removeEventListener('visibilitychange', this.onVisibilityChange);
    }
  }
}

function delay(milliseconds: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, milliseconds));
}

function clamp(value: number, minimum: number, maximum: number): number {
  return Math.max(minimum, Math.min(maximum, value));
}

function selectValue(event: Event): string {
  return (event.target as HTMLSelectElement | null)?.value ?? '';
}

function loadReaderSettings(): ReaderDisplaySettings {
  try {
    const raw = globalThis.localStorage?.getItem(SETTINGS_KEY);
    if (!raw) {
      return { ...DEFAULT_READER_SETTINGS };
    }
    const saved = JSON.parse(raw) as Partial<ReaderDisplaySettings>;
    return {
      ...DEFAULT_READER_SETTINGS,
      ...saved,
      fontSize: clamp(Number(saved.fontSize ?? 2), 0, 4),
    };
  } catch {
    return { ...DEFAULT_READER_SETTINGS };
  }
}

function saveReaderSettings(settings: ReaderDisplaySettings): void {
  try {
    globalThis.localStorage?.setItem(SETTINGS_KEY, JSON.stringify(settings));
  } catch {
    return;
  }
}

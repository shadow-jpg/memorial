import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DOCUMENT,
  DestroyRef,
  Injector,
  computed,
  inject,
  runInInjectionContext,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { EMPTY, catchError, distinctUntilChanged, map, switchMap, tap } from 'rxjs';
import { setHttpStatus } from '../../core/http-status';
import { partJsonLd } from '../../core/public-api/public-json-ld';
import { PartContentDto, PublicBlockDto } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { SeoService } from '../../core/seo/seo.service';

@Component({
  selector: 'app-work-part-page',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './work-part.page.html',
  styleUrl: './work-part.page.css',
})
export class WorkPartPageComponent {
  private readonly api = inject(PublicApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoService);
  private readonly injector = inject(Injector);
  private readonly document = inject(DOCUMENT);
  protected readonly data = signal<PartContentDto | null>(null);
  protected readonly loading = signal(true);
  protected readonly workSlug = signal('');
  protected readonly errorKind = signal<'not-found' | 'gone' | 'unavailable' | null>(null);
  protected readonly copyStatus = signal('');
  protected readonly manualQuote = signal<string | null>(null);
  protected readonly quote = computed(() => {
    const part = this.data();
    if (!part) {
      return '';
    }
    const excerpt = part.blocks
      .filter((block) => block.type === 'text' && block.text)
      .map((block) => block.text?.trim())
      .join(' ')
      .replace(/\s+/g, ' ')
      .slice(0, 300);
    return `«${excerpt}» — ${part.authorName}, ${part.workTitle}. ${part.canonicalUrl}`;
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.seo.clearJsonLd());
    this.route.paramMap
      .pipe(
        map((params) => ({
          slug: params.get('slug') ?? '',
          partSlug: params.get('partSlug') ?? '',
        })),
        distinctUntilChanged((a, b) => a.slug === b.slug && a.partSlug === b.partSlug),
        tap(({ slug }) => {
          this.workSlug.set(slug);
          this.loading.set(true);
          this.data.set(null);
          this.errorKind.set(null);
          this.copyStatus.set('');
          this.manualQuote.set(null);
        }),
        switchMap(({ slug, partSlug }) =>
          this.api.getPart(slug, partSlug).pipe(
            catchError((error: HttpErrorResponse) => {
              this.handleError(error, slug);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((part) => {
        this.data.set(part);
        this.loading.set(false);
        this.seo.setMeta({
          title: `${part.partTitle} — ${part.workTitle}`,
          description: part.description,
          canonicalUrl: part.canonicalUrl,
          robots: part.indexable ? 'index, follow' : 'noindex, nofollow',
          ogType: 'article',
          jsonLd: partJsonLd(part),
        });
      });
  }

  protected safeImageUrl(block: PublicBlockDto): string | null {
    const url = block.imageUrl;
    return url && (url.startsWith('https://') || url.startsWith('/')) ? url : null;
  }

  protected async copyQuote(): Promise<void> {
    const quote = this.quote();
    if (!quote) {
      return;
    }
    try {
      const clipboard = this.document.defaultView?.navigator.clipboard;
      if (!clipboard) {
        throw new Error('Clipboard API unavailable');
      }
      await clipboard.writeText(quote);
      this.manualQuote.set(null);
      this.copyStatus.set('Цитата с автором и ссылкой скопирована.');
    } catch {
      this.manualQuote.set(quote);
      this.copyStatus.set('Автоматическое копирование недоступно. Выделите текст в поле и скопируйте вручную.');
    }
  }

  protected selectQuote(field: HTMLTextAreaElement): void {
    field.focus();
    field.select();
  }

  private handleError(error: HttpErrorResponse, slug: string): void {
    this.loading.set(false);
    const status = error.status === 410 ? 410 : error.status === 404 ? 404 : null;
    this.errorKind.set(status === 410 ? 'gone' : status === 404 ? 'not-found' : 'unavailable');
    if (status !== null) {
      runInInjectionContext(this.injector, () => setHttpStatus(status));
    }
    this.seo.setMeta({
      title: status === 410 ? 'Часть удалена' : status === 404 ? 'Часть не найдена' : 'Текст временно недоступен',
      description: 'Публичная страница части произведения недоступна.',
      canonicalUrl: this.seo.absoluteUrl(`/works/${slug}`),
      robots: 'noindex, nofollow',
    });
  }
}

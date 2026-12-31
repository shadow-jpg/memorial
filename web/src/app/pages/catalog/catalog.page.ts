import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { ActivatedRoute, ParamMap } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription, filter, firstValueFrom } from 'rxjs';
import {
  AccessModel,
  CatalogQuery,
  PagedResult,
  WorkSummaryDto,
  WorkType,
} from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { API_BASE_URL } from '../../core/config/api-config';
import { SeoService } from '../../core/seo/seo.service';
import { WorkCardComponent } from '../../shared/work-card/work-card.component';

interface AuthorOption {
  slug: string;
  name: string;
}

@Component({
  selector: 'app-catalog-page',
  imports: [RouterLink, WorkCardComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './catalog.page.html',
  styleUrl: './catalog.page.css',
})
export class CatalogPageComponent {
  private readonly api = inject(PublicApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoService);
  private readonly http = inject(HttpClient);
  private catalogRequest: Subscription | null = null;
  private lastLoadedUrl: string | null = null;

  protected readonly apiBase = inject(API_BASE_URL);
  protected readonly debug = signal('init');
  protected readonly result = signal<PagedResult<WorkSummaryDto> | null>(null);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);
  protected readonly q = signal('');
  protected readonly type = signal('');
  protected readonly author = signal('');
  protected readonly tag = signal('');
  protected readonly year = signal('');
  protected readonly collection = signal('');
  protected readonly completed = signal('');
  protected readonly access = signal('');
  protected readonly authors = signal<AuthorOption[]>([]);
  protected readonly totalPages = computed(() => {
    const result = this.result();
    return result ? Math.max(1, Math.ceil(result.total / result.pageSize)) : 1;
  });
  protected readonly pageNumbers = computed(() => {
    const current = this.result()?.page ?? 1;
    const total = this.totalPages();
    const start = Math.max(1, Math.min(current - 3, total - 6));
    return Array.from({ length: Math.min(7, total) }, (_, index) => start + index);
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.catalogRequest?.unsubscribe();
      this.seo.clearJsonLd();
    });
    this.loadCatalog(this.route.snapshot.queryParamMap, this.router.url);
    this.router.events
      .pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd),
        takeUntilDestroyed(),
      )
      .subscribe((event) => {
        if (event.urlAfterRedirects !== this.lastLoadedUrl) {
          this.loadCatalog(this.route.snapshot.queryParamMap, event.urlAfterRedirects);
        }
      });
  }

  private loadCatalog(params: ParamMap, url: string): void {
    this.lastLoadedUrl = url;
    this.syncForm(params);
    this.updateSeo(params.keys.length > 0);
    this.loading.set(true);
    this.failed.set(false);
    this.result.set(null);
    this.catalogRequest?.unsubscribe();
    this.catalogRequest = this.api.getCatalog(this.queryFrom(params)).subscribe({
      next: (result) => {
        this.result.set(result);
        this.loading.set(false);
        const known = new Map(this.authors().map((option) => [option.slug, option]));
        for (const work of result.items) {
          known.set(work.authorSlug, { slug: work.authorSlug, name: work.authorName });
        }
        this.authors.set([...known.values()].sort((a, b) => a.name.localeCompare(b.name, 'ru')));
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  protected async diagnosticFetch(): Promise<void> {
    this.debug.set('http request');
    try {
      await firstValueFrom(this.http.get('/api/v1/public/catalog?q=http', { transferCache: false }));
      this.debug.set('http response');
    } catch (error) {
      this.debug.set(`http error ${String(error)}`);
    }
  }

  protected applyFilters(event: SubmitEvent): void {
    event.preventDefault();
    const form = event.currentTarget as HTMLFormElement;
    const data = new FormData(form);
    const value = (name: string) => String(data.get(name) ?? '').trim();
    const queryParams: Record<string, string> = {};
    for (const name of ['q', 'type', 'author', 'tag', 'year', 'collection', 'completed', 'access']) {
      const fieldValue = value(name);
      if (fieldValue) {
        queryParams[name] = fieldValue;
      }
    }
    void this.router.navigate(['/catalog'], { queryParams, queryParamsHandling: '' });
  }

  protected resetFilters(): void {
    void this.router.navigate(['/catalog'], { queryParams: {}, queryParamsHandling: '' });
  }

  protected pageParams(page: number): Record<string, string | number> {
    const queryParams: Record<string, string | number> = {};
    const values: Record<string, string> = {
      q: this.q(),
      type: this.type(),
      author: this.author(),
      tag: this.tag(),
      year: this.year(),
      collection: this.collection(),
      completed: this.completed(),
      access: this.access(),
    };
    for (const [key, value] of Object.entries(values)) {
      if (value) {
        queryParams[key] = value;
      }
    }
    if (page > 1) {
      queryParams['page'] = page;
    }
    return queryParams;
  }

  private syncForm(params: ParamMap): void {
    this.q.set(params.get('q') ?? '');
    this.type.set(params.get('type') ?? '');
    this.author.set(params.get('author') ?? '');
    this.tag.set(params.get('tag') ?? '');
    this.year.set(params.get('year') ?? '');
    this.collection.set(params.get('collection') ?? '');
    this.completed.set(params.get('completed') ?? '');
    this.access.set(params.get('access') ?? '');
    const selectedAuthor = params.get('author');
    if (selectedAuthor && !this.authors().some((option) => option.slug === selectedAuthor)) {
      this.authors.update((options) => [...options, { slug: selectedAuthor, name: selectedAuthor }]);
    }
  }

  private queryFrom(params: ParamMap): CatalogQuery {
    const type = params.get('type');
    const access = params.get('access');
    const completed = params.get('completed');
    const year = Number(params.get('year'));
    const page = Number(params.get('page'));
    return {
      q: params.get('q') || undefined,
      type: ['poem', 'longPoem', 'prose', 'collection', 'book'].includes(type ?? '')
        ? (type as WorkType)
        : undefined,
      author: params.get('author') || undefined,
      tag: params.get('tag') || undefined,
      year: Number.isInteger(year) && year >= 1800 && year <= 2100 ? year : undefined,
      collection: params.get('collection') || undefined,
      completed: completed === 'true' ? true : completed === 'false' ? false : undefined,
      access: ['free', 'paid', 'metadataOnly'].includes(access ?? '')
        ? (access as AccessModel)
        : undefined,
      page: Number.isInteger(page) && page > 0 ? page : 1,
      pageSize: 12,
    };
  }

  private updateSeo(filtered: boolean): void {
    this.seo.setMeta({
      title: filtered ? 'Поиск и фильтры каталога' : 'Каталог произведений',
      description: filtered
        ? 'Результаты внутреннего поиска и фильтров литературного каталога Memorial.'
        : 'Каталог стихов, поэм, прозы, сборников и книг. Открытые произведения доступны без регистрации.',
      canonicalUrl: this.seo.absoluteUrl('/catalog'),
      robots: filtered ? 'noindex, nofollow' : 'index, follow',
      jsonLd: {
        '@context': 'https://schema.org',
        '@type': 'CollectionPage',
        name: 'Каталог произведений',
        url: this.seo.absoluteUrl('/catalog'),
        inLanguage: 'ru',
      },
    });
  }
}

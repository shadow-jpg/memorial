import { HttpErrorResponse } from '@angular/common/http';
import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  Injector,
  PLATFORM_ID,
  computed,
  inject,
  runInInjectionContext,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, distinctUntilChanged, map, switchMap, tap } from 'rxjs';
import { setHttpRedirect, setHttpStatus } from '../../core/http-status';
import { workJsonLd } from '../../core/public-api/public-json-ld';
import { WorkDetailDto } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { accessLabel, workTypeLabel } from '../../core/public-api/work-presenters';
import { SeoService } from '../../core/seo/seo.service';
import { WorkCardComponent } from '../../shared/work-card/work-card.component';

@Component({
  selector: 'app-work-detail-page',
  imports: [RouterLink, WorkCardComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './work-detail.page.html',
  styleUrl: './work-detail.page.css',
})
export class WorkDetailPageComponent {
  private readonly api = inject(PublicApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoService);
  private readonly injector = inject(Injector);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  protected readonly data = signal<WorkDetailDto | null>(null);
  protected readonly loading = signal(true);
  protected readonly errorKind = signal<'not-found' | 'gone' | 'unavailable' | null>(null);
  protected readonly redirecting = signal(false);
  protected readonly firstPublicPart = computed(() => this.data()?.parts.find((part) => part.hasPublicText) ?? null);
  protected readonly typeLabel = workTypeLabel;
  protected readonly accessLabel = accessLabel;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.seo.clearJsonLd());
    this.route.paramMap
      .pipe(
        map((params) => params.get('slug') ?? ''),
        distinctUntilChanged(),
        tap(() => {
          this.loading.set(true);
          this.data.set(null);
          this.errorKind.set(null);
          this.redirecting.set(false);
        }),
        switchMap((slug) =>
          this.api.getWork(slug).pipe(
            catchError((error: HttpErrorResponse) => {
              this.handleError(error, slug);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((detail) => {
        const requestedSlug = this.route.snapshot.paramMap.get('slug');
        if (
          detail.movedFromSlug !== null ||
          detail.canonicalPath !== `/works/${detail.work.slug}` ||
          detail.work.slug !== requestedSlug
        ) {
          this.redirect(detail);
          return;
        }
        this.data.set(detail);
        this.loading.set(false);
        this.seo.setMeta({
          title: detail.work.title,
          description: detail.description,
          canonicalUrl: detail.canonicalUrl,
          robots: detail.indexable ? 'index, follow' : 'noindex, nofollow',
          ogType: detail.work.type === 'book' || detail.work.type === 'collection' ? 'book' : 'article',
          jsonLd: workJsonLd(detail),
        });
      });
  }

  private redirect(detail: WorkDetailDto): void {
    this.redirecting.set(true);
    this.loading.set(false);
    runInInjectionContext(this.injector, () => setHttpRedirect(detail.canonicalPath, 301));
    this.seo.setMeta({
      title: detail.work.title,
      description: detail.description,
      canonicalUrl: detail.canonicalUrl,
      robots: 'noindex, nofollow',
    });
    if (this.isBrowser) {
      void this.router.navigateByUrl(detail.canonicalPath, { replaceUrl: true });
    }
  }

  private handleError(error: HttpErrorResponse, slug: string): void {
    this.loading.set(false);
    const status = error.status === 410 ? 410 : error.status === 404 ? 404 : null;
    const kind = status === 410 ? 'gone' : status === 404 ? 'not-found' : 'unavailable';
    this.errorKind.set(kind);
    if (status !== null) {
      runInInjectionContext(this.injector, () => setHttpStatus(status));
    }
    this.seo.setMeta({
      title: status === 410 ? 'Произведение удалено' : status === 404 ? 'Произведение не найдено' : 'Страница временно недоступна',
      description: status === 410 ? 'Произведение окончательно удалено.' : 'Публичная страница произведения недоступна.',
      canonicalUrl: this.seo.absoluteUrl(`/works/${slug}`),
      robots: 'noindex, nofollow',
    });
  }
}
